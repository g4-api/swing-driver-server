import { convertToArguments } from './argument-parser.js';

import {
    DriverClient,
    DriverError
} from './driver-client.js';

import { InspectorSource } from './inspector-source.js';
import { LiveInspector } from './live-inspector.js';

// The header before the first selection.
const EMPTY_HEADER = 'Hover over a Swing control';

// Explains the empty tree before the first source.
const EMPTY_HINT = 'Choose a running Swing application above and press Inspect, or use Create session '
    + 'to inspect through a driver.';

// The errors after which a session cannot be used again.
const ENDED_KINDS = new Set(['agentNotConnected', 'applicationClosed']);

// The looks at the mouse between two looks at the keyboard focus, which reads the whole application.
const FOCUS_POLL_INTERVAL = 5;

// Explains the empty list of locators while hovering.
const PAUSE_HINT = 'Pause live inspection (Shift+F5) or select a control to get locators.';

// Explains the empty tree after a failed reading.
const UNREADABLE_HINT = 'The application could not be read. Press Refresh, or Disconnect.';

/**
 * Holds everything the window shows and runs every command of the user.
 *
 * @remarks
 * The class knows neither the page nor Electron. It changes `state` and then calls `onChange` with the name of
 * the changed part, so each component redraws only its own part, and the tests need no window.
 */
export class Inspector {
    /**
     * Creates an inspector without a source.
     *
     * @param {object} bridge - The commands of the main process.
     * @param {Function} onChange - Receives the name of the changed part of the state.
     */
    constructor(bridge, onChange) {
        this.bridge = bridge;
        this.onChange = onChange;
        this.isFocusPolling = false;
        this.lastFocusId = null;
        this.screens = [];
        this.selectionVersion = 0;
        this.source = null;
        this.tickCount = 0;

        // Hovering selects a control, and a failure of it belongs in the status line.
        this.live = new LiveInspector({
            onError: (error) => this.showError(error),
            onHit: (hit) => this.invokeCommand(() => this.select(hit.id, false))
        });

        // Everything that the window shows is in this one object, so each part can redraw itself from it.
        this.state = {
            applications: [],
            capture: null,
            header: EMPTY_HEADER,
            invokeResult: '',
            isFollowFocus: false,
            isHighlighterEnabled: true,
            isPaused: false,
            locatorHint: PAUSE_HINT,
            locators: [],
            matches: [],
            root: null,
            selectedId: '',
            snapshot: null,
            sources: [],
            status: 'Ready.',
            testResult: '',
            treeHint: EMPTY_HINT
        };
    }

    /** Tells whether something inside a window is selected, which the control commands need. */
    get isControlSelected() {
        return this.isWindowSelected && this.state.snapshot.windowId !== this.state.snapshot.summary.id;
    }

    /** Tells whether a window or something inside it is selected. */
    get isWindowSelected() {
        return Boolean(this.state.snapshot?.windowId);
    }

    /** Removes the frames of the locator test. The frame of the selection stays. */
    clearMatches() {
        this.setState('testResult', { testResult: '' });
        this.setState('frames', { matches: [] });

        return this.showDesktopFrames();
    }

    /** Ends every session that this inspector created. A driver that is already gone does not stop the others. */
    async close() {
        const sources = this.state.sources;
        this.source = null;
        this.setState('sources', { sources: [] });
        await Promise.allSettled(sources.map((source) => source.close()));
    }

    /**
     * Shows a session of a driver.
     *
     * @param {DriverClient} client - The client with the open session.
     * @returns {Promise<void>} Completes when the application was read.
     */
    connect(client) {
        const kind = client.isOwner
            ? 'session'
            : 'joined session';
        const displayName = `${client.address.host} – ${kind} ${client.sessionId.slice(0, 8)}`;

        return this.invokeCommand(() => this.addSource(new InspectorSource(client, displayName)));
    }

