import assert from 'node:assert/strict';
import test from 'node:test';

import { DriverClient } from '../src/renderer/services/driver-client.js';
import { Inspector } from '../src/renderer/services/inspector.js';

// The key that marks an element in every answer of the driver.
const ELEMENT_KEY = 'element-6066-11e4-a52e-4f735466cecf';

// The application of the stand-in, with one window, one field and one button.
const PAGE_SOURCE = '<Application><JFrame id="/w" text="Orders" x="0" y="0" width="100" height="50">'
    + '<JTextField id="/w/a" name="order" editable="true" x="10" y="10" width="20" height="10"/>'
    + '<JButton id="/w/b" text="Save" focused="true" x="40" y="10" width="20" height="10"/></JFrame></Application>';

/**
 * Creates a driver stand-in that answers from a table and keeps what it was asked.
 *
 * @param {object} [answers] - Answers that replace the usual ones, by method and route below the session.
 * @returns {object} The bridge for the inspector with the calls and the frames.
 */
function newBridge(answers = {}) {
    const calls = [];
    const frames = [];
    const table = {
        'DELETE ': null,
        'GET /screenshot': 'aW1hZ2U=',
        'GET /source': PAGE_SOURCE,
        'GET /swing/element/pointer': { [ELEMENT_KEY]: '/w/a' },
        'GET /swing/screens': [{ height: 1080, width: 1920, x: 0, y: 0 }],
        'GET /window': '/w',
        ...answers
    };

    const getValue = (method, route, body) => {
        const key = `${method} ${route}`;
        const attribute = /^\/element\/(.+)\/attribute\/id$/.exec(route);

        if (key in table) {
            return table[key];
        }

        // The stand-in uses the path of a control as its reference, so both conversions are trivial.
        if (attribute) {
            return attribute[1];
        }

        if (route === '/elements') {
            const id = { order: '/w/a' }[body.value] ?? body.value;

            return id.startsWith('/w') ? [{ [ELEMENT_KEY]: id }] : [];
        }

        return null;
    };

    const sendRequest = async ({ method, url, body }) => {
        const route = new URL(url).pathname.replace(/^\/session\/s1/, '');
        calls.push(`${method} ${route}`);

        if (route === '/swing/applications') {
            const value = [{ mainClass: 'Orders', processId: 7, windowTitles: ['Orders'] }];

            return { status: 200, text: JSON.stringify({ value }) };
        }

        const isNewSession = method === 'POST' && route === '/session';

        if (isNewSession) {
            return { status: 200, text: JSON.stringify({ value: { capabilities: {}, sessionId: 's1' } }) };
        }

        const value = getValue(method, route, body);
        const status = value?.error
            ? 404
            : 200;

        return { status, text: JSON.stringify({ value }) };
    };

    return {
        calls,
        copyText: async () => undefined,
        frames,
        sendRequest,
        showFrames: async (shown) => {
            frames.push(shown.map(({ label }) => label));
        },
        startDriver: async () => 'http://localhost:5000'
    };
}

/** Creates an inspector that already shows the stand-in application. */
async function newConnectedInspector(answers) {
    const bridge = newBridge(answers);
    const inspector = new Inspector(bridge, () => undefined);
    await inspector.updateApplications();
    await inspector.connectApplication(7);

    return { bridge, inspector };
}

test('inspecting an application attaches to its process and reads it', async () => {
    const { bridge, inspector } = await newConnectedInspector();

    assert.equal(inspector.state.status, 'Orders (7): 1 window(s).');
    assert.equal(inspector.state.capture.windowId, '/w');
    assert.equal(inspector.state.root.children.length, 1);

    // The same application is shown again and not attached twice.
    await inspector.connectApplication(7);
    assert.equal(bridge.calls.filter((call) => call === 'POST /session').length, 1);
});

test('the mouse selects a control without its locators until the inspection is paused', async () => {
    const { bridge, inspector } = await newConnectedInspector();

    await inspector.updateCursor({ x: 1, y: 1 });
    await new Promise(setImmediate);
    assert.equal(inspector.state.selectedId, '/w/a');
    assert.deepEqual(inspector.state.locators, []);
    assert.deepEqual(bridge.frames.at(-1), ['JTextField  order']);

    await inspector.switchPause();
    assert.equal(inspector.state.locators[0].value, 'order');
    assert.equal(inspector.state.locators[0].isUnique, true);
});

