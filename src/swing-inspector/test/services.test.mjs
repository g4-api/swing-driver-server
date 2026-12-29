import assert from 'node:assert/strict';
import test from 'node:test';

import { getActions } from '../src/renderer/services/action-catalog.js';
import { convertToArguments } from '../src/renderer/services/argument-parser.js';

import {
    getFormFields,
    newCapabilities,
    readCapabilities,
    splitArguments
} from '../src/renderer/services/capabilities-form.js';

import {
    getCapabilitiesText,
    removeCapabilitySet,
    renameCapabilitySet,
    setCapabilitySet
} from '../src/renderer/services/capability-sets.js';

import { newLocatorCandidates } from '../src/renderer/services/locator-candidates.js';
import { LiveInspector } from '../src/renderer/services/live-inspector.js';
import { PageSource } from '../src/renderer/services/page-source.js';

import {
    convertToApplicationPoint,
    newFrame
} from '../src/renderer/services/screen-geometry.js';

test('arguments get the type of their notation', () => {
    const actual = convertToArguments('"a value" , \'a, b\', 42, -7, 1.5, true, FALSE, plain text, ""');

    assert.deepEqual(actual, ['a value', 'a, b', 42, -7, 1.5, true, false, 'plain text', '']);
    assert.deepEqual(convertToArguments('   '), []);
});

test('arguments with a quote in the wrong place are refused', () => {
    for (const text of ['"unterminated', '"a" b', 'x"y"']) {
        assert.throws(() => convertToArguments(text), /quote|quoted/);
    }
});

test('a page source becomes a tree with readable values', () => {
    const page = new PageSource(
        '<?xml version="1.0"?><Application><JFrame id="/a" text="A &amp; B &#x41;&#10;">'
        + '<JLabel id="/a/b" text=\'"x"\' />'
        + '</JFrame></Application>',
        0
    );

    assert.equal(page.root.children.length, 1);
    assert.equal(page.findNode('/a').attributes.text, 'A & B A\n');
    assert.equal(page.findNode('/a/b').attributes.text, '"x"');
    assert.equal(page.findNode('/a/b').parent, page.findNode('/a'));
    assert.equal(page.findNode('/missing'), null);
});

test('a page source that is cut off is refused', () => {
    for (const xml of ['', '<Application>', '<Application><JFrame id="/a', '<Application a>']) {
        assert.throws(() => new PageSource(xml, 0), /not complete/);
    }
});

test('locators prefer the name and leave out names that Java made up', () => {
    const page = new PageSource(
        '<Application><JFrame id="/f" name="frame0"><JTable id="/f/t" name="orders">'
        + '<Cell id="/f/t/1" column="Id" text="it\'s"/><Row id="/f/t/2"/><Row id="/f/t/3"/></JTable>'
        + '<JTextField id="/f/n" name="user" text="Ada"/></JFrame></Application>',
        0
    );
    const getValues = (id) => newLocatorCandidates(page.findNode(id)).map(({ value }) => value);

    assert.deepEqual(getValues('/f/n'), [
        'user',
        "//JTextField[@name='user']",
        "//JTextField[@text='Ada']",
        '/f/n'
    ]);
    assert.deepEqual(getValues('/f'), ['/f']);
    assert.deepEqual(getValues('/f/t/3'), ["//JTable[@name='orders']//Row[2]", '/f/t/3']);
    assert.deepEqual(getValues('/f/t/1'), [
        '//Cell[@column=\'Id\' and @text="it\'s"]',
        '//JTable[@name=\'orders\']//Cell[@column=\'Id\' and @text="it\'s"]',
        '/f/t/1'
    ]);
    assert.deepEqual(newLocatorCandidates(page.root), []);
});

test('actions follow the type of the control', () => {
    const getIds = (options) => getActions({ isEditable: false, isWindow: false, ...options }).map(({ id }) => id);

    assert.deepEqual(getIds({ type: 'JButton' }), ['click']);
    assert.deepEqual(getIds({ isEditable: true, type: 'JTextField' }), ['click', 'sendText', 'clear']);
    assert.deepEqual(getIds({ type: 'JList' }), ['click', 'selectItem']);
    assert.deepEqual(getIds({ type: 'Node' }), ['click', 'expand', 'collapse']);
    assert.deepEqual(getIds({ type: 'JInternalFrame' }), ['click', 'activate', 'maximize', 'restore', 'close']);
    assert.deepEqual(getIds({ isWindow: true, type: 'JFrame' }), []);
});

