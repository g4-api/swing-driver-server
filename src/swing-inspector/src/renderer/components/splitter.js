// The narrowest pane that still shows its buttons, in pixels.
const MINIMUM_PANE_PIXELS = 280;

// The space that stays for the screenshot in the middle, in pixels.
const MINIMUM_MIDDLE_PIXELS = 240;

// The step of one press on an arrow key, in pixels.
const KEY_STEP_PIXELS = 24;

/**
 * Lets the user change the width of a pane with the mouse or the arrow keys.
 *
 * @param {object} options - The parts of the page.
 * @param {HTMLElement} options.splitter - The line between the panes.
 * @param {HTMLElement} options.pane - The pane that changes. The one in the middle takes the rest.
 * @param {HTMLElement} options.workspace - The container that holds the width.
 * @param {string} options.property - The CSS property with the width.
 * @param {number} options.direction - 1 when the pane is left of the line, and -1 when it is right of it.
 * @returns {void}
 */
export function connectSplitter(options) {
    const { splitter, pane, workspace, property, direction } = options;

    const setPaneWidth = (width) => {
        // The other panes keep their space, so nothing moves out of the window.
        const middle = workspace.children[2].getBoundingClientRect().width;
        const maximum = pane.getBoundingClientRect().width + middle - MINIMUM_MIDDLE_PIXELS;
        const bounded = Math.max(MINIMUM_PANE_PIXELS, Math.min(width, maximum));

        workspace.style.setProperty(property, `${bounded}px`);
    };

    splitter.addEventListener('pointerdown', (event) => {
        const startWidth = pane.getBoundingClientRect().width;
        const startX = event.clientX;
        const onPointerMove = (moveEvent) => setPaneWidth(startWidth + (moveEvent.clientX - startX) * direction);

        // The capture keeps the drag alive when the mouse leaves the thin line.
        splitter.setPointerCapture(event.pointerId);
        splitter.addEventListener('pointermove', onPointerMove);
        splitter.addEventListener(
            'lostpointercapture',
            () => splitter.removeEventListener('pointermove', onPointerMove),
            { once: true }
        );
    });

    splitter.addEventListener('keydown', (event) => {
        const steps = { ArrowLeft: -KEY_STEP_PIXELS, ArrowRight: KEY_STEP_PIXELS };
        const step = steps[event.key];

        if (step !== undefined) {
            setPaneWidth(pane.getBoundingClientRect().width + step * direction);
        }
    });
}
