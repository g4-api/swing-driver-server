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

    // Draw every frame that is at least partly on this display; the other displays draw the rest.
    for (const { isMatch, label, rectangle } of frames) {
        const place = newFrame(view, rectangle);

        if (place === null) {
            continue;
        }

        // The colors tell the matches of a locator from the selected control.
        const suffix = isMatch
            ? '--match'
            : '--selection';
        const frame = newElement('div', `overlay__frame overlay__frame${suffix}`);
        const tag = newElement('div', `overlay__tag overlay__tag${suffix}`, label);

        // Only the script knows the place, so it is the one style that is not in the stylesheet.
        Object.assign(frame.style, {
            height: `${place.height}px`,
            left: `${place.left}px`,
            top: `${place.top}px`,
            width: `${place.width}px`
        });
        Object.assign(tag.style, { left: `${place.left}px`, top: `${place.tagTop}px` });
        elements.push(frame, tag);
    }

    // Replace all frames at once, so an old one never stays beside a new one.
    document.body.replaceChildren(...elements);

    // Move a label back that would leave the display on the right. Its width is known only now.
    for (const tag of document.querySelectorAll('.overlay__tag')) {
        const left = Math.max(0, Math.min(tag.offsetLeft, view.width - tag.offsetWidth));
        tag.style.left = `${left}px`;
    }
}

window.overlay.onFrames(showFrames);
