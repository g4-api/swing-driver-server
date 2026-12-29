package g4.swing.engine;

import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * Reads and writes the JSON of the protocol. Java 8 has no JSON support, and a library can clash with the
 * application or add to the size of the agent.
 */
final class Json {
    private final String text;
    private int index;

    // Reads one text from its start.
    private Json(String text) {
        this.text = text;
    }

    /** Reads one value: a map, a list, a text, a number (Long or Double), a Boolean or null. */
    static Object read(String text) {
        Json json = new Json(text);
        Object value = json.readValue();
        json.skipSpace();

        if (json.index != text.length()) {
            throw json.newFailure();
        }

        return value;
    }

    // Writes maps, lists, texts, numbers, booleans and null.
    static String write(Object value) {
        StringBuilder builder = new StringBuilder();
        append(builder, value);

        return builder.toString();
    }

    // Every message of the protocol is an object.
    @SuppressWarnings("unchecked")
    static Map<String, Object> asObject(Object value) {
        if (!(value instanceof Map)) {
            throw new EngineException(EngineException.INVALID, "A JSON object is expected.");
        }

        return (Map<String, Object>) value;
    }

    // Writes one value, and the values inside it.
    private static void append(StringBuilder builder, Object value) {
        if (value instanceof Map) {
            char separator = '{';

            for (Map.Entry<?, ?> entry : ((Map<?, ?>) value).entrySet()) {
                builder.append(separator);
                appendText(builder, String.valueOf(entry.getKey()));
                builder.append(':');
                append(builder, entry.getValue());
                separator = ',';
            }

            builder.append(separator == '{' ? "{}" : "}");
        } else if (value instanceof Iterable) {
            char separator = '[';

            for (Object item : (Iterable<?>) value) {
                builder.append(separator);
                append(builder, item);
                separator = ',';
            }

            builder.append(separator == '[' ? "[]" : "]");
        } else if (value instanceof Object[]) {
            append(builder, java.util.Arrays.asList((Object[]) value));
        } else if (value == null || value instanceof Boolean || value instanceof Number) {
            builder.append(value);
        } else {
            appendText(builder, value.toString());
        }
    }

    // Escapes everything that JSON does not allow, and line breaks above all, because they end a message.
    private static void appendText(StringBuilder builder, String value) {
        builder.append('"');

        for (int i = 0; i < value.length(); i++) {
            char character = value.charAt(i);

            if (character == '"' || character == '\\') {
                builder.append('\\').append(character);
            } else if (character < ' ' || Character.isSurrogate(character)) {
                // Escaped surrogates survive the UTF-8 writer also when an application holds half a pair.
                builder.append(String.format("\\u%04x", (int) character));
            } else {
                builder.append(character);
            }
        }
        builder.append('"');
    }

    // The first character tells the type of the value.
    private Object readValue() {
        skipSpace();
        char character = peek();

        switch (character) {
            case '{':
                return readObject();
            case '[':
                return readArray();
            case '"':
                return readText();
            case 't':
                return readWord("true", Boolean.TRUE);
            case 'f':
                return readWord("false", Boolean.FALSE);
            case 'n':
                return readWord("null", null);
            default:
                return readNumber();
        }
    }

    // Keeps the order of the members.
    private Map<String, Object> readObject() {
        Map<String, Object> result = new LinkedHashMap<>();
        index++;
        skipSpace();

        if (peek() == '}') {
            index++;

            return result;
        }

        while (true) {
            skipSpace();
            String name = readText();
            skipSpace();
            expect(':');
            result.put(name, readValue());
            skipSpace();

            if (peek() == '}') {
                index++;

                return result;
            }
            expect(',');
        }
    }

    // Reads the values between the brackets.
    private List<Object> readArray() {
        List<Object> result = new ArrayList<>();
        index++;
        skipSpace();

        if (peek() == ']') {
            index++;

            return result;
        }

        while (true) {
            result.add(readValue());
            skipSpace();

            if (peek() == ']') {
                index++;

                return result;
            }
            expect(',');
        }
    }

    // Reads a text and turns its escapes back into characters.
    private String readText() {
        expect('"');
        StringBuilder builder = new StringBuilder();

        while (peek() != '"') {
            char character = text.charAt(index++);

            if (character != '\\') {
                builder.append(character);
                continue;
            }

            char escaped = peek();
            index++;

            switch (escaped) {
                case 'b':
                    builder.append('\b');
                    break;
                case 'f':
                    builder.append('\f');
                    break;
                case 'n':
                    builder.append('\n');
                    break;
                case 'r':
                    builder.append('\r');
                    break;
                case 't':
                    builder.append('\t');
                    break;
                case 'u':
                    if (index + 4 > text.length()) {
                        throw newFailure();
                    }

                    try {
                        builder.append((char) Integer.parseInt(text.substring(index, index + 4), 16));
                    } catch (NumberFormatException e) {
                        throw newFailure();
                    }
                    index += 4;
                    break;
                case '"':
                case '\\':
                case '/':
                    builder.append(escaped);
                    break;
                default:
                    throw newFailure();
            }
        }
        index++;

        return builder.toString();
    }

    // Whole numbers become Long, and all others Double.
    private Object readNumber() {
        int start = index;

        while (index < text.length() && "+-.0123456789eE".indexOf(text.charAt(index)) >= 0) {
            index++;
        }

        String number = text.substring(start, index);

        try {
            if (number.matches("-?[0-9]+")) {
                return Long.valueOf(number);
            }

            return Double.valueOf(number);
        } catch (NumberFormatException e) {
            throw newFailure();
        }
    }

    // Reads true, false or null.
    private Object readWord(String word, Object value) {
        if (!text.startsWith(word, index)) {
            throw newFailure();
        }
        index += word.length();

        return value;
    }

    // Moves over a character that has to be here.
    private void expect(char character) {
        if (peek() != character) {
            throw newFailure();
        }
        index++;
    }

    // Looks at the next character, and fails at the end of the text.
    private char peek() {
        if (index >= text.length()) {
            throw newFailure();
        }

        return text.charAt(index);
    }

    // Moves over the space between two values.
    private void skipSpace() {
        while (index < text.length() && " \t\r\n".indexOf(text.charAt(index)) >= 0) {
            index++;
        }
    }

    // Names the position, which is enough to find a mistake in one line.
    private EngineException newFailure() {
        return new EngineException(EngineException.INVALID, "The JSON is not valid at position " + index + ".");
    }
}