    /**
     * Inspects an application of this computer, or shows it when that is already done.
     *
     * @param {number} processId - The process of the application.
     * @returns {Promise<void>} Completes when the application was read.
     */
    connectApplication(processId) {
        return this.invokeCommand(async () => {
            const known = this.state.sources.find((source) => source.applicationProcessId === processId);

            if (known) {
                await this.switchSource(known);
                return;
            }

            const application = this.state.applications.find((item) => item.processId === processId);
            const displayName = getApplicationText(application);
            this.showStatus(`Connecting to ${displayName}…`);

            // The session attaches, so the driver leaves the application running at the end.
            const client = await this.newLocalClient();
            await client.newSession({ 'swing:options': { attach: { processId } } });

            const source = new InspectorSource(client, displayName);
            source.applicationProcessId = processId;
            await this.addSource(source);
        });
    }

    /** Copies a text to the clipboard. */
    copyText(text) {
        return this.invokeCommand(async () => {
            await this.bridge.copyText(text);
            this.showStatus('Copied.');
        });
    }

    /** Leaves the source on the screen and shows the last other one. */
    disconnect() {
        return this.invokeCommand(async () => {
            const source = this.source;

            if (source === null) {
                return;
            }

            // Show another source first, so nothing uses this one while it ends.
            await this.removeSource(source);
            await source.close();

            const suffix = source.client.isOwner
                ? ''
                : ' The session stays open on the driver.';
            this.showStatus(`Left ${source.displayName}.${suffix}`);
        });
    }

    /** Runs a quick action on the selection and shows what it changed. */
    invokeAction(action, text) {
        return this.invokeOnSelection(async (id) => {
            await this.source.invokeAction(id, action.id, text);

            return `${action.label}: ${id}`;
        });
    }

    /**
     * Calls a member of the selection and shows its result.
     *
     * @param {string} kind - One of method, getProperty and setProperty.
     * @param {string} name - The name of the member.
     * @param {string} argumentsText - The values as the user typed them.
     * @returns {Promise<void>} Completes when the application was read again.
     */
    invokeMember(kind, name, argumentsText) {
        return this.invokeOnSelection(async (id) => {
            this.setState('invokeResult', { invokeResult: '' });

            const invocation = {
                argumentsList: convertToArguments(argumentsText),
                kind,
                name: name.trim()
            };
            const result = await this.source.invokeMember(id, invocation);
            const invokeResult = typeof result === 'string'
                ? result
                : JSON.stringify(result);
            this.setState('invokeResult', { invokeResult });

            return `${kind} ${invocation.name}: ${id}`;
        });
    }

    /** Chooses an item in the menu bar of the selected window. The path has the form `File > Open`. */
    invokeMenu(pathText) {
        return this.invokeOnSelection(async () => {
            const path = pathText
                .split('>')
                .map((item) => item.trim())
                .filter((item) => item !== '');
            await this.source.invokeMenu(this.state.snapshot.windowId, path);

            return `Chose ${path.join(' > ')}.`;
        });
    }

    /** Selects a neighbour of the selection in the tree. */
    moveSelection(direction) {
        return this.invokeCommand(async () => {
            const isNothingSelected = this.source === null || this.state.selectedId === '';

            if (isNothingSelected) {
                return;
            }

            const target = await this.source.getRelativeId(this.state.selectedId, direction);

            if (target === null) {
                this.showStatus('There is no control in that direction.');
                return;
            }

            // Hovering would take the selection back at once, so it is paused first.
            this.setPaused(true);
            await this.select(target, true);
        });
    }

    /**
     * Selects the control at a place of the screenshot.
     *
     * @param {{x: number, y: number}|null} point - The place in the coordinates of the application.
     * @returns {Promise<void>} Completes when the control is shown.
     */
    selectAt(point) {
        return this.invokeCommand(async () => {
            const hit = this.source === null || point === null
                ? null
                : await this.source.getHitAt(point);

            if (hit === null) {
                this.showStatus('There is no control at that place.');
                return;
            }

            this.setPaused(true);
            await this.select(hit.id, true);
        });
    }

    /** Selects a control of the tree. */
    selectNode(id) {
        return this.invokeCommand(async () => {
            this.setPaused(true);
            await this.select(id, true);
        });
    }

    /** Shows one of the open sources. */
    selectSource(source) {
        return this.invokeCommand(async () => {
            if (source !== this.source) {
                await this.switchSource(source);
            }
        });
    }

