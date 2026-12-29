/**
 * Runs the real inspector against the simulator and checks what the window shows.
 *
 * It needs a built driver, the simulator and a Java. It saves a screenshot of every step, so a person can also see
 * the window on systems that only the build server has.
 */
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const { spawn } = require('node:child_process');

const {
    app,
    BrowserWindow
} = require('electron');

// The time a step gets. The first one also starts the driver and the agent on a busy build server.
const STEP_TIMEOUT_MILLISECONDS = 40000;

// The pause between two looks at the page.
const POLL_MILLISECONDS = 100;

// The title of the simulator, which tells it apart from other applications of the computer.
const SIMULATOR_TITLE = 'Inspector window test';

// The text of the simulator in the list. Only Windows tells the titles of other programs.
const SIMULATOR_ENTRY = process.platform === 'win32'
    ? SIMULATOR_TITLE
    : 'swing-simulator.jar';

const inspectorPath = path.join(__dirname, '..', '..');
const repositoryPath = path.join(inspectorPath, '..', '..');
const imagesPath = process.env.SWING_INSPECTOR_IMAGES || path.join(repositoryPath, 'artifacts', 'inspector-images');
const profilePath = fs.mkdtempSync(path.join(os.tmpdir(), 'swing-inspector-test-'));

/**
 * Uses the inspector as a person does.
 *
 * @param {object} page - The helper for the page.
 * @returns {Promise<void>} Completes when every step passed.
 */
async function invokeSteps(page) {
    // The simulator can open its window after the first look at the applications.
    await waitFor('the simulator in the list', async () => {
        const text = await page.getText('#application');

        if (text.includes(SIMULATOR_ENTRY)) {
            return true;
        }

        await page.click('#refresh-applications');
        await new Promise((resolve) => {
            setTimeout(resolve, 1000);
        });

        return false;
    });
    await page.selectText('#application', SIMULATOR_ENTRY);

    // Inspect the application: the tree and the screenshot have to appear. The status line is no sign of it, because
    // live inspection can select a control and replace the message at once.
    await page.click('#inspect-application');
    await page.waitForText('#element-tree', 'JFrame');
    await page.waitForCondition('the screenshot', '!document.querySelector("#screen-stage").hidden');

    // Test a locator and read its frame.
    await page.click('#locators-tab');
    await page.type('#test-value', "//JTextField[@name='order']");
    await page.click('#find-locator');
    await page.waitForText('#test-result', '1 match');
    await page.waitForCondition('the frame of the match', 'document.querySelector(".screen-canvas__frame--match")');

    // Select the same field with a click on the screenshot, which also checks the conversion of the place.
    await page.clickFrame('.screen-canvas__frame--match');
    await page.waitForText('#details-header', 'JTextField');
    await page.waitForText('#locator-list', 'Unique');
    await page.save('locators');

    // Type into the field and read the new value.
    await page.click('#actions-tab');
    await page.type('#action-text', 'Ada');
    await page.click('[data-test-id="quick-action-sendText-button"]');
    await page.waitForText('#status-text', 'Type text');
    await page.save('actions');
    await page.click('#properties-tab');
    await page.waitForText('#property-rows', 'Ada');
    await page.save('properties');

    // Send a key and read a property of the field.
    await page.click('#advanced-tab');
    await page.selectText('#key', 'End');
    await page.click('#send-key');
    await page.waitForText('#status-text', 'Sent End');
    await page.type('#member-name', 'caretPosition');
    await page.selectText('#member-kind', 'Read property');
    await page.click('#invoke-member');
    await page.waitForText('#status-text', 'getProperty caretPosition');
    await page.waitForValue('#member-result', '7');
    await page.save('advanced');

    // Walk the tree and resume the live inspection.
    await page.click('#navigate-parent');
    await page.waitForCondition(
        'the parent',
        '!document.querySelector("#details-header").textContent.startsWith("JTextField")'
    );
    await page.click('#toggle-pause');
    await page.waitForText('#pause-label', 'Pause');

    // Open the dialog for sessions, save a set and check that it is offered.
    await page.click('#create-session');
    await page.waitForCondition('the dialog', 'document.querySelector("#session-dialog").open');
    await page.type('#form-app', 'C:/my apps/orders.jar');
    await page.waitForValue('#capabilities', '"app": "C:/my apps/orders.jar"');
    await page.type('#set-name', 'Orders');
    await page.click('#save-set');
    await page.waitForText('#session-status', "The set 'Orders' is saved.");
    await page.save('session-dialog');
    await page.click('#cancel-session');

    // Leave the application, which has to keep running.
    await page.click('#disconnect');
    await page.waitForText('#status-text', `Left ${SIMULATOR_ENTRY}`);
    await page.waitForText('#tree-hint', 'Choose a running Swing application');
}

/**
 * Runs the steps and ends the program with their result.
 *
 * @returns {Promise<void>} Completes just before the program ends.
 */
