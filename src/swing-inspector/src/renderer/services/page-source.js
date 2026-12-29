// The path of the application itself, which has no id of its own.
export const ROOT_ID = '/';

// The characters behind the five names that XML defines.
const ENTITY_CHARACTERS = {
    amp: '&',
    apos: "'",
    gt: '>',
    lt: '<',
    quot: '"'
};

// The characters that separate the attributes of a tag.
const WHITESPACE = ' \t\r\n';

/**
 * Holds one page source of the driver as a tree that never changes.
 *
 * @remarks
 * The driver writes elements and attributes only, so this class reads just those. It has no other
 * dependency, which lets the unit tests run it without a browser.
 */
export class PageSource {
    /**
     * Reads a page source.
     *
     * @param {string} xml - The XML text of the driver.
     * @param {number} time - The moment before the reading started, in milliseconds.
     */
    constructor(xml, time) {
        this.root = readTree(xml);
        this.time = time;
        this.nodes = new Map();

        // Index every control by its path; the first one wins when a path repeats.
        for (const node of getDescendants(this.root, true)) {
            const id = getId(node);

            if (!this.nodes.has(id)) {
                this.nodes.set(id, node);
            }
        }
    }

    /**
     * Finds a control by its path.
     *
     * @param {string} id - The path.
     * @returns {object|null} The control, or null when it is gone.
     */
    findNode(id) {
        return this.nodes.get(id) ?? null;
    }
}

/**
 * Collects everything below a node in the order of the page source.
 *
 * @param {object} node - The node to start from.
 * @param {boolean} isSelfIncluded - Whether the node itself is the first result.
 * @returns {object[]} The nodes.
 */
export function getDescendants(node, isSelfIncluded) {
    const nodes = isSelfIncluded
        ? [node]
        : [];

    // Walk without recursion, so a deep tree cannot exhaust the call stack.
    const pending = [...node.children].reverse();

    while (pending.length > 0) {
        const current = pending.pop();
        nodes.push(current);

        for (let index = current.children.length - 1; index >= 0; index--) {
            pending.push(current.children[index]);
        }
    }

    return nodes;
}

/**
 * Returns the path of a control. The application has none and gets the root.
 *
 * @param {object} node - The control.
 * @returns {string} The path.
 */
export function getId(node) {
    return node.attributes.id ?? ROOT_ID;
}

/**
 * Finds the window around a control. The windows are the children of the application.
 *
 * @param {object} node - The control.
 * @returns {object|null} The window, or null for the application itself.
 */
export function getWindow(node) {
    let current = node;

    // Climb until the parent is the application, which has no parent.
    while (current.parent?.parent) {
        current = current.parent;
    }

    return current.parent
        ? current
        : null;
}

/**
 * Replaces the XML names and numbers of characters by the characters.
 *
 * @param {string} text - The raw value of an attribute.
 * @returns {string} The value a person sees.
 */
function convertEntities(text) {
    // Every entity starts with this sign, so most values are finished here.
    if (!text.includes('&')) {
        return text;
    }

    return text.replaceAll(/&(#x[\da-f]{1,6}|#\d{1,7}|[a-z]{2,4});/gi, (match, name) => {
        if (name.startsWith('#x')) {
            return String.fromCodePoint(Number.parseInt(name.slice(2), 16));
        }

        if (name.startsWith('#')) {
            return String.fromCodePoint(Number.parseInt(name.slice(1), 10));
        }

        return ENTITY_CHARACTERS[name] ?? match;
    });
}

/**
 * Reads the name and the attributes of one opening tag.
 *
 * @param {string} xml - The whole text.
 * @param {number} start - The position after the opening bracket.
 * @returns {{node: object, end: number, isEmpty: boolean}} The node, the position after the tag, and
 * whether the tag closes itself.
 * @throws {Error} The tag is not complete.
 */
function readTag(xml, start) {
    let position = start;

    // The name ends at the first separator or at the end of the tag.
    const testName = (index) => index < xml.length && !`${WHITESPACE}/>`.includes(xml[index]);

    while (testName(position)) {
        position++;
    }

    const node = {
        attributes: {},
        children: [],
        name: xml.slice(start, position),
        parent: null
    };

    // Read one attribute after the other until the tag ends.
    while (position < xml.length) {
        while (WHITESPACE.includes(xml[position])) {
            position++;
        }

        if (xml[position] === '>') {
            return { node, end: position + 1, isEmpty: false };
        }

        if (xml.startsWith('/>', position)) {
            return { node, end: position + 2, isEmpty: true };
        }

        // The quote of the value can be either one, and the other one may stand inside the value.
        const equalsIndex = xml.indexOf('=', position);
        const quote = xml[equalsIndex + 1];
        const valueEnd = xml.indexOf(quote, equalsIndex + 2);
        const isIncomplete = equalsIndex < 0 || valueEnd < 0;

        if (isIncomplete) {
            break;
        }

        const name = xml.slice(position, equalsIndex).trim();
        node.attributes[name] = convertEntities(xml.slice(equalsIndex + 2, valueEnd));
        position = valueEnd + 1;
    }

    throw new Error('The driver sent a page source that is not complete.');
}

/**
 * Turns the XML text into a tree of plain objects.
 *
 * @param {string} xml - The text.
 * @returns {object} The outermost node.
 * @throws {Error} The text has no element, or its tags do not match.
 */
function readTree(xml) {
    const incompleteMessage = 'The driver sent a page source that is not complete.';
    const open = [];
    let root = null;
    let position = xml.indexOf('<');

    while (position >= 0) {
        // Skip the declaration at the top and comments, which describe no control.
        const isDeclaration = xml[position + 1] === '?' || xml[position + 1] === '!';

        if (isDeclaration) {
            position = xml.indexOf('<', position + 1);
            continue;
        }

        // A closing tag finishes the innermost open control.
        if (xml[position + 1] === '/') {
            open.pop();
            position = xml.indexOf('<', position + 1);
            continue;
        }

        const { node, end, isEmpty } = readTag(xml, position + 1);
        const parent = open.at(-1);

        // Hang the control below the innermost open one; the first control is the application.
        if (parent) {
            node.parent = parent;
            parent.children.push(node);
        } else {
            root ??= node;
        }

        if (!isEmpty) {
            open.push(node);
        }

        position = xml.indexOf('<', end);
    }

    const isIncomplete = root === null || open.length > 0;

    if (isIncomplete) {
        throw new Error(incompleteMessage);
    }

    return root;
}
