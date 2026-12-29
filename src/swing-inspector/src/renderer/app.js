import { DetailsPanel } from './components/details-panel.js';
import { ElementTree } from './components/element-tree.js';

import {
    getElement,
    setOptions
} from './components/elements.js';

import {
    initializeIcons,
    newIcon
} from './components/icons.js';

import { ScreenCanvas } from './components/screen-canvas.js';
import { SessionDialog } from './components/session-dialog.js';
import { connectSplitter } from './components/splitter.js';

import {
    Inspector,
    getApplicationText
} from './services/inspector.js';

// The time between two looks at the mouse. Shorter ones do not feel faster, and longer ones feel slow.
const CURSOR_INTERVAL_MILLISECONDS = 120;

// The commands of the main process, which is the only way out of this page.
const bridge = window.inspector;

const inspector = new Inspector(bridge, onStateChanged);
const canvas = new ScreenCanvas({
    onHover: (point) => inspector.updateCanvas(point),
    onSelect: (point) => inspector.selectAt(point)
});
const details = new DetailsPanel(inspector);
const dialog = new SessionDialog(bridge, inspector);
const tree = new ElementTree(getElement('element-tree'), (id) => inspector.selectNode(id));

// Tells each part of the state which parts of the page show it.
const VIEWS = {
    applications: showApplications,
    frames: showFrames,
    invokeResult: () => details.showResults(),
    locators: () => details.showLocators(),
    screen: () => canvas.setCapture(inspector.state.capture),
    selection: showSelection,
    sources: showSources,
    status: showStatus,
    switches: showSwitches,
    testResult: () => details.showResults(),
    tree: showTree
};

/** Connects the buttons, switches and shortcuts with the commands of the inspector. */
function connectCommands() {
    const commands = {
        'create-session': () => dialog.open(),
        disconnect: () => inspector.disconnect(),
        'inspect-application': () => inspector.connectApplication(Number(getElement('application').value)),
        'refresh-applications': () => inspector.updateApplications(),
        'refresh-screen': () => inspector.updateScreen(),
        'refresh-tree': () => inspector.updateSource(),
        'toggle-pause': () => inspector.switchPause()
    };

    for (const [id, command] of Object.entries(commands)) {
        getElement(id).addEventListener('click', command);
    }

    for (const button of document.querySelectorAll('[data-direction]')) {
        button.addEventListener('click', () => inspector.moveSelection(button.dataset.direction));
    }

    getElement('follow-focus').addEventListener('change', (event) => inspector.setFollowFocus(event.target.checked));
    getElement('highlighter').addEventListener(
        'change',
        (event) => inspector.setHighlighterEnabled(event.target.checked)
    );
    getElement('source').addEventListener(
        'change',
        (event) => inspector.selectSource(inspector.state.sources[Number(event.target.value)])
    );

    bridge.onShortcut((command) => command === 'switchPause'
        ? inspector.switchPause()
        : inspector.moveSelection(command));

    // The window waits for this answer, so the applications of the sessions do not stay open.
    bridge.onClosing(async () => {
        await inspector.close();
        bridge.completeClose();
    });
}

/** Redraws the part of the page that shows a changed part of the state. */
function onStateChanged(part) {
    if (part === 'all') {
        Object.values(VIEWS).forEach((show) => show());
        return;
    }

    VIEWS[part]();
}

/** Shows the applications of this computer. */
function showApplications() {
    const items = inspector.state.applications.map((application) => ({
        text: getApplicationText(application),
        value: `${application.processId}`
    }));

    setOptions(getElement('application'), items, 'No Swing application is running');
    getElement('inspect-application').disabled = items.length === 0;
}

/** Shows the frames of the selection and of the matches on the screenshot. */
function showFrames() {
    const { header, isHighlighterEnabled, matches, snapshot } = inspector.state;
    const isSelectionVisible = isHighlighterEnabled && snapshot !== null;
    const selection = isSelectionVisible
        ? [{ isMatch: false, label: header, rectangle: snapshot.rectangle }]
        : [];

    canvas.setFrames([...selection, ...matches.map((match) => ({ ...match, isMatch: true }))]);
}

/** Shows another control in the tree, the details and the screenshot. */
function showSelection() {
    const { selectedId, snapshot } = inspector.state;

    tree.setSelection(selectedId, snapshot?.ancestorIds ?? []);
    details.showSelection();
    showFrames();
}

/** Shows the open sources and switches off the commands that need one. */
function showSources() {
    const { sources } = inspector.state;
    const items = sources.map((source, index) => ({ text: source.displayName, value: `${index}` }));
    const isMissing = inspector.source === null;

    setOptions(getElement('source'), items, 'Nothing is inspected yet');

    if (!isMissing) {
        getElement('source').value = `${sources.indexOf(inspector.source)}`;
    }

    for (const button of document.querySelectorAll('#disconnect, #refresh-screen, #refresh-tree, [data-direction]')) {
        button.disabled = isMissing;
    }

    details.updateCommands();
}

/** Shows the status line. The title shows a long text completely. */
function showStatus() {
    const status = getElement('status-text');
    status.textContent = inspector.state.status;
    status.title = inspector.state.status;
}

/** Shows the pause button and the switches. */
function showSwitches() {
    const { isPaused } = inspector.state;
    const iconName = isPaused
        ? 'play'
        : 'pause';

    getElement('pause-icon').replaceChildren(newIcon(iconName));
    getElement('pause-label').textContent = isPaused
        ? 'Resume'
        : 'Pause';
    getElement('toggle-pause').setAttribute('aria-pressed', `${isPaused}`);
}

/** Shows the tree, or the reason why it is empty. */
function showTree() {
    const { root, treeHint } = inspector.state;
    const hint = getElement('tree-hint');

    hint.textContent = treeHint;
    hint.hidden = treeHint === '';
    tree.setRoot(root);
}

/** Follows the mouse and the keyboard focus until the window closes. */
async function startCursorLoop() {
    // The next look starts after this one, so a slow application does not collect waiting requests.
    const isFollowing = inspector.source !== null && !canvas.isHovered;

    if (isFollowing) {
        await inspector.updateCursor(await bridge.getCursor());
    }

    setTimeout(startCursorLoop, CURSOR_INTERVAL_MILLISECONDS);
}

initializeIcons(document);
connectCommands();
connectSplitter({
    direction: 1,
    pane: getElement('left-splitter').previousElementSibling,
    property: '--app-shell-left-width',
    splitter: getElement('left-splitter'),
    workspace: getElement('workspace')
});
connectSplitter({
    direction: -1,
    pane: getElement('right-splitter').nextElementSibling,
    property: '--app-shell-right-width',
    splitter: getElement('right-splitter'),
    workspace: getElement('workspace')
});
onStateChanged('all');
startCursorLoop();
inspector.updateApplications();