    /** Sends a key to the selection. */
    sendKey(key) {
        return this.invokeOnSelection(async (id) => {
            await this.source.sendText(id, key.text);

            return `Sent ${key.name} to ${id}.`;
        });
    }

    /** Switches the selection of the control with the keyboard focus. */
    setFollowFocus(isFollowFocus) {
        this.lastFocusId = null;
        this.setState('switches', { isFollowFocus });
    }

    /** Switches the frames. */
    setHighlighterEnabled(isHighlighterEnabled) {
        this.setState('switches', { isHighlighterEnabled });
        this.onChange('frames');

        return this.showDesktopFrames();
    }

    /**
     * Pauses or resumes the selection by the mouse.
     *
     * @param {boolean} isPaused - The new state.
     * @returns {void}
     */
    setPaused(isPaused) {
        if (isPaused === this.state.isPaused) {
            return;
        }

        this.live.isPaused = isPaused;
        this.setState('switches', { isPaused });

        // Resuming starts fresh, so the control under the mouse is selected again.
        if (!isPaused) {
            this.live.reset();
            this.setState('frames', { matches: [] });
            this.showDesktopFrames();
        }
    }

    /** Maximizes the window of the selection. */
    setWindowMaximized() {
        return this.invokeOnSelection(async () => {
            await this.source.setWindowMaximized(this.state.snapshot.windowId);

            return 'The window is maximized.';
        });
    }

    /** Pauses or resumes, and reads the locators that hovering leaves out. */
    switchPause() {
        this.setPaused(!this.state.isPaused);

        const isLocatorsMissing = this.state.isPaused && this.state.selectedId !== '';

        return isLocatorsMissing
            ? this.invokeCommand(() => this.readLocators(this.state.selectedId))
            : Promise.resolve();
    }

    /** Brings the window of the selection to the front. */
    switchWindow() {
        return this.invokeOnSelection(async () => {
            await this.source.switchWindow(this.state.snapshot.windowId);

            return 'The window is in front.';
        });
    }

    /** Runs a locator and puts a frame around every match. */
    testLocator(strategy, value) {
        return this.invokeCommand(async () => {
            this.setState('testResult', { testResult: '' });

            const { count, hits } = await this.source.findElements(strategy, value);
            const matches = hits.map((hit, index) => ({
                label: `#${index + 1}  ${getHeader(hit.summary)}`,
                rectangle: hit.rectangle
            }));
            const testResult = count === 1
                ? '1 match'
                : `${count} matches`;

            // Hovering would remove the frames at once, so it is paused first.
            this.setPaused(true);
            this.setState('testResult', { testResult });
            this.setState('frames', { matches });
            await this.showDesktopFrames();
        });
    }

    /** Lists the Swing applications of this computer. */
    updateApplications() {
        return this.invokeCommand(async () => {
            this.showStatus('Looking for Swing applications…');

            const client = await this.newLocalClient();
            const applications = await client.getApplications();
            this.setState('applications', { applications });

            const message = applications.length === 0
                ? 'No Swing application is running on this computer.'
                : `${applications.length} Swing application(s) on this computer.`;
            this.showStatus(message);
        });
    }

    /**
     * Follows the mouse over the screenshot.
     *
     * @param {{x: number, y: number}|null} point - The place in the coordinates of the application.
     * @returns {Promise<void>} Completes when no newer place waits.
     */
    updateCanvas(point) {
        const source = this.source;
        const isOutside = source === null || point === null;

        if (isOutside) {
            return Promise.resolve();
        }

        return this.live.update(`canvas ${point.x},${point.y}`, () => source.getHitAt(point));
    }

    /**
     * Follows the mouse over the desktop and the keyboard focus. The window calls this several times a second.
     *
     * @param {{x: number, y: number}} point - The place of the mouse. It only tells whether the mouse moved,
     * because the application itself knows best what is under it.
     * @returns {Promise<void>} Completes when the looks are done.
     */
    async updateCursor(point) {
        const source = this.source;

        if (source === null) {
            return;
        }

        // Only an application of this computer is under the mouse of this computer.
        if (source.isLocal) {
            await this.live.update(`desktop ${point.x},${point.y}`, () => source.getHitAtPointer());
        }

        this.tickCount++;

        // Look for the focus less often than for the mouse, because it changes less often.
        const { isFollowFocus, isPaused } = this.state;
        const isFocusTick = this.tickCount % FOCUS_POLL_INTERVAL === 0;
        const isFocusWanted = isFocusTick && isFollowFocus && !isPaused && !this.isFocusPolling;

        if (!isFocusWanted) {
            return;
        }

        // Look only once at a time, so a slow application does not collect waiting requests.
        this.isFocusPolling = true;
        await this.invokeCommand(() => this.selectFocused());
        this.isFocusPolling = false;
    }

