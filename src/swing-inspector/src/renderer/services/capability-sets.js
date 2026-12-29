import { formatCapabilities } from './capabilities-form.js';

/**
 * Finds a saved set by its name. Upper and lower case do not matter, as in file names.
 *
 * @param {object[]} sets - The saved sets.
 * @param {string} name - The name.
 * @returns {object|undefined} The set, or undefined when no set has the name.
 */
export function findCapabilitySet(sets, name) {
    const key = name.trim().toLowerCase();

    return sets.find((set) => set.name.toLowerCase() === key);
}

/**
 * Returns the capabilities of a set as text.
 *
 * @param {object} set - The set.
 * @returns {string} The JSON. A set that was written by hand can hold an object instead of text.
 */
export function getCapabilitiesText(set) {
    return typeof set.capabilities === 'string'
        ? set.capabilities
        : formatCapabilities(set.capabilities ?? {});
}

/**
 * Removes a set.
 *
 * @param {object[]} sets - The saved sets. They are not changed.
 * @param {string} name - The name of the set.
 * @returns {object[]} The remaining sets.
 */
export function removeCapabilitySet(sets, name) {
    const removed = findCapabilitySet(sets, name);

    return sets.filter((set) => set !== removed);
}

/**
 * Gives a set another name.
 *
 * @param {object[]} sets - The saved sets. They are not changed.
 * @param {string} name - The present name.
 * @param {string} newName - The new name.
 * @returns {object[]} All sets in the order of their names.
 * @throws {Error} Another set has the new name.
 */
export function renameCapabilitySet(sets, name, newName) {
    const renamed = findCapabilitySet(sets, name);
    const other = findCapabilitySet(sets, newName);
    const isNameTaken = other && other !== renamed;

    if (isNameTaken) {
        throw new Error(`Another set has the name '${newName.trim()}'.`);
    }

    return getSortedSets(sets.map((set) => set === renamed
        ? { ...set, name: newName.trim() }
        : set));
}

/**
 * Adds a set, or replaces the one with the same name.
 *
 * @param {object[]} sets - The saved sets. They are not changed.
 * @param {object} set - The set, as `{ name, driverUrl, capabilities }`.
 * @returns {object[]} All sets in the order of their names.
 */
export function setCapabilitySet(sets, set) {
    const remaining = removeCapabilitySet(sets, set.name);

    return getSortedSets([...remaining, { ...set, name: set.name.trim() }]);
}

/** Orders the sets by name, which is the order of the list on the page. */
function getSortedSets(sets) {
    return [...sets].sort((first, second) => first.name.localeCompare(second.name));
}
