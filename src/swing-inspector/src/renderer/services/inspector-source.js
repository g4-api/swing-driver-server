import { getActions } from './action-catalog.js';
import { DriverError } from './driver-client.js';
import { newLocatorCandidates } from './locator-candidates.js';

import {
    PageSource,
    getDescendants,
    getId,
    getWindow
} from './page-source.js';

// The most matches of a locator test that get a frame.
export const MAXIMUM_MATCHES = 50;

// The attributes of the short view.
const BASIC_ATTRIBUTES = new Set([
    'id',
    'type',
    'name',
    'text',
    'label',
    'tooltip',
    'value',
    'enabled',
    'x',
    'y',
    'width',
    'height'
]);

// How old the page source may be while the mouse moves.
const HOVER_AGE_MILLISECONDS = 1000;

// How old the page source may be for a control the user looks at.
const SELECTION_AGE_MILLISECONDS = 250;

/**
 * Shows one application to the inspector: its tree, its controls, and the actions on them.
 *
 * @remarks
 * The source owns a cache of the page source, because one selection asks for several things at once.
 * Every action drops the cache, since it can change the whole application.
 */
export class InspectorSource {
    /**
     * Creates a source for an open session.
     *
     * @param {object} client - The client of the session. The source ends it.
     * @param {string} displayName - The name for the list of sources.
     */
    constructor(client, displayName) {
        this.client = client;
        this.displayName = displayName;
        this.applicationProcessId = 0;
        this.page = null;
        this.reading = null;
    }

    /** Tells whether the application is on the desktop of the user, so frames and hovering work there. */
    get isLocal() {
        return this.client.isLocal;
    }

    /** Leaves the application. A session that another program created stays open. */
    close() {
        return this.client.removeSession();
    }

    /**
     * Runs a locator exactly as the driver does.
     *
     * @param {string} strategy - The match method.
     * @param {string} value - The locator.
     * @returns {Promise<{count: number, hits: object[]}>} The number of matches, and the first ones for the frames.
     */
    async findElements(strategy, value) {
        const references = await this.client.findElements(strategy, value);
        const page = await this.getPage(0);
        const hits = [];

        for (const reference of references.slice(0, MAXIMUM_MATCHES)) {
            const node = page.findNode(await this.client.getAttribute(reference, 'id'));

            if (node) {
                hits.push(newHit(node));
            }
        }

        return { count: references.length, hits };
    }

    /** Finds the path of the control with the keyboard focus, or null when no control has it. */
    async getFocusedId() {
        const page = await this.getPage(SELECTION_AGE_MILLISECONDS);
        const focused = getDescendants(page.root, false).findLast((node) => node.attributes.focused === 'true');

        return focused
            ? getId(focused)
            : null;
    }

    /** Finds the control at a place of the screenshot, given in the coordinates of the application. */
    async getHitAt(point) {
        return this.getHit(await this.client.findElementAt(point));
    }

    /** Finds the control under the mouse, or null when the mouse is somewhere else. */
    async getHitAtPointer() {
        return this.getHit(await this.client.findElementAtPointer());
    }

    /**
     * Suggests locators for a control and lets the driver search for each one.
     *
     * @param {string} id - The path of the control.
     * @returns {Promise<object[]>} The suggestions with the number of matches.
     */
    async getLocators(id) {
        const page = await this.getPage(SELECTION_AGE_MILLISECONDS);
        const node = page.findNode(id);
        const candidates = node
            ? newLocatorCandidates(node)
            : [];

        if (candidates.length === 0) {
            return [];
        }

        // Compare references and not paths, because only a reference is the control itself.
        const target = await this.getReference(id);
        const locators = [];

        for (const candidate of candidates) {
            const matches = await this.client.findElements(candidate.strategy, candidate.value);
            locators.push({
                ...candidate,
                isUnique: matches.length === 1 && matches[0] === target,
                matchCount: matches.length
            });
        }

        return locators;
    }

    /**
     * Finds a neighbour of a control in the tree.
     *
     * @param {string} id - The path of the control.
     * @param {string} direction - One of parent, firstChild, lastChild, nextSibling and previousSibling.
     * @returns {Promise<string|null>} The path of the neighbour, or null when there is none.
     */
    async getRelativeId(id, direction) {
        const node = (await this.getPage(SELECTION_AGE_MILLISECONDS)).findNode(id);

        if (!node) {
            return null;
        }

        const siblings = node.parent?.children ?? [];
        const position = siblings.indexOf(node);
        const relatives = {
            firstChild: node.children[0],
            lastChild: node.children.at(-1),
            nextSibling: siblings[position + 1],
            parent: node.parent,
            previousSibling: siblings[position - 1]
        };
        const relative = relatives[direction];

        return relative
            ? getId(relative)
            : null;
    }