    /** Takes a new screenshot. */
    updateScreen() {
        return this.invokeCommand(() => this.readScreen());
    }

    /** Reads the application on the screen again. */
    updateSource() {
        return this.invokeCommand(() => this.readSource());
    }

    /** Adds an open source and shows it. */
    addSource(source) {
        this.setState('sources', { sources: [...this.state.sources, source] });

        return this.switchSource(source);
    }

    /** Removes everything that belongs to the source on the screen. */
    clearState() {
        this.live.reset();
        this.lastFocusId = null;

        // Raise the version, so an answer that is still on its way is not shown.
        this.selectionVersion++;
        this.screens = [];
        this.setState('all', {
            capture: null,
            header: EMPTY_HEADER,
            invokeResult: '',
            locatorHint: PAUSE_HINT,
            locators: [],
            matches: [],
            root: null,
            selectedId: '',
            snapshot: null,
            testResult: ''
        });

        return this.showDesktopFrames();
    }

    /**
     * Runs a command and reports its failure in the status line.
     *
     * @param {Function} command - The command.
     * @returns {Promise<void>} Completes in every case.
     */
    async invokeCommand(command) {
        try {
            await command();
        } catch (error) {
            await this.showError(error);
        }
    }

    /**
     * Runs a command on the selection and shows the application after it.
     *
     * @param {Function} command - Receives the path of the control and returns the text for the status line.
     * @returns {Promise<void>} Completes in every case.
     */
    invokeOnSelection(command) {
        return this.invokeCommand(async () => {
            // Keep the control, because hovering can select another one while the command runs.
            const id = this.state.selectedId;
            const status = await command(id);

            // The control itself can be gone, for example together with its dialog.
            await this.readScreen();
            this.setState('tree', { root: await this.source.getRoot() });
            await this.select(id, true);
            this.showStatus(status);
        });
    }

    /** Returns a client of the driver that belongs to the inspector, and starts that driver when needed. */
    async newLocalClient() {
        const address = await this.bridge.startDriver();

        return new DriverClient(address, this.bridge.sendRequest);
    }

    /** Gets the locators of a control and shows them, unless another control was selected meanwhile. */
    async readLocators(id) {
        this.setState('locators', { locatorHint: 'Checking locators…', locators: [] });

        const locators = await this.source.getLocators(id);

        if (id !== this.state.selectedId) {
            return;
        }

        const locatorHint = locators.length === 0
            ? 'The application itself has no locator.'
            : 'The driver searched for each of these just now.';
        this.setState('locators', { locatorHint, locators });
    }

    /** Takes a screenshot of the source on the screen. */
    async readScreen() {
        const source = this.source;

        if (source === null) {
            return;
        }

        const capture = await source.getScreenCapture();

        if (source === this.source) {
            this.setState('screen', { capture });
        }
    }

    /** Reads the source on the screen. */
    async readSource() {
        await this.clearState();
        const source = this.source;

        if (source === null) {
            this.setState('tree', { treeHint: EMPTY_HINT });
            return;
        }

        this.setState('tree', { treeHint: UNREADABLE_HINT });
        this.showStatus(`Reading ${source.displayName}…`);

        const root = await source.getRoot();

        // Another source was chosen while this one was read.
        if (source !== this.source) {
            return;
        }

        this.setState('tree', { root, treeHint: '' });

        if (source.isLocal) {
            this.screens = await source.getScreens();
        }

        await this.readScreen();
        this.showStatus(`${source.displayName}: ${root.children.length} window(s).`);
    }

