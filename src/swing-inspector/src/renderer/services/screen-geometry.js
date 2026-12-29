// The width of a frame, in pixels on the screen.
export const FRAME_WIDTH_PIXELS = 2;

// The height of the label above a frame, in pixels on the screen.
export const TAG_HEIGHT_PIXELS = 18;

/**
 * Converts a place on the shown screenshot to the coordinates of the application.
 *
 * @param {object} view - The screenshot on the page, as `{ width, height }`, and the window it shows as `window`.
 * @param {number} x - The distance from the left edge of the shown picture.
 * @param {number} y - The distance from its top edge.
 * @returns {{x: number, y: number}|null} The place, or null without a screenshot.
 */
export function convertToApplicationPoint(view, x, y) {
    const isEmpty = !view.window || view.width === 0 || view.height === 0;

    if (isEmpty) {
        return null;
    }

    return {
        x: view.window.x + Math.floor(x * view.window.width / view.width),
        y: view.window.y + Math.floor(y * view.window.height / view.height)
    };
}

/**
 * Places a frame and its label on the shown screenshot.
 *
 * @param {object} view - The screenshot, as for convertToApplicationPoint.
 * @param {object} rectangle - The control in the coordinates of the application.
 * @returns {object|null} The frame and the top of its label in page pixels, or null outside the window.
 */
export function newFrame(view, rectangle) {
    const isEmpty = !view.window || view.width === 0 || rectangle.width <= 0 || rectangle.height <= 0;

    if (isEmpty) {
        return null;
    }

    // Convert both corners and cut the frame at the edges of the window.
    const scaleX = view.width / view.window.width;
    const scaleY = view.height / view.window.height;
    const left = Math.max(0, (rectangle.x - view.window.x) * scaleX);
    const top = Math.max(0, (rectangle.y - view.window.y) * scaleY);
    const right = Math.min(view.width, (rectangle.x + rectangle.width - view.window.x) * scaleX);
    const bottom = Math.min(view.height, (rectangle.y + rectangle.height - view.window.y) * scaleY);
    const isOutside = right <= left || bottom <= top;

    if (isOutside) {
        return null;
    }

    return {
        height: bottom - top,
        left,
        tagTop: getTagTop(top, bottom, view.height),
        top,
        width: right - left
    };
}

/**
 * Finds the place for the label: above the frame, or else below, or else inside.
 *
 * @param {number} top - The top of the control.
 * @param {number} bottom - The bottom of the control.
 * @param {number} height - The height of the picture.
 * @returns {number} The top of the label.
 */
function getTagTop(top, bottom, height) {
    const above = top - FRAME_WIDTH_PIXELS - TAG_HEIGHT_PIXELS;

    if (above >= 0) {
        return above;
    }

    const below = bottom + FRAME_WIDTH_PIXELS;
    const isBelowVisible = below + TAG_HEIGHT_PIXELS <= height;

    return isBelowVisible
        ? below
        : top;
}
