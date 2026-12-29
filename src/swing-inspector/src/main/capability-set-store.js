const fs = require('node:fs/promises');
const path = require('node:path');

// The width of one indent step, because users may read or edit the file.
const JSON_INDENT_SPACES = 4;

/**
 * Reads the saved settings of driver sessions.
 *
 * @param {string} filePath - The JSON file.
 * @returns {Promise<object[]>} The sets in the order of their names. A missing or broken file gives none, so it
 * never blocks a new session.
 */
async function readCapabilitySets(filePath) {
    try {
        const sets = JSON.parse(await fs.readFile(filePath, 'utf8'));

        // Drop entries without a name, which the window cannot show.
        return sets
            .filter((set) => typeof set?.name === 'string' && set.name.trim() !== '')
            .sort((first, second) => first.name.localeCompare(second.name));
    } catch {
        return [];
    }
}

/**
 * Saves the settings of driver sessions.
 *
 * @param {string} filePath - The JSON file. Its folder is created when it is missing.
 * @param {object[]} sets - Every set, because the file is replaced as a whole.
 * @returns {Promise<void>} Completes when the file is in place.
 */
async function saveCapabilitySets(filePath, sets) {
    // Write next to the file first, so a crash never leaves half a file.
    const temporaryPath = `${filePath}.tmp`;
    await fs.mkdir(path.dirname(filePath), { recursive: true });
    await fs.writeFile(temporaryPath, JSON.stringify(sets, null, JSON_INDENT_SPACES), 'utf8');
    await fs.rename(temporaryPath, filePath);
}

module.exports = {
    readCapabilitySets,
    saveCapabilitySets
};
