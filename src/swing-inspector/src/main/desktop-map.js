/**
 * Converts a rectangle of a Java application to the coordinates of the desktop.
 *
 * @remarks
 * Java and the desktop can scale differently, and Java 8 does not scale at all. Both describe the same screens,
 * so the place within a screen is converted as a share of its size, and nobody has to know the scaling.
 *
 * @param {object} rectangle - The rectangle in the coordinates of Java.
 * @param {object[]} screens - The screens in the coordinates of Java, the main one first.
 * @param {object} displays - The desktop, as `{ primary, others }` with the bounds of the displays.
 * @returns {object|null} The rectangle on the desktop, or null when no screen shows it.
 */
function convertToDesktop(rectangle, screens, displays) {
    const isEmpty = rectangle.width <= 0 || rectangle.height <= 0;

    if (isEmpty) {
        return null;
    }

    // The centre decides, because a control can reach over the edge between two screens.
    const centerX = rectangle.x + rectangle.width / 2;
    const centerY = rectangle.y + rectangle.height / 2;
    const pair = getScreenPairs(screens, displays).find(({ screen }) => {
        const isColumn = centerX >= screen.x && centerX < screen.x + screen.width;
        const isRow = centerY >= screen.y && centerY < screen.y + screen.height;

        return isColumn && isRow;
    });

    if (!pair) {
        return null;
    }

    const { display, screen } = pair;
    const scaleX = display.width / screen.width;
    const scaleY = display.height / screen.height;

    return {
        height: Math.round(rectangle.height * scaleY),
        width: Math.round(rectangle.width * scaleX),
        x: display.x + Math.round((rectangle.x - screen.x) * scaleX),
        y: display.y + Math.round((rectangle.y - screen.y) * scaleY)
    };
}

/**
 * Finds the display that each screen of Java means.
 *
 * @param {object[]} screens - The screens, the main one first.
 * @param {object} displays - The displays, as for convertToDesktop.
 * @returns {{display: object, screen: object}[]} The pairs. A screen without a display is left out.
 */
function getScreenPairs(screens, displays) {
    const sortByPlace = (items) => [...items].sort((first, second) => first.x - second.x || first.y - second.y);
    const [mainScreen, ...otherScreens] = screens;

    // Both sides know the main screen. The others stand in the same order from left to right.
    const orderedScreens = [mainScreen, ...sortByPlace(otherScreens)];
    const orderedDisplays = [displays.primary, ...sortByPlace(displays.others)];

    return orderedScreens
        .slice(0, orderedDisplays.length)
        .filter((screen) => screen)
        .map((screen, index) => ({ display: orderedDisplays[index], screen }));
}

module.exports = { convertToDesktop };