    /** Takes a source from the list and shows the last other one. */
    async removeSource(source) {
        const sources = this.state.sources.filter((item) => item !== source);
        this.setState('sources', { sources });

        if (source === this.source) {
            await this.switchSource(sources.at(-1) ?? null);
        }
    }

    /**
     * Shows a control. Locators take several searches, so hovering leaves them out.
     *
     * @param {string} id - The path of the control.
     * @param {boolean} isDeliberate - Whether the user chose the control, and not only passed over it.
     * @returns {Promise<void>} Completes when everything about the control is shown.
     */
    async select(id, isDeliberate) {
        // Number the selections, so a slow answer cannot replace a newer one.
        this.selectionVersion++;
        const version = this.selectionVersion;
        const snapshot = await this.source.getSnapshot(id);

        // A newer selection already owns the window.
        if (version !== this.selectionVersion) {
            return;
        }

        // Keep the old selection when the control disappeared meanwhile.
        if (snapshot === null) {
            this.showStatus(`${id} is gone.`);
            return;
        }

        // Redraw the tree before the selection, because the new control can be missing in the old tree.
        this.setState('tree', { root: this.source.page?.root ?? this.state.root });
        this.setState('selection', { header: getHeader(snapshot.summary), selectedId: id, snapshot });
        this.showStatus(`Selected ${id}`);
        await this.showDesktopFrames();

        // Search for locators only when the user stays at the control.
        const isStaying = isDeliberate || this.state.isPaused;

        if (isStaying) {
            await this.readLocators(id);
            return;
        }

        this.setState('locators', { locatorHint: PAUSE_HINT, locators: [] });
    }

    /** Selects the control with the keyboard focus when it changed. */
    async selectFocused() {
        const id = await this.source.getFocusedId();
        const isFocusMoved = id !== null && id !== this.lastFocusId;

        if (isFocusMoved) {
            this.lastFocusId = id;
            await this.select(id, true);
        }
    }

    /** Changes the state and tells the window which part it has to redraw. */
    setState(part, changes) {
        Object.assign(this.state, changes);
        this.onChange(part);
    }

    /** Puts the frames on the desktop, or removes them. */
    showDesktopFrames() {
        const { header, isHighlighterEnabled, matches, snapshot } = this.state;
        const isVisible = isHighlighterEnabled && this.source?.isLocal && this.screens.length > 0;
        const selection = snapshot === null
            ? []
            : [{ isMatch: false, label: header, rectangle: snapshot.rectangle }];
        const frames = isVisible
            ? [...selection, ...matches.map((match) => ({ ...match, isMatch: true }))]
            : [];

        return this.bridge.showFrames(frames, this.screens);
    }

    /** Reports a failure. An application that ended takes its source with it. */
    async showError(error) {
        const isDriverError = error instanceof DriverError;
        const isEnded = isDriverError && (ENDED_KINDS.has(error.kind) || error.code === 'invalid session id');
        const source = this.source;
        const isSourceEnded = isEnded && source !== null;

        if (isSourceEnded) {
            await this.invokeCommand(() => this.removeSource(source));

            // The session can still exist without its application, and nobody else would end it.
            await source.close().catch(() => undefined);
            this.showStatus(`${source.displayName} has ended.`);
            return;
        }

        const message = isDriverError
            ? `${error.code}: ${error.message}`
            : error.message;
        this.showStatus(message);
    }

    /** Shows a text in the status line. */
    showStatus(status) {
        this.setState('status', { status });
    }

    /** Shows another source, or the start page without one. */
    switchSource(source) {
        this.source = source;
        this.onChange('sources');

        return this.readSource();
    }
}

/**
 * Describes a running application for the list.
 *
 * @param {object} application - The application of the driver.
 * @returns {string} The title of its first window, its main class or the file name of its jar, and the process.
 */
export function getApplicationText(application) {
    // Java names the whole path of a jar, which is too long for the list and hides the file name at its end.
    const program = application.mainClass?.endsWith('.jar')
        ? application.mainClass.split(/[\\/]/).pop()
        : application.mainClass;
    const name = application.windowTitles?.[0] || program || 'Java application';

    return `${name} (${application.processId})`;
}

/** Joins the type and the name of a control for its header. */
function getHeader(summary) {
    return `${summary.type}  ${summary.name}`.trimEnd();
}
