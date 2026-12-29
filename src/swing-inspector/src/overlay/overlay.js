import { newElement } from '../renderer/components/elements.js';
import { newFrame } from '../renderer/services/screen-geometry.js';

/**
 * Draws the frames of one display. The page of the overlay does nothing else.
 *
 * @param {object[]} frames - The frames in the coordinates of the display.
 * @returns {void}
 */
function showFrames(frames) {
    // The display is its own picture at its own size, so the geometry of the screenshot fits here too.
    const view = {
        height: window.innerHeight,
        width: window.innerWidth,
        window: { height: window.innerHeight, width: window.innerWidth, x: 0, y: 0 }
    };
    const elements = [];

    for (const { isMatch, label, rectangle } of frames) {
        const place = newFrame(view, rectangle);

        if (place === null) {
            continue;
        }

        const suffix = isMatch
            ? '--match'
            : '--selection';
        const frame = newElement('div', `overlay__frame overlay__frame${suffix}`);
        const tag = newElement('div', `overlay__tag overlay__tag${suffix}`, label);

        Object.assign(frame.style, {
            height: `${place.height}px`,
            left: `${place.left}px`,
            top: `${place.top}px`,
            width: `${place.width}px`
        });
        Object.assign(tag.style, { left: `${place.left}px`, top: `${place.tagTop}px` });
        elements.push(frame, tag);
    }

    document.body.replaceChildren(...elements);

    // Move a label back that would leave the display on the right. Its width is known only now.
    for (const tag of document.querySelectorAll('.overlay__tag')) {
        const left = Math.max(0, Math.min(tag.offsetLeft, view.width - tag.offsetWidth));
        tag.style.left = `${left}px`;
    }
}

window.overlay.onFrames(showFrames);