    /** Reads the application fresh and returns the top of its tree. */
    async getRoot() {
        return (await this.getPage(0)).root;
    }

    /** Takes a screenshot of the current window together with the place of that window. */
    async getScreenCapture() {
        const page = await this.getPage(0);
        const window = await this.getCurrentWindow(page);
        const image = await this.client.getScreenshot();
        const windowId = await this.client.getAttribute(window, 'id');
        const node = page.findNode(windowId);

        return {
            image,
            windowId,
            windowRectangle: node
                ? newRectangle(node)
                : null
        };
    }

    /** Reads the screens of the computer of the application, the main one first. */
    getScreens() {
        return this.client.getScreens();
    }

    /** Reads everything the details pane shows about a control, or null when the control is gone. */
    async getSnapshot(id) {
        const page = await this.getPage(SELECTION_AGE_MILLISECONDS);
        const node = page.findNode(id);

        if (!node) {
            return null;
        }

        const window = getWindow(node);
        const ancestorIds = [];

        // Collect the way down from the application, which the tree opens step by step.
        for (let parent = node.parent; parent; parent = parent.parent) {
            ancestorIds.unshift(getId(parent));
        }

        return {
            actions: getActions({
                isEditable: node.attributes.editable === 'true',
                isWindow: window === null || window === node,
                type: node.name
            }),
            ancestorIds,
            properties: Object.entries(node.attributes).map(([name, value]) => ({
                isBasic: BASIC_ATTRIBUTES.has(name),
                name,
                value
            })),
            rectangle: newRectangle(node),
            summary: newSummary(node),
            windowId: window
                ? getId(window)
                : ''
        };
    }

    /**
     * Runs one of the quick actions.
     *
     * @param {string} id - The path of the control.
     * @param {string} action - The action of the catalog.
     * @param {string} text - The text for typing and for selecting an entry.
     * @returns {Promise<void>} Completes when the application handled the action.
     */
    invokeAction(id, action, text) {
        // Selecting an entry is a click on it, exactly as a user does it.
        const selectItem = async (reference) => {
            const item = await this.client.findItem(reference, text);
            await this.client.invokeElement(item, 'click');
        };

        const commands = {
            clear: (reference) => this.client.invokeElement(reference, 'clear'),
            click: (reference) => this.client.invokeElement(reference, 'click'),
            selectItem,
            sendText: (reference) => this.client.invokeElement(reference, 'value', { text })
        };
        const command = commands[action] ?? ((reference) => this.client.invokeSwing(reference, action));

        return this.invoke(id, command);
    }

    /**
     * Calls a method, or reads or writes a property.
     *
     * @param {string} id - The path of the control.
     * @param {object} invocation - The member.
     * @param {string} invocation.kind - One of method, getProperty and setProperty.
     * @param {string} invocation.name - The name of the member.
     * @param {any[]} invocation.argumentsList - The typed values.
     * @returns {Promise<any>} The result of the driver.
     * @throws {Error} The name is missing, or a write does not have exactly one value.
     */
    async invokeMember(id, invocation) {
        const { kind, name, argumentsList } = invocation;

        if (name === '') {
            throw new Error('Enter the name of the member.');
        }

        // Without this check the driver would read the property, because the value is what makes a write.
        const isValueMissing = kind === 'setProperty' && argumentsList.length !== 1;

        if (isValueMissing) {
            throw new Error('Writing a property needs exactly one value.');
        }

        if (kind === 'method') {
            return this.invoke(id, (reference) => this.client.invokeSwing(
                reference,
                'call',
                { arguments: argumentsList, member: name }
            ));
        }

        const body = kind === 'setProperty'
            ? { name, value: argumentsList[0] }
            : { name };

        return this.invoke(id, (reference) => this.client.invokeSwing(reference, 'property', body));
    }

    /** Chooses an item in the menu bar of a window. */
    invokeMenu(windowId, path) {
        return this.invoke(windowId, async (reference) => {
            await this.client.switchWindow(reference);
            await this.client.invokeMenu(path);
        });
    }

