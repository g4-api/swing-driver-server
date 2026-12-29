package g4.swing.engine;

import java.awt.event.InputEvent;
import java.awt.event.KeyEvent;
import java.util.HashMap;
import java.util.Map;

/**
 * Translates the special keys of WebDriver, which are characters from U+E000 on, to the key codes of Java.
 * See https://www.w3.org/TR/webdriver/#keyboard-actions.
 */
final class KeyMap {
    /** Releases every modifier that is held. */
    static final char NULL_KEY = '\uE000';

    private static final Map<Character, Integer> CODES = new HashMap<>();

    static {
        CODES.put('\uE002', KeyEvent.VK_HELP);
        CODES.put('\uE003', KeyEvent.VK_BACK_SPACE);
        CODES.put('\uE004', KeyEvent.VK_TAB);
        CODES.put('\uE005', KeyEvent.VK_CLEAR);
        CODES.put('\uE006', KeyEvent.VK_ENTER);
        CODES.put('\uE007', KeyEvent.VK_ENTER);
        CODES.put('\uE00C', KeyEvent.VK_ESCAPE);
        CODES.put('\uE00D', KeyEvent.VK_SPACE);
        CODES.put('\uE00E', KeyEvent.VK_PAGE_UP);
        CODES.put('\uE00F', KeyEvent.VK_PAGE_DOWN);
        CODES.put('\uE010', KeyEvent.VK_END);
        CODES.put('\uE011', KeyEvent.VK_HOME);
        CODES.put('\uE012', KeyEvent.VK_LEFT);
        CODES.put('\uE013', KeyEvent.VK_UP);
        CODES.put('\uE014', KeyEvent.VK_RIGHT);
        CODES.put('\uE015', KeyEvent.VK_DOWN);
        CODES.put('\uE016', KeyEvent.VK_INSERT);
        CODES.put('\uE017', KeyEvent.VK_DELETE);

        for (int i = 0; i < 10; i++) {
            CODES.put((char) ('\uE01A' + i), KeyEvent.VK_NUMPAD0 + i);
        }

        for (int i = 0; i < 12; i++) {
            CODES.put((char) ('\uE031' + i), KeyEvent.VK_F1 + i);
        }

        // Plain line ends and tabs of a text mean the keys.
        CODES.put('\n', KeyEvent.VK_ENTER);
        CODES.put('\t', KeyEvent.VK_TAB);
        CODES.put('\b', KeyEvent.VK_BACK_SPACE);
    }

    // Holds only static members, so nobody creates one.
    private KeyMap() {
    }

    /** The code of a special key, or {@code VK_UNDEFINED} for an ordinary character. */
    static int getCode(char key) {
        return CODES.getOrDefault(key, KeyEvent.VK_UNDEFINED);
    }

    /** The mask of a modifier key, or 0 for every other character. */
    static int getModifier(char key) {
        switch (key) {
            case '\uE008':
            case '\uE050':
                return InputEvent.SHIFT_DOWN_MASK;
            case '\uE009':
            case '\uE051':
                return InputEvent.CTRL_DOWN_MASK;
            case '\uE00A':
            case '\uE052':
                return InputEvent.ALT_DOWN_MASK;
            case '\uE03D':
            case '\uE053':
                return InputEvent.META_DOWN_MASK;
            default:
                return 0;
        }
    }

    /** The code of a modifier key. */
    static int getModifierCode(char key) {
        switch (getModifier(key)) {
            case InputEvent.SHIFT_DOWN_MASK:
                return KeyEvent.VK_SHIFT;
            case InputEvent.CTRL_DOWN_MASK:
                return KeyEvent.VK_CONTROL;
            case InputEvent.META_DOWN_MASK:
                return KeyEvent.VK_META;
            default:
                return KeyEvent.VK_ALT;
        }
    }

    /** The character a special key types, or {@code CHAR_UNDEFINED} when it types none. */
    static char getCharacter(int code) {
        switch (code) {
            case KeyEvent.VK_ENTER:
                return '\n';
            case KeyEvent.VK_TAB:
                return '\t';
            case KeyEvent.VK_BACK_SPACE:
                return '\b';
            case KeyEvent.VK_DELETE:
                return '\u007F';
            case KeyEvent.VK_ESCAPE:
                return '\u001B';
            case KeyEvent.VK_SPACE:
                return ' ';
            default:
                return code >= KeyEvent.VK_NUMPAD0 && code <= KeyEvent.VK_NUMPAD9
                    ? (char) ('0' + code - KeyEvent.VK_NUMPAD0)
                    : KeyEvent.CHAR_UNDEFINED;
        }
    }
}
