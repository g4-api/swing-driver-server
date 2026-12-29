import {
    getElement,
    newElement
} from './elements.js';

import {
    convertToApplicationPoint,
    newFrame
} from '../services/screen-geometry.js';

/**
 * Shows the screenshot of the current window with the frames of the selection and the matches.
 */
export class ScreenCanvas {
    /**
     * Creates the canvas.
     *
     * @param {object} options - The callbacks. Each one receives a place in the coordinates of the application.
     * @param {Function} options.onHover - Runs when the mouse moves over the screenshot.
     * @param {Function} options.onSelect - Runs when the user clicks it.
     */
    constructor(options) {
        this.caption = getElement('screen-caption');
        this.frameHost = getElement('screen-frames');
        this.image = getElement('screen-image');
        this.stage = getElement('screen-stage');
        this.capture = null;
        this.frames = [];

        // Tells the window that the mouse is here, so it does not look at the desktop at the same time.
        this.isHovered = false;

        this.stage.addEventListener('mousemove', (event) => {
            this.isHovered = true;
            options.onHover(this.getPoint(event));
        });
        this.stage.addEventListener('mouseleave', () => {
            this.isHovered = false;
        });
        this.stage.addEventListener('click', (event) => options.onSelect(this.getPoint(event)));
        this.image.addEventListener('load', () => this.updateSize());
        new ResizeObserver(() => this.updateSize()).observe(this.stage.parentElement);
    }

    /** Shows a screenshot, or nothing. */
    setCapture(capture) {
        if (capture === this.capture) {
            return;
        }

        this.capture = capture;
        this.stage.hidden = capture === null;
        this.caption.textContent = capture?.windowId ?? '';

        if (capture !== null) {
            this.image.src = `data:image/png;base64,${capture.image}`;
        }
    }

    /**
     * Shows frames and removes the earlier ones.
     *
     * @param {object[]} frames - The frames, as `{ rectangle, label, isMatch }`.
     * @returns {void}
     */
    setFrames(frames) {
        this.frames = frames;
        this.showFrames();
    }

    /** Converts the place of the mouse. */
    getPoint(event) {
        const bounds = this.stage.getBoundingClientRect();

        return convertToApplicationPoint(this.getView(), event.clientX - bounds.left, event.clientY - bounds.top);
    }

    /** Describes the shown picture for the conversions. */
    getView() {
        return {
            height: this.stage.clientHeight,
            width: this.stage.clientWidth,
            window: this.capture?.windowRectangle ?? null
        };
    }

    /** Draws the frames at the present size of the picture. */
    showFrames() {
        const view = this.getView();
        const elements = [];

        for (const { isMatch, label, rectangle } of this.frames) {
            const place = newFrame(view, rectangle);

            // A control outside the shown window has no frame here.
            if (place === null) {
                continue;
            }

            const suffix = isMatch
                ? '--match'
                : '--selection';
            const frame = newElement('div', `screen-canvas__frame screen-canvas__frame${suffix}`);
            const tag = newElement('div', `screen-canvas__tag screen-canvas__tag${suffix}`, label);

            Object.assign(frame.style, {
                height: `${place.height}px`,
                left: `${place.left}px`,
                top: `${place.top}px`,
                width: `${place.width}px`
            });
            Object.assign(tag.style, { left: `${place.left}px`, top: `${place.tagTop}px` });
            elements.push(frame, tag);
        }

        this.frameHost.replaceChildren(...elements);

        // Move a label back that would leave the picture on the right. Its width is known only now.
        for (const tag of this.frameHost.querySelectorAll('.screen-canvas__tag')) {
            const left = Math.max(0, Math.min(tag.offsetLeft, view.width - tag.offsetWidth));
            tag.style.left = `${left}px`;
        }
    }

    /** Fits the picture into its pane without making it larger than it is. */
    updateSize() {
        const { naturalHeight, naturalWidth } = this.image;
        const { clientHeight, clientWidth } = this.stage.parentElement;
        const isEmpty = this.capture === null || naturalWidth === 0;

        if (isEmpty) {
            return;
        }

        const scale = Math.min(1, clientWidth / naturalWidth, clientHeight / naturalHeight);
        this.stage.style.width = `${Math.round(naturalWidth * scale)}px`;
        this.stage.style.height = `${Math.round(naturalHeight * scale)}px`;
        this.showFrames();
    }
}