test('an empty place is no error', async () => {
    const { inspector } = await newConnectedInspector({
        'GET /swing/element/pointer': { error: 'no such element', message: 'nothing' }
    });
    const { status } = inspector.state;

    await inspector.updateCursor({ x: 1, y: 1 });

    assert.equal(inspector.state.status, status);
    assert.equal(inspector.state.selectedId, '');
});

test('following the focus selects the focused control', async () => {
    const { inspector } = await newConnectedInspector({ 'GET /swing/element/pointer': { error: 'no such element' } });
    inspector.setFollowFocus(true);

    for (let index = 0; index < 5; index++) {
        await inspector.updateCursor({ x: 1, y: 1 });
    }

    assert.equal(inspector.state.selectedId, '/w/b');
});

test('navigation walks the tree and pauses the live inspection', async () => {
    const { inspector } = await newConnectedInspector();
    await inspector.selectNode('/w/a');

    await inspector.moveSelection('nextSibling');
    assert.equal(inspector.state.selectedId, '/w/b');
    assert.equal(inspector.state.isPaused, true);

    await inspector.moveSelection('nextSibling');
    assert.equal(inspector.state.status, 'There is no control in that direction.');

    await inspector.moveSelection('parent');
    assert.equal(inspector.isWindowSelected, true);
    assert.equal(inspector.isControlSelected, false);
});

test('actions reach the driver and the application is read again', async () => {
    const { bridge, inspector } = await newConnectedInspector();
    await inspector.selectNode('/w/a');
    bridge.calls.length = 0;

    await inspector.invokeAction({ id: 'sendText', label: 'Type text' }, 'Ada');
    await inspector.invokeMenu(' File > Open ');
    await inspector.invokeMember('setProperty', 'text', '"x"');

    assert.ok(bridge.calls.includes('POST /element//w/a/value'));
    assert.ok(bridge.calls.includes('POST /swing/menu'));
    assert.ok(bridge.calls.includes('POST /swing/element//w/a/property'));
    assert.ok(bridge.calls.filter((call) => call === 'GET /source').length >= 3);
});

test('a member call without what it needs says so', async () => {
    const { inspector } = await newConnectedInspector();
    await inspector.selectNode('/w/a');

    await inspector.invokeMember('setProperty', 'text', '');
    assert.match(inspector.state.status, /exactly one value/);

    await inspector.invokeMember('method', ' ', '');
    assert.match(inspector.state.status, /name of the member/);
});

test('a locator test frames the matches and resuming removes them', async () => {
    const { bridge, inspector } = await newConnectedInspector();

    await inspector.testLocator('id', '/w/b');
    assert.equal(inspector.state.testResult, '1 match');
    assert.deepEqual(bridge.frames.at(-1), ['#1  JButton']);

    inspector.setPaused(false);
    assert.deepEqual(bridge.frames.at(-1), []);
});

test('the switch for the highlighter removes the frames from the desktop', async () => {
    const { bridge, inspector } = await newConnectedInspector();
    await inspector.selectNode('/w/a');
    await inspector.setHighlighterEnabled(false);

    assert.deepEqual(bridge.frames.at(-1), []);
});

test('an application that ended takes its source with it', async () => {
    const { bridge, inspector } = await newConnectedInspector({
        'POST /element//w/a/click': {
            data: { swingErrorKind: 'applicationClosed' },
            error: 'unknown error',
            message: 'closed'
        }
    });
    await inspector.selectNode('/w/a');
    await inspector.invokeAction({ id: 'click', label: 'Click' }, '');

    assert.equal(inspector.state.status, 'Orders (7) has ended.');
    assert.deepEqual(inspector.state.sources, []);
    assert.ok(bridge.calls.includes('DELETE '));
});

test('leaving ends an own session and keeps a joined one', async () => {
    const { bridge, inspector } = await newConnectedInspector({ 'GET ': { capabilities: {}, sessionId: 's1' } });
    await inspector.disconnect();
    assert.equal(bridge.calls.filter((call) => call === 'DELETE ').length, 1);

    const joined = new DriverClient('http://localhost:5000/', bridge.sendRequest);
    await joined.connectSession('s1');
    await inspector.connect(joined);
    await inspector.close();
    assert.equal(bridge.calls.filter((call) => call === 'DELETE ').length, 1);
});

test('a driver that does not answer is named', async () => {
    const client = new DriverClient('http://127.0.0.1:1/wd/hub', async () => ({ failure: 'ECONNREFUSED' }));

    await assert.rejects(client.getSessions(), /127\.0\.0\.1:1\/wd\/hub did not answer. ECONNREFUSED/);
    assert.throws(() => new DriverClient('file:///etc/passwd', assert.fail), /not an HTTP address/);
});
