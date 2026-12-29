const fs = require('node:fs');
const net = require('node:net');
const path = require('node:path');

const { spawn } = require('node:child_process');

// The time the driver gets to answer its first request. A cold start on a slow disk takes several seconds.
const START_TIMEOUT_MILLISECONDS = 30000;

// The pause between two looks whether the driver answers.
const START_POLL_MILLISECONDS = 100;

// The last lines of the driver that a failure shows.
const MAXIMUM_OUTPUT_LINES = 5;

/**
 * Owns the driver that inspects the applications of this computer.
 *
 * @remarks
 * The driver listens on this computer only and on a free port, so it never meets a driver that the user started.
 * It gets the process of the inspector and ends with it, also after a crash.
 */
class DriverProcess {
    /**
     * Creates the owner without starting the driver.
     *
     * @param {string} driverPath - The program of the driver.
     */
    constructor(driverPath) {
        this.driverPath = driverPath;
        this.child = null;
        this.starting = null;
    }

    /**
     * Starts the driver if it does not run yet.
     *
     * @returns {Promise<string>} The address of the driver.
     * @throws {Error} The driver is missing, or did not start.
     */
    start() {
        // Several callers share one start; a failed one is forgotten, so the user can try again.
        this.starting ??= this.startChild().catch((error) => {
            this.stop();
            throw error;
        });

        return this.starting;
    }

    /** Ends the driver. The caller has to end the sessions first. */
    stop() {
        this.child?.kill();
        this.child = null;
        this.starting = null;
    }

    /** Starts the program and waits until it answers. */
    async startChild() {
        if (!fs.existsSync(this.driverPath)) {
            throw new Error(`The driver is missing at '${this.driverPath}'.`);
        }

        const port = await findFreePort();
        const address = `http://localhost:${port}`;
        const argumentsList = ['--host', 'localhost', '--port', `${port}`, '--parent-process', `${process.pid}`];
        const child = spawn(this.driverPath, argumentsList, {
            cwd: path.dirname(this.driverPath),
            stdio: ['ignore', 'pipe', 'pipe'],
            windowsHide: true
        });
        this.child = child;

        // Keep the last lines, because they hold the only reason when the driver does not start.
        const lines = [];
        const onOutput = (data) => {
            lines.push(...`${data}`.split('\n').filter((line) => line.trim() !== ''));
            lines.splice(0, lines.length - MAXIMUM_OUTPUT_LINES);
        };

        let failure = null;

        child.stdout.on('data', onOutput);
        child.stderr.on('data', onOutput);
        child.on('error', (error) => {
            failure = error.message;
        });
        child.on('exit', (code) => {
            failure ??= `It ended with code ${code}. ${lines.join(' ')}`;

            // Start a new driver at the next request when this one ends by itself later.
            if (this.child === child) {
                this.child = null;
                this.starting = null;
            }
        });

        await waitForDriver(address, () => failure);

        return address;
    }
}

/**
 * Asks the system for a port that nobody uses.
 *
 * @returns {Promise<number>} The port.
 */
function findFreePort() {
    return new Promise((resolve, reject) => {
        const server = net.createServer();

        server.on('error', reject);
        server.listen(0, 'localhost', () => {
            const { port } = server.address();
            server.close(() => resolve(port));
        });
    });
}

/**
 * Finds the program of the driver.
 *
 * @param {object} options - The place of the inspector.
 * @param {string} options.applicationPath - The folder of the source code.
 * @param {boolean} options.isPackaged - Whether this is a released inspector, which brings its own driver.
 * @param {string} options.resourcesPath - The folder with the files that a release brings.
 * @returns {string} The path. It may not exist, for example before the first build.
 */
function getDriverPath(options) {
    const programName = process.platform === 'win32'
        ? 'Swing.DriverServer.exe'
        : 'Swing.DriverServer';

    // A developer can name any driver, such as one that was published for a test.
    if (process.env.SWING_INSPECTOR_DRIVER) {
        return process.env.SWING_INSPECTOR_DRIVER;
    }

    if (options.isPackaged) {
        return path.join(options.resourcesPath, 'driver', programName);
    }

    // Use the newest build of the driver project next to this one.
    const buildPath = path.join(options.applicationPath, '..', 'Swing.DriverServer', 'bin');
    const candidates = ['Debug', 'Release'].map((name) => path.join(buildPath, name, 'net10.0', programName));
    const getTime = (candidate) => fs.statSync(candidate, { throwIfNoEntry: false })?.mtimeMs ?? 0;

    return getTime(candidates[1]) > getTime(candidates[0])
        ? candidates[1]
        : candidates[0];
}

/**
 * Waits until the driver answers.
 *
 * @param {string} address - The address.
 * @param {Function} getFailure - Returns the reason once the program has ended.
 * @returns {Promise<void>} Completes with the first answer.
 * @throws {Error} The program ended, or the time is over.
 */
async function waitForDriver(address, getFailure) {
    const deadline = Date.now() + START_TIMEOUT_MILLISECONDS;

    while (Date.now() < deadline) {
        const failure = getFailure();

        if (failure !== null) {
            throw new Error(`The driver did not start. ${failure}`);
        }

        try {
            const response = await fetch(`${address}/status`);

            if (response.ok) {
                return;
            }
        } catch {
            // Nothing listens yet.
        }

        await new Promise((resolve) => {
            setTimeout(resolve, START_POLL_MILLISECONDS);
        });
    }

    throw new Error('The driver did not answer in time.');
}

module.exports = {
    DriverProcess,
    getDriverPath
};
