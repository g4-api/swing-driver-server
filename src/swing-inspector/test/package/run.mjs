/**
 * Starts the packed inspector and checks that it finds its own driver.
 *
 * The other tests run the source code, so only this one notices a file that the package misses. It uses the debugging
 * port of the browser, because the packed inspector has no other door.
 */
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';

import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

// The port of the browser inside the inspector during the test.
const DEBUGGING_PORT = 9357;

// The time the first start gets. It is slow on a computer that checks new programs.
const START_TIMEOUT_MILLISECONDS = 50000;

// The pause between two looks.
const POLL_MILLISECONDS = 250;

const publishPath = fileURLToPath(new URL('../../../../artifacts/publish/electron', import.meta.url));

/**
 * Finds the program in the folder that the builder made for this system.
 *
 * @returns {string} The path.
 */
function getProgramPath() {
    const directory = fs.readdirSync(publishPath, { withFileTypes: true }).find((entry) => entry.isDirectory());
    const programs = {
        darwin: 'G4 Swing Inspector.app/Contents/MacOS/G4 Swing Inspector',
        linux: 'g4-swing-inspector',
        win32: 'G4 Swing Inspector.exe'
    };

    return path.join(publishPath, directory.name, programs[process.platform]);
}

/**
 * Reads the status line of the page.
 *
 * @returns {Promise<string>} The text, or an empty text while the window is not there yet.
 */
async function readStatus() {
    const targets = await fetch(`http://127.0.0.1:${DEBUGGING_PORT}/json`)
        .then((response) => response.json())
        .catch(() => []);
    const page = targets.find((target) => target.url.endsWith('index.html'));

    if (!page) {
        return '';
    }

    const socket = new WebSocket(page.webSocketDebuggerUrl);

    return new Promise((resolve) => {
        socket.addEventListener('open', () => socket.send(JSON.stringify({
            id: 1,
            method: 'Runtime.evaluate',
            params: { expression: 'document.querySelector("#status-text")?.textContent ?? ""' }
        })));
        socket.addEventListener('message', (event) => {
            socket.close();
            resolve(JSON.parse(event.data).result?.result?.value ?? '');
        });
        socket.addEventListener('error', () => resolve(''));
    });
}

// A build server on Linux has no sandbox for the browser. The package itself does not change.
const sandboxArguments = process.platform === 'linux'
    ? ['--no-sandbox']
    : [];
const program = spawn(getProgramPath(), [`--remote-debugging-port=${DEBUGGING_PORT}`, ...sandboxArguments], {
    stdio: 'inherit'
});
const deadline = Date.now() + START_TIMEOUT_MILLISECONDS;
let status = '';

// Both texts come from the driver: one when it found an application, and one when there is none.
while (Date.now() < deadline && !/Swing application(\(s\)| is running)/.test(status)) {
    await new Promise((resolve) => {
        setTimeout(resolve, POLL_MILLISECONDS);
    });
    status = await readStatus();
}

program.kill();
assert.match(status, /Swing application(\(s\)| is running)/, `The status line shows: '${status}'.`);
console.log(`The packed inspector works. It shows: '${status}'.`);
