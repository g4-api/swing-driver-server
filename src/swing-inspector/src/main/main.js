const path = require('node:path');

const {
    app,
    BrowserWindow,
    clipboard,
    globalShortcut,
    ipcMain,
    Menu,
    screen,
    shell
} = require('electron');

const {
    readCapabilitySets,
    saveCapabilitySets
} = require('./capability-set-store');

const {
    DriverProcess,
    getDriverPath
} = require('./driver-process');

const { Overlay } = require('./overlay');

// The time the page gets to end its sessions before the window closes anyway.
const CLOSE_TIMEOUT_MILLISECONDS = 5000;

// The time a request to a driver gets. Starting an application is the slowest one.
const REQUEST_TIMEOUT_MILLISECONDS = 90000;

// The shortcuts that work while the inspected application has the focus, and the command each one means.
const SHORTCUTS = {
    'Control+Shift+F5': 'previousSibling',
    'Control+Shift+F6': 'parent',
    'Control+Shift+F7': 'firstChild',
    'Control+Shift+F8': 'nextSibling',
    'Control+Shift+F9': 'lastChild',
    'Shift+F5': 'switchPause'
};

/**
 * Connects the commands of the page to the computer.
 *
 * @param {object} context - The collaborators.
 * @param {DriverProcess} context.driver - The driver for the applications of this computer.
 * @param {Overlay} context.overlay - The frames on the desktop.
 * @param {string} context.setsPath - The file with the saved settings.
 * @returns {void}
 */
function addCommands(context) {
    const { driver, overlay, setsPath } = context;

    ipcMain.handle('inspector:copyText', (_event, text) => clipboard.writeText(text));
    ipcMain.handle('inspector:getCursor', () => screen.getCursorScreenPoint());
    ipcMain.handle('inspector:readCapabilitySets', () => readCapabilitySets(setsPath));
    ipcMain.handle('inspector:saveCapabilitySets', (_event, sets) => saveCapabilitySets(setsPath, sets));
    ipcMain.handle('inspector:sendRequest', (_event, request) => sendRequest(request));
    ipcMain.handle('inspector:showFrames', (_event, frames, screens) => overlay.show(frames, screens));
    ipcMain.handle('inspector:startDriver', () => driver.start());
}

/**
 * Registers the shortcuts for the whole desktop and names the ones that another program holds.
 *
 * @param {BrowserWindow} window - The window that receives the commands.
 * @returns {void}
 */
function addShortcuts(window) {
    const missing = [];

    for (const [accelerator, command] of Object.entries(SHORTCUTS)) {
        const onShortcut = () => window.webContents.send('inspector:shortcut', command);

        if (!globalShortcut.register(accelerator, onShortcut)) {
            missing.push(accelerator);
        }
    }

    // Say it in the title, because a shortcut that does nothing looks like a broken inspector.
    if (missing.length > 0) {
        window.setTitle(`${window.getTitle()} (not available: ${missing.join(', ')})`);
    }
}

/**
 * Creates the window of the inspector.
 *
 * @returns {BrowserWindow} The window. It shows itself when the page is ready.
 */
function newMainWindow() {
    const window = new BrowserWindow({
        backgroundColor: '#0f0f11',
        height: 820,
        icon: path.join(__dirname, '..', 'renderer', 'assets', 'icon.png'),
        minHeight: 640,
        minWidth: 1040,
        show: false,
        title: 'G4 Swing Inspector',
        webPreferences: {
            // The mouse is over the application and not over this window while the user inspects.
            backgroundThrottling: false,
            preload: path.join(__dirname, 'preload.js'),
            sandbox: true
        },
        width: 1360
    });

    // Keep the page where it is: no link may replace it, and a web address opens in the browser.
    window.webContents.on('will-navigate', (event) => event.preventDefault());
    window.webContents.setWindowOpenHandler(({ url }) => {
        if (url.startsWith('https://')) {
            shell.openExternal(url);
        }

        return { action: 'deny' };
    });
    window.on('page-title-updated', (event) => event.preventDefault());
    window.once('ready-to-show', () => window.show());
    window.loadFile(path.join(__dirname, '..', 'renderer', 'index.html'));

    return window;
}

/**
 * Sends a request to a driver for the page, which may not call any address itself.
 *
 * @param {{method: string, url: string, body: object}} request - The request.
 * @returns {Promise<object>} The answer as `{ status, text }`, or `{ failure }` when nothing answered.
 * @throws {Error} The address is no HTTP address.
 */
async function sendRequest(request) {
    const { method, url, body } = request;
    const { protocol } = new URL(url);
    const isOtherProtocol = protocol !== 'http:' && protocol !== 'https:';

    if (isOtherProtocol) {
        throw new Error('Only HTTP addresses are allowed.');
    }

    try {
        const response = await fetch(url, {
            body: body === undefined ? undefined : JSON.stringify(body),
            headers: { 'Content-Type': 'application/json' },
            method,
            signal: AbortSignal.timeout(REQUEST_TIMEOUT_MILLISECONDS)
        });

        return { status: response.status, text: await response.text() };
    } catch (error) {
        // The outer message says only that the request failed; the reason is one level deeper.
        return { failure: error.cause?.message || error.cause?.code || error.message };
    }
}

/**
 * Ends the sessions of the page before the window closes, or else the applications would stay open.
 *
 * @param {BrowserWindow} window - The window.
 * @returns {void}
 */
function setCloseBehavior(window) {
    let isCompleted = false;

    window.on('close', (event) => {
        if (isCompleted) {
            return;
        }

        // Hold the window until the page has answered, or until a driver that hangs has had its time.
        event.preventDefault();
        const onCompleted = () => {
            isCompleted = true;
            window.destroy();
        };

        ipcMain.once('inspector:closed', onCompleted);
        setTimeout(onCompleted, CLOSE_TIMEOUT_MILLISECONDS).unref();
        window.webContents.send('inspector:closing');
    });
}

/**
 * Starts the inspector.
 *
 * @returns {Promise<void>} Completes when the window was created.
 */
async function startInspector() {
    await app.whenReady();

    // The page has its own buttons. Only the Mac needs a menu, or else copy and paste would not work there.
    if (process.platform === 'darwin') {
        Menu.setApplicationMenu(Menu.buildFromTemplate([{ role: 'appMenu' }, { role: 'editMenu' }]));
    } else {
        Menu.setApplicationMenu(null);
    }

    const driver = new DriverProcess(getDriverPath({
        applicationPath: path.join(__dirname, '..', '..'),
        isPackaged: app.isPackaged,
        resourcesPath: process.resourcesPath
    }));
    const overlay = new Overlay();
    const setsPath = path.join(app.getPath('appData'), 'G4', 'SwingInspector', 'capability-sets.json');
    addCommands({ driver, overlay, setsPath });

    const window = newMainWindow();
    addShortcuts(window);
    setCloseBehavior(window);

    // The overlay windows are invisible, so end the program with the window the user sees.
    window.on('closed', () => {
        overlay.close();
        driver.stop();
        app.quit();
    });
}

app.on('will-quit', () => globalShortcut.unregisterAll());

startInspector();
