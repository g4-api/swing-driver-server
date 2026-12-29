import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';

import store from '../src/main/capability-set-store.js';
import desktopMap from '../src/main/desktop-map.js';
import driverProcess from '../src/main/driver-process.js';

const { convertToDesktop } = desktopMap;
const { DriverProcess } = driverProcess;
const { readCapabilitySets, saveCapabilitySets } = store;

test('saved sets survive a round trip, and a broken file gives none', async () => {
    const directory = await fs.mkdtemp(path.join(os.tmpdir(), 'swing-inspector-sets-'));
    const filePath = path.join(directory, 'nested', 'sets.json');

    try {
        assert.deepEqual(await readCapabilitySets(filePath), []);

        await saveCapabilitySets(filePath, [{ name: 'b' }, { name: ' ' }, { name: 'a' }]);
        assert.deepEqual(await readCapabilitySets(filePath), [{ name: 'a' }, { name: 'b' }]);

        await fs.writeFile(filePath, '{ broken');
        assert.deepEqual(await readCapabilitySets(filePath), []);
    } finally {
        await fs.rm(directory, { recursive: true });
    }
});

test('a control keeps its place when Java and the desktop scale differently', () => {
    // Java 8 on a screen at 150 percent counts real pixels, and the desktop counts scaled ones.
    const screens = [
        { height: 1620, width: 2880, x: 0, y: 0 },
        { height: 1080, width: 1920, x: 2880, y: 0 }
    ];
    const displays = {
        others: [{ height: 1080, width: 1920, x: 1920, y: 0 }],
        primary: { height: 1080, width: 1920, x: 0, y: 0 }
    };

    assert.deepEqual(
        convertToDesktop({ height: 30, width: 150, x: 300, y: 600 }, screens, displays),
        { height: 20, width: 100, x: 200, y: 400 }
    );
    assert.deepEqual(
        convertToDesktop({ height: 30, width: 150, x: 2900, y: 10 }, screens, displays),
        { height: 30, width: 150, x: 1940, y: 10 }
    );
    assert.equal(convertToDesktop({ height: 30, width: 150, x: -900, y: 10 }, screens, displays), null);
    assert.equal(convertToDesktop({ height: 0, width: 0, x: 0, y: 0 }, screens, displays), null);
});

test('a missing driver is named, and the next start tries again', async () => {
    const driver = new DriverProcess(path.join(os.tmpdir(), 'no-such-driver'));

    await assert.rejects(driver.start(), /The driver is missing at .*no-such-driver/);
    await assert.rejects(driver.start(), /The driver is missing/);
});
