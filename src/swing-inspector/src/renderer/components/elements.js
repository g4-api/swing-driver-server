/**
 * Finds an element of the page that has to exist.
 *
 * @param {string} id - The id.
 * @returns {HTMLElement} The element.
 * @throws {Error} The page and the code do not fit together.
 */
export function getElement(id) {
    const element = document.getElementById(id);

    if (element === null) {
        throw new Error(`The page has no element with the id '${id}'.`);
    }

    return element;
}

/**
 * Creates an element with a text. The text never becomes markup, because it comes from the inspected application.
 *
 * @param {string} tag - The tag.
 * @param {string} className - The classes.
 * @param {string} [text] - The text.
 * @returns {HTMLElement} The element.
 */
export function newElement(tag, className, text = '') {
    const element = document.createElement(tag);
    element.className = className;
    element.textContent = text;

    return element;
}

/**
 * Fills a list and keeps the chosen entry when it still exists.
 *
 * @param {HTMLSelectElement} select - The list.
 * @param {{value: string, text: string}[]} items - The entries.
 * @param {string} emptyText - The text of a list without entries.
 * @returns {void}
 */
export function setOptions(select, items, emptyText) {
    const chosen = select.value;
    const isEmpty = items.length === 0;
    const entries = isEmpty
        ? [{ text: emptyText, value: '' }]
        : items;

    select.replaceChildren(...entries.map((item) => new Option(item.text, item.value)));
    select.disabled = isEmpty;

    if (items.some((item) => item.value === chosen)) {
        select.value = chosen;
    }
}