    /** Sends a key or a text to a control. */
    sendText(id, text) {
        return this.invoke(id, (reference) => this.client.invokeElement(reference, 'value', { text }));
    }

    /** Maximizes a window. */
    setWindowMaximized(windowId) {
        return this.invoke(windowId, async (reference) => {
            await this.client.switchWindow(reference);
            await this.client.setMaximized();
        });
    }

    /** Brings a window to the front and makes it the current one. */
    switchWindow(windowId) {
        return this.invoke(windowId, (reference) => this.client.switchWindow(reference));
    }

    /**
     * Reads the current window. An own session moves on to another window when the current one was closed.
     *
     * @param {PageSource} page - The page source.
     * @returns {Promise<string>} The handle of the window.
     */
    async getCurrentWindow(page) {
        try {
            return await this.client.getWindow();
        } catch (error) {
            const isClosed = error instanceof DriverError && error.code === 'no such window';
            const isRecoverable = isClosed && this.client.isOwner && page.root.children.length > 0;

            if (!isRecoverable) {
                throw error;
            }

            const window = await this.getReference(getId(page.root.children[0]));
            await this.client.switchWindow(window);

            return window;
        }
    }

    /**
     * Describes a control that was found by its place.
     *
     * @param {string|null} reference - The reference of the driver.
     * @returns {Promise<object|null>} The control, or null when there is none.
     */
    async getHit(reference) {
        if (reference === null) {
            return null;
        }

        // The control can be newer than the page source, so read it again when it is unknown.
        const id = await this.client.getAttribute(reference, 'id');
        const node = (await this.getPage(HOVER_AGE_MILLISECONDS)).findNode(id)
            ?? (await this.getPage(SELECTION_AGE_MILLISECONDS)).findNode(id);

        return node
            ? newHit(node)
            : null;
    }

    /**
     * Returns the page source, and reads it again when it is older than the caller accepts.
     *
     * @param {number} maximumAgeMilliseconds - The accepted age at the moment of the call.
     * @returns {Promise<PageSource>} The page source.
     */
    async getPage(maximumAgeMilliseconds) {
        const requested = performance.now();

        // Join a reading that is already on its way, as long as it started late enough for this caller.
        while (this.reading !== null) {
            await this.reading.catch(() => undefined);
        }

        const isFresh = this.page !== null && requested - this.page.time <= maximumAgeMilliseconds;

        if (isFresh) {
            return this.page;
        }

        // Take the time first, so a change during the reading makes the page old and not new.
        const read = async () => {
            const time = performance.now();

            return new PageSource(await this.client.getPageSource(), time);
        };

        this.reading = read();

        try {
            this.page = await this.reading;

            return this.page;
        } finally {
            this.reading = null;
        }
    }

    /**
     * Asks the driver for the reference of a control.
     *
     * @param {string} id - The path.
     * @returns {Promise<string>} The reference.
     * @throws {DriverError} The control is gone.
     */
    async getReference(id) {
        const references = await this.client.findElements('id', id);

        if (references.length === 0) {
            throw new DriverError(
                'stale element reference',
                null,
                `'${id}' is gone. Select a control again.`
            );
        }

        return references[0];
    }

    /**
     * Runs a command on a control and forgets the page source, because the command can change everything.
     *
     * @param {string} id - The path of the control.
     * @param {Function} command - Receives the reference.
     * @returns {Promise<any>} The result of the command.
     */
    async invoke(id, command) {
        const reference = await this.getReference(id);

        try {
            return await command(reference);
        } finally {
            this.page = null;
        }
    }
}

/**
 * Describes a control for the tree. Without a text the label or the value helps to recognize it.
 *
 * @param {object} node - The control of a page source.
 * @returns {object} The path, the type, the name and the text.
 */
export function newSummary(node) {
    const { label, name = '', text, value } = node.attributes;

    return {
        id: getId(node),
        isContainer: node.children.length > 0,
        name,
        text: text || label || value || '',
        type: node.name
    };
}

/** Describes a control that was found by its place or by a locator. */
function newHit(node) {
    return {
        id: getId(node),
        rectangle: newRectangle(node),
        summary: newSummary(node)
    };
}

/** Reads the place of a control in the coordinates of Java. The application has none and gets an empty one. */
function newRectangle(node) {
    const { height = '0', width = '0', x = '0', y = '0' } = node.attributes;

    return {
        height: Number(height),
        width: Number(width),
        x: Number(x),
        y: Number(y)
    };
}
