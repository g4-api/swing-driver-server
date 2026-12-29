// Whole and decimal numbers in the notation of JSON and Java, without words such as Infinity.
const NUMBER_PATTERN = /^[+-]?\d{1,300}(?:\.\d{1,300})?(?:e[+-]?\d{1,3})?$/i;

/**
 * Reads the arguments of a member call, such as `"text", 42, 1.5, true`.
 *
 * @param {string} text - The values, separated by commas. Quotes keep spaces, commas and the type text.
 * @returns {(boolean|number|string)[]} The typed values; none for an empty text.
 * @throws {Error} A quote does not end, or text stands next to a quoted value.
 */
export function convertToArguments(text) {
    if (text.trim() === '') {
        return [];
    }

    return splitTokens(text).map((token) => token.isQuoted
        ? token.text
        : convertToken(token.text.trim()));
}

/**
 * Gives an unquoted value its type.
 *
 * @param {string} token - The value.
 * @returns {boolean|number|string} The typed value. Text that is nothing else stays text.
 */
function convertToken(token) {
    const word = token.toLowerCase();
    const isBoolean = word === 'true' || word === 'false';

    if (isBoolean) {
        return word === 'true';
    }

    return NUMBER_PATTERN.test(token)
        ? Number(token)
        : token;
}

/**
 * Splits the text at the commas outside quotes.
 *
 * @param {string} text - The text.
 * @returns {{text: string, isQuoted: boolean}[]} The raw values.
 * @throws {Error} The quotes are not balanced or stand inside a value.
 */
function splitTokens(text) {
    const tokens = [];
    let current = { text: '', isQuoted: false };
    let quote = '';

    for (const character of text) {
        // Inside quotes everything counts until the same quote comes again.
        if (quote !== '') {
            const isClosing = character === quote;
            current.text += isClosing ? '' : character;
            quote = isClosing ? '' : quote;
            continue;
        }

        // A comma outside quotes ends the value.
        if (character === ',') {
            tokens.push(current);
            current = { text: '', isQuoted: false };
            continue;
        }

        const isQuote = character === '"' || character === "'";
        const isBlank = character.trim() === '';

        // A quote may only start a value, or else a typing mistake would change it silently.
        if (isQuote) {
            const isStarted = current.isQuoted || current.text.trim() !== '';

            if (isStarted) {
                throw new Error('A quote can only start an argument.');
            }

            current = { text: '', isQuoted: true };
            quote = character;
            continue;
        }

        // Spaces after a closing quote do not belong to the value, and other text is a missing comma.
        if (current.isQuoted) {
            if (!isBlank) {
                throw new Error('Text cannot follow a closing quote; separate arguments with commas.');
            }

            continue;
        }

        current.text += character;
    }

    if (quote !== '') {
        throw new Error('A quoted argument is not terminated.');
    }

    tokens.push(current);

    return tokens;
}
