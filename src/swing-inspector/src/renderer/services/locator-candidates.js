import {
    getDescendants,
    getId
} from './page-source.js';

// The attributes that identify a control for a person, the most stable first.
const CANDIDATE_ATTRIBUTES = ['name', 'text', 'label', 'tooltip'];

// Matches the names that Java gives to windows and to the panes inside them.
const GENERATED_NAME_PATTERN = /^(?:(?:dialog|frame|win)\d+|null\..+)$/;

/**
 * Writes a text as an XPath string.
 *
 * @param {string} value - The text.
 * @returns {string} The literal. XPath doubles the quote that surrounds the text.
 */
export function convertToXpathLiteral(value) {
    if (!value.includes("'")) {
        return `'${value}'`;
    }

    return `"${value.replaceAll('"', '""')}"`;
}

/**
 * Suggests locators for a control, the most stable one first. The caller checks them with the driver.
 *
 * @param {object} node - The control of a page source.
 * @returns {{strategy: string, value: string}[]} The suggestions; none for the application itself.
 */
export function newLocatorCandidates(node) {
    const id = node.attributes.id;

    if (!id) {
        return [];
    }

    const candidates = [];
    const name = getStableName(node);

    // The driver matches a name with the id strategy too, which is the shortest stable locator.
    if (name) {
        candidates.push({ strategy: 'id', value: name });
    }

    for (const condition of getConditions(node)) {
        candidates.push({ strategy: 'xpath', value: `//${node.name}[${condition}]` });
    }

    // Name the table or the list of an entry, because its text often repeats in another one.
    const owner = name
        ? null
        : findNamedOwner(node);

    if (owner) {
        const prefix = `//${owner.name}[@name=${convertToXpathLiteral(getStableName(owner))}]`;
        const suffix = getConditions(node)[0] ?? getPosition(owner, node);
        candidates.push({ strategy: 'xpath', value: `${prefix}//${node.name}[${suffix}]` });
    }

    candidates.push({ strategy: 'id', value: id });

    return candidates;
}

/**
 * Finds the closest parent that the developer named.
 *
 * @param {object} node - The control.
 * @returns {object|null} The parent, or null when no parent has a name.
 */
function findNamedOwner(node) {
    const testUnnamed = (candidate) => candidate && !getStableName(candidate);
    let owner = node.parent;

    while (testUnnamed(owner)) {
        owner = owner.parent;
    }

    return owner;
}

/**
 * Writes one condition for each attribute that says something. A cell also needs its column.
 *
 * @param {object} node - The control.
 * @returns {string[]} The conditions, the most stable first.
 */
function getConditions(node) {
    const column = node.attributes.column;
    const prefix = column
        ? `@column=${convertToXpathLiteral(column)} and `
        : '';

    const getValue = (attribute) => attribute === 'name'
        ? getStableName(node)
        : node.attributes[attribute];

    return CANDIDATE_ATTRIBUTES
        .filter((attribute) => getValue(attribute))
        .map((attribute) => `${prefix}@${attribute}=${convertToXpathLiteral(getValue(attribute))}`);
}

/**
 * Tells which one a control is among its brothers of the same type.
 *
 * @param {object} owner - The named parent the locator starts from.
 * @param {object} node - The control.
 * @returns {string} The position, or a condition on the path when the type occurs on several levels.
 */
function getPosition(owner, node) {
    const isSameType = (other) => other.name === node.name;
    const isOnlyLevel = getDescendants(owner, false)
        .filter(isSameType)
        .every((other) => other.parent === node.parent);

    if (!isOnlyLevel) {
        return `@id=${convertToXpathLiteral(getId(node))}`;
    }

    return `${node.parent.children.filter(isSameType).indexOf(node) + 1}`;
}

/**
 * Returns the name the developer chose. A name that Java made up changes with the order the windows open in.
 *
 * @param {object} node - The control.
 * @returns {string} The name, or an empty text.
 */
function getStableName(node) {
    const name = node.attributes.name ?? '';

    return GENERATED_NAME_PATTERN.test(name)
        ? ''
        : name;
}
