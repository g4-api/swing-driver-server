// The capability that carries the options of the Swing driver.
const OPTIONS_KEY = 'swing:options';

// Reports JSON that is valid but no object.
const OBJECT_MESSAGE = 'The capabilities must be a JSON object.';

// The width of one indent step in the JSON that a person reads.
const JSON_INDENT_SPACES = 4;

/**
 * Writes capabilities for a person.
 *
 * @param {object} capabilities - The capabilities.
 * @returns {string} The indented JSON.
 */
export function formatCapabilities(capabilities) {
    return JSON.stringify(capabilities, null, JSON_INDENT_SPACES);
}

/**
 * Reads the fields of the form out of capabilities.
 *
 * @param {object} capabilities - The capabilities.
 * @returns {object} One text for each field.
 */
export function getFormFields(capabilities) {
    const options = getObject(capabilities[OPTIONS_KEY]);
    const attach = getObject(options.attach);

    return {
        app: getText(options.app),
        arguments: joinArguments(options.arguments),
        javaArguments: joinArguments(options.javaArguments),
        javaPath: getText(options.javaPath),
        mainClass: getText(attach.mainClass),
        processId: getText(attach.processId),
        windowTitle: getText(attach.windowTitle),
        workingDirectory: getText(options.workingDirectory)
    };
}

/**
 * Writes the fields of the form into capabilities and keeps everything the form does not show.
 *
 * @param {object} capabilities - The capabilities to start from. They are not changed.
 * @param {object} fields - One text for each field.
 * @returns {object} The new capabilities.
 */
export function newCapabilities(capabilities, fields) {
    const result = { ...capabilities };
    const options = { ...getObject(capabilities[OPTIONS_KEY]) };
    const attach = { ...getObject(options.attach) };

    // Remove both containers, so an empty one does not stay behind.
    delete result[OPTIONS_KEY];
    delete options.attach;

    setMember(options, 'app', fields.app.trim());
    setMember(options, 'arguments', splitArguments(fields.arguments));
    setMember(options, 'javaArguments', splitArguments(fields.javaArguments));
    setMember(options, 'javaPath', fields.javaPath.trim());
    setMember(options, 'workingDirectory', fields.workingDirectory.trim());
    setMember(attach, 'mainClass', fields.mainClass.trim());
    setMember(attach, 'windowTitle', fields.windowTitle.trim());

    // Text that is no number stays text, and the driver explains what is wrong with it.
    const processId = fields.processId.trim();
    const isNumber = /^\d{1,10}$/.test(processId);
    setMember(attach, 'processId', isNumber ? Number(processId) : processId);

    if (Object.keys(attach).length > 0) {
        options.attach = attach;
    }

    if (Object.keys(options).length > 0) {
        result[OPTIONS_KEY] = options;
    }

    return result;
}

/**
 * Reads the JSON of the editor. An empty editor counts as an empty object.
 *
 * @param {string} text - The JSON.
 * @returns {object} The capabilities.
 * @throws {Error} The text is no JSON object.
 */
export function readCapabilities(text) {
    const value = text.trim() === ''
        ? {}
        : JSON.parse(text);
    const isObject = typeof value === 'object' && value !== null && !Array.isArray(value);

    if (!isObject) {
        throw new Error(OBJECT_MESSAGE);
    }

    return value;
}

/**
 * Splits one line into a list. Quotes keep spaces, and two quotes inside them mean one.
 *
 * @param {string} line - The line.
 * @returns {string[]} The arguments.
 */
export function splitArguments(line) {
    const items = [];
    let item = '';
    let isStarted = false;
    let isQuoted = false;

    // Go through the line once and remember whether the place is inside quotes.
    for (let index = 0; index < line.length; index++) {
        const character = line[index];
        const isDoubled = isQuoted && character === '"' && line[index + 1] === '"';
        const isSeparator = !isQuoted && character.trim() === '';

        // Two quotes inside quotes stand for one, and a single one opens or closes them.
        if (isDoubled) {
            item += character;
            index++;
        } else if (character === '"') {
            isQuoted = !isQuoted;
            isStarted = true;
        } else if (isSeparator) {
            // Several spaces in a row separate only once.
            if (isStarted) {
                items.push(item);
            }

            item = '';
            isStarted = false;
        } else {
            item += character;
            isStarted = true;
        }
    }

    if (isStarted) {
        items.push(item);
    }

    return items;
}

/** Returns an object of the capabilities, or an empty one when the user wrote something else there. */
function getObject(value) {
    const isObject = typeof value === 'object' && value !== null && !Array.isArray(value);

    return isObject
        ? value
        : {};
}

/** Returns a simple value as text; anything else is written as JSON, so it is not lost silently. */
function getText(value) {
    const isMissing = value === undefined || value === null;

    if (isMissing) {
        return '';
    }

    return typeof value === 'string'
        ? value
        : JSON.stringify(value);
}

/** Writes a list as one line, the reverse of splitArguments. */
function joinArguments(value) {
    if (!Array.isArray(value)) {
        return getText(value);
    }

    return value
        .map(getText)
        .map((text) => /[\s"]/.test(text) || text === ''
            ? `"${text.replaceAll('"', '""')}"`
            : text)
        .join(' ');
}

/** Writes one member, or removes it when the field is empty. */
function setMember(target, name, value) {
    const isEmpty = value === '' || value.length === 0;

    if (isEmpty) {
        delete target[name];
        return;
    }

    target[name] = value;
}