test('the form and the JSON describe the same capabilities', () => {
    const start = { other: 1, 'swing:options': { extra: true, workingDirectory: 'C:/old' } };
    const fields = {
        app: 'orders.jar',
        arguments: '--user "Ada Lovelace" "say ""hi"""',
        javaArguments: '',
        javaPath: '',
        mainClass: '',
        processId: '42',
        windowTitle: '',
        workingDirectory: ''
    };
    const actual = newCapabilities(start, fields);

    assert.deepEqual(actual, {
        other: 1,
        'swing:options': {
            app: 'orders.jar',
            arguments: ['--user', 'Ada Lovelace', 'say "hi"'],
            attach: { processId: 42 },
            extra: true
        }
    });
    assert.deepEqual(getFormFields(actual), fields);
    assert.deepEqual(newCapabilities({}, getFormFields({})), {});
    assert.deepEqual(splitArguments('  a   "" b '), ['a', '', 'b']);
});

test('capabilities have to be an object', () => {
    assert.deepEqual(readCapabilities(' '), {});
    assert.throws(() => readCapabilities('[1]'), /JSON object/);
    assert.throws(() => readCapabilities('{'), SyntaxError);
});

test('saved sets are replaced, renamed and removed by name', () => {
    const first = setCapabilitySet([], { capabilities: '{}', driverUrl: 'http://a', name: ' Orders ' });
    const second = setCapabilitySet(first, { capabilities: '{}', driverUrl: 'http://b', name: 'billing' });
    const replaced = setCapabilitySet(second, { capabilities: '{}', driverUrl: 'http://c', name: 'ORDERS' });

    assert.deepEqual(second.map(({ name }) => name), ['billing', 'Orders']);
    assert.deepEqual(replaced.map(({ driverUrl }) => driverUrl), ['http://b', 'http://c']);
    assert.throws(() => renameCapabilitySet(second, 'billing', 'orders'), /Another set/);
    assert.deepEqual(renameCapabilitySet(second, 'billing', 'Zeta').map(({ name }) => name), ['Orders', 'Zeta']);
    assert.deepEqual(removeCapabilitySet(second, 'orders').map(({ name }) => name), ['billing']);
    assert.equal(getCapabilitiesText({ capabilities: { a: 1 } }), '{\n    "a": 1\n}');
});

test('a place on a scaled screenshot becomes a place in the application', () => {
    const view = { height: 200, width: 400, window: { height: 400, width: 800, x: 100, y: 50 } };

    assert.deepEqual(convertToApplicationPoint(view, 10, 20), { x: 120, y: 90 });
    assert.equal(convertToApplicationPoint({ ...view, window: null }, 10, 20), null);
});

test('a frame is scaled, cut at the window, and keeps its label visible', () => {
    const view = { height: 200, width: 400, window: { height: 400, width: 800, x: 100, y: 50 } };
    const getFrame = (x, y, width, height) => newFrame(view, { height, width, x, y });

    assert.deepEqual(getFrame(200, 150, 100, 40), { height: 20, left: 50, tagTop: 30, top: 50, width: 50 });
    assert.deepEqual(getFrame(100, 50, 100, 40), { height: 20, left: 0, tagTop: 22, top: 0, width: 50 });
    assert.deepEqual(getFrame(0, 0, 2000, 2000), { height: 200, left: 0, tagTop: 0, top: 0, width: 400 });
    assert.equal(getFrame(2000, 150, 100, 40), null);
    assert.equal(getFrame(200, 150, 0, 0), null);
});

test('live inspection searches only the newest place and reports each control once', async () => {
    const hits = [];
    const searched = [];
    const live = new LiveInspector({ onError: assert.fail, onHit: (hit) => hits.push(hit.id) });
    let release;
    const gate = new Promise((resolve) => {
        release = resolve;
    });
    const search = (id) => async () => {
        searched.push(id);
        await gate;

        return { id };
    };

    // The second place is replaced by the third while the first is still searched.
    const first = live.update('1', search('a'));
    live.update('2', search('b'));
    live.update('3', search('c'));
    release();
    await first;
    await live.update('4', search('c'));

    assert.deepEqual(searched, ['a', 'c', 'c']);
    assert.deepEqual(hits, ['a', 'c']);
});

test('live inspection stops while it is paused and survives a failed search', async () => {
    const errors = [];
    const hits = [];
    const live = new LiveInspector({
        onError: (error) => errors.push(error.message),
        onHit: (hit) => hits.push(hit.id)
    });

    await live.update('1', async () => {
        throw new Error('busy');
    });
    live.isPaused = true;
    await live.update('2', async () => ({ id: 'a' }));
    live.isPaused = false;
    await live.update('3', async () => ({ id: 'b' }));

    assert.deepEqual(errors, ['busy']);
    assert.deepEqual(hits, ['b']);
});
