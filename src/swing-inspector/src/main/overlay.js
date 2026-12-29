const path = require('node:path');

const {
    BrowserWindow,
    screen
} = require('electron');

const { convertToDesktop } = require('./desktop-map');

/**
 * Draws the frames on the desktop, over the inspected application.
 *
 * @remarks
 * Every display gets one transparent window that the mouse passes through. The windows are created with the first
 * frame, because an inspection of another computer needs none.
 */
class Overlay {
    /** Starts without windows. */
    constructor() {
        this.windows = new Map();
    }

    /** Closes every window of the overlay. */
    close() {
        for (const window of this.windows.values()) {
            window.destroy();
        }

        this.windows.clear();
    }

    /**
     * Shows frames and removes the earlier ones.
     *
     * @param {object[]} frames - The frames, as `{ rectangle, label, isMatch }` in the coordinates of Java.
     * @param {object[]} screens - The screens in the coordinates of Java, the main one first.
     * @returns {Promise<void>} Completes when the frames were sent to their windows.
     */
    async show(frames, screens) {
        const primary = screen.getPrimaryDisplay();
        const others = screen.getAllDisplays().filter((display) => display.id !== primary.id);
        const bounds = { others: others.map((display) => display.bounds), primary: primary.bounds };

        // Place every frame first, so a frame nobody can see creates no window.
        const placed = frames
            .map((frame) => ({ ...frame, rectangle: convertToDesktop(frame.rectangle, screens, bounds) }))
            .filter((frame) => frame.rectangle !== null);

        for (const display of [primary, ...others]) {
            const visible = placed
                .filter((frame) => testInside(frame.rectangle, display.bounds))
                .map((frame) => convertToDisplay(frame, display.bounds));

            await this.showDisplay(display, visible);
        }
    }

    /** Creates the window of a display. It never takes the focus or the mouse. */
    async newWindow(display) {
        const window = new BrowserWindow({
            ...display.bounds,
            alwaysOnTop: true,
            enableLargerThanScreen: true,
            focusable: false,
            frame: false,
            fullscreenable: false,
            hasShadow: false,
            movable: false,
            resizable: false,
            show: false,
            skipTaskbar: true,
            transparent: true,
            webPreferences: {
                preload: path.join(__dirname, 'overlay-preload.js'),
                sandbox: true
            }
        });

        // Let every click through to the application, and stay above windows that are on top themselves.
        window.setIgnoreMouseEvents(true);
        window.setAlwaysOnTop(true, 'screen-saver');
        window.setVisibleOnAllWorkspaces(true, { skipTransformProcessType: true, visibleOnFullScreen: true });
        await window.loadFile(path.join(__dirname, '..', 'overlay', 'overlay.html'));

        return window;
    }

    /** Shows the frames of one display, or hides its window when there are none. */
    async showDisplay(display, frames) {
        const known = this.windows.get(display.id);

        if (frames.length === 0) {
            known?.hide();
            return;
        }

        const window = known ?? await this.newWindow(display);
        this.windows.set(display.id, window);

        // The user can move or scale a display at any time, so the place is set again every time.
        window.setBounds(display.bounds);
        window.webContents.send('overlay:frames', frames);
        window.showInactive();
    }
}

/** Moves a frame from the coordinates of the desktop to those of one display. */
function convertToDisplay(frame, bounds) {
    return {
        ...frame,
        rectangle: {
            ...frame.rectangle,
            x: frame.rectangle.x - bounds.x,
            y: frame.rectangle.y - bounds.y
        }
    };
}

/** Tests whether the centre of a rectangle is on a display. */
function testInside(rectangle, bounds) {
    const centerX = rectangle.x + rectangle.width / 2;
    const centerY = rectangle.y + rectangle.height / 2;
    const isColumn = centerX >= bounds.x && centerX < bounds.x + bounds.width;
    const isRow = centerY >= bounds.y && centerY < bounds.y + bounds.height;

    return isColumn && isRow;
}

module.exports = { Overlay };