async function invokeTest() {
    const simulator = newSimulator();
    let exitCode = 0;
    let window = null;

    try {
        await app.whenReady();
        window = await waitFor('the window', async () => BrowserWindow.getAllWindows()[0]);
        window.webContents.on('console-message', (event) => console.log(`page: ${event.message}`));
        await invokeSteps(newPage(window));
        console.log('All steps passed.');
    } catch (error) {
        console.error(error);
        await saveImage(window, 'failure').catch(() => undefined);
        exitCode = 1;
    } finally {
        simulator.kill();

        // Close as a person does, so the test also proves that the driver ends with the window.
        app.once('will-quit', () => app.exit(exitCode));
        window?.close();
    }
}

/**
 * Creates the helper that reads and uses the page.
 *
 * @param {BrowserWindow} window - The window of the inspector.
 * @returns {object} The commands of the steps.
 */
function newPage(window) {
    const run = (script) => window.webContents.executeJavaScript(script);
    const getSelector = (selector) => `document.querySelector(${JSON.stringify(selector)})`;
    const getText = (selector) => run(`${getSelector(selector)}.textContent`);

    const click = async (selector) => {
        await waitFor(`${selector} to be enabled`, () => run(
            `Boolean(${getSelector(selector)}) && !${getSelector(selector)}.disabled`
        ));
        await run(`${getSelector(selector)}.click()`);
    };

    // A real mouse event at the middle of a frame, because the page reads the place of the mouse.
    const clickFrame = async (selector) => {
        const point = await run(`(() => {
            const bounds = ${getSelector(selector)}.getBoundingClientRect();
            return {
                x: Math.round(bounds.x + bounds.width / 2),
                y: Math.round(bounds.y + bounds.height / 2)
            };
        })()`);
        window.webContents.sendInputEvent({ button: 'left', clickCount: 1, type: 'mouseDown', ...point });
        window.webContents.sendInputEvent({ button: 'left', clickCount: 1, type: 'mouseUp', ...point });
    };

    const selectText = (selector, text) => run(`(() => {
        const select = ${getSelector(selector)};
        const option = [...select.options].find((item) => item.text.includes(${JSON.stringify(text)}));
        select.value = option.value;
        select.dispatchEvent(new Event('change'));
    })()`);

    const type = (selector, text) => run(`(() => {
        const field = ${getSelector(selector)};
        field.value = ${JSON.stringify(text)};
        field.dispatchEvent(new Event('input'));
    })()`);

    const waitForText = async (selector, text) => {
        let actual = '';

        await waitFor(`'${text}' in ${selector}`, async () => {
            actual = await getText(selector);

            return actual.includes(text);
        }).catch((error) => assert.fail(`${error.message} It shows: '${actual.slice(0, 400)}'.`));
    };

    return {
        click,
        clickFrame,
        getText,
        save: (name) => saveImage(window, name),
        selectText,
        type,
        waitForCondition: (name, script) => waitFor(name, () => run(`Boolean(${script})`)),
        waitForText,
        waitForValue: (selector, text) => waitFor(
            `'${text}' in ${selector}`,
            () => run(`${getSelector(selector)}.value.includes(${JSON.stringify(text)})`)
        )
    };
}

/**
 * Starts the simulator with the screen that has one control of every kind.
 *
 * @returns {object} The process.
 */
function newSimulator() {
    const jarPath = path.join(repositoryPath, 'artifacts', 'simulator', 'swing-simulator.jar');
    const java = process.env.SWING_INSPECTOR_JAVA || 'java';
    const simulator = spawn(java, ['-jar', jarPath, '--screen', 'form', '--title', SIMULATOR_TITLE], {
        stdio: 'inherit'
    });
    simulator.on('exit', (code, signal) => console.log(`The simulator ended with ${code ?? signal}.`));
    simulator.on('error', (error) => console.error(`The simulator did not start: ${error.message}`));

    return simulator;
}

/**
 * Saves a picture of the window.
 *
 * @param {BrowserWindow} window - The window.
 * @param {string} name - The name of the file without its extension.
 * @returns {Promise<void>} Completes when the file was written.
 */
async function saveImage(window, name) {
    // A page that is still being drawn has no picture for a moment, so ask again instead of failing the test.
    const image = await waitFor(`the picture '${name}'`, () => window.webContents.capturePage().catch(() => null));

    fs.mkdirSync(imagesPath, { recursive: true });
    fs.writeFileSync(path.join(imagesPath, `${name}.png`), image.toPNG());
}

/**
 * Waits until something is there.
 *
 * @param {string} name - The name for the message.
 * @param {Function} read - Returns a value once it is there.
 * @returns {Promise<any>} The value.
 * @throws {Error} The time is over.
 */
async function waitFor(name, read) {
    const deadline = Date.now() + STEP_TIMEOUT_MILLISECONDS;

    while (Date.now() < deadline) {
        const value = await read();

        if (value) {
            return value;
        }

        await new Promise((resolve) => {
            setTimeout(resolve, POLL_MILLISECONDS);
        });
    }

    throw new Error(`Waited too long for ${name}.`);
}

// Keep the saved settings of the user out of the test.
app.setPath('appData', profilePath);
app.setPath('userData', path.join(profilePath, 'profile'));

require('../../src/main/main.js');

invokeTest();
