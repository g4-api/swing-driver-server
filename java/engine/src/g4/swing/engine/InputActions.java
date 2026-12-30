package g4.swing.engine;

import java.awt.AWTException;
import java.awt.Component;
import java.awt.GraphicsEnvironment;
import java.awt.Point;
import java.awt.Robot;
import java.awt.Toolkit;
import java.awt.Window;
import java.awt.event.InputEvent;
import java.awt.event.KeyEvent;
import java.awt.event.MouseEvent;
import java.awt.event.MouseWheelEvent;
import java.util.HashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import javax.swing.JComponent;
import javax.swing.JList;
import javax.swing.JTable;
import javax.swing.JTree;
import javax.swing.SwingUtilities;
import javax.swing.text.JTextComponent;

/**
 * Plays the key, pointer and wheel steps of the actions route. The driver checked every step before, so a request
 * with an unsupported step never gets here.
 *
 * <p>The steps become events in the queue of the application. Only when the session asks for it they move the real
 * mouse and press the real keys. The state stays between two requests until the driver releases it.</p>
 */
final class InputActions {
    /** Two clicks within this time are a double click. */
    private static final long MULTI_CLICK_TIME = 500;

    /** The distance in pixels that one notch of a wheel stands for. */
    private static final double WHEEL_NOTCH = 100;

    private static final int WHEEL_LINES = 3;

    /** WebDriver names the keys without a character, such as Tab and Enter, from here on. */
    private static final char FIRST_SPECIAL_KEY = '\uE000';

    private final ComponentRegistry registry;
    private final Set<Integer> pressedButtons = new LinkedHashSet<>();
    private final Set<Character> pressedKeys = new LinkedHashSet<>();
    private Point position = new Point();

    /** The window or AWT control that receives the pointer. A pressed button keeps it until the release. */
    private Component source;

    /** Where the source was when the position was found. A window that moves afterwards takes the position along. */
    private Point sourceLocation = new Point();
    private Window window;
    private int clickCount;
    private int clickButton;
    private long clickTime;
    private Point clickPosition;

    /** The control that the last click gave the keys to, or null when the click does not decide where they go. */
    private Component typingTarget;

    /** The field that was clicked before the current one. A late request can give the focus back to it. */
    private Component previousTarget;

    /** Whether a key was typed since the click. Until then only a window that still opens can take the focus away. */
    private boolean isTyping;
    private Robot robot;

    InputActions(ComponentRegistry registry) {
        this.registry = registry;
    }

    void perform(List<Object> steps, String windowReference, boolean isReal, long timeout) throws Exception {
        Window current = ComponentTree.getWindow(registry.resolve(windowReference));

        for (Object item : steps) {
            Map<String, Object> step = Json.asObject(item);

            if (window == null || !window.isShowing()) {
                window = current;
                source = current;
            }

            if (isReal) {
                playReal(step, current, timeout);
            } else {
                play(step, current, timeout);
                waitForEvents(timeout);
            }
        }
    }

    /** Clicks a control or an item with the right button, always through events. */
    void clickRight(String reference, long timeout) throws Exception {
        Window target = ComponentTree.getWindow(registry.resolve(reference));
        Map<String, Object> move = new HashMap<>();
        move.put("type", "pointerMove");
        move.put("origin", reference);
        move.put("x", 0);
        move.put("y", 0);
        play(move, target, timeout);
        pressButton(MouseEvent.BUTTON3, timeout);
        releaseButton(MouseEvent.BUTTON3);
        EventThread.waitForEvents(timeout);
    }

    /** Releases every key and button that is still pressed. */
    void release(boolean isReal, long timeout) throws Exception {
        // Release the buttons before the keys, so a drag ends with the keys that it began with.
        for (Integer button : pressedButtons.toArray(new Integer[0])) {
            if (isReal) {
                getRobot().mouseRelease(InputEvent.getMaskForButton(button));
                pressedButtons.remove(button);
            } else {
                releaseButton(button);
            }
        }

        for (Character key : pressedKeys.toArray(new Character[0])) {
            if (isReal) {
                getRobot().keyRelease(getCode(key));
                pressedKeys.remove(key);
            } else {
                releaseKey(key, timeout);
            }
        }

        // Start the next request without a memory of these clicks.
        clickCount = 0;
        EventThread.waitForEvents(timeout);
    }

    // Plays one step as an event of the application, without the real mouse and keyboard.
    private void play(Map<String, Object> step, Window current, long timeout) throws Exception {
        String type = (String) step.get("type");

        switch (type) {
            case "pointerMove":
                Point from = position;
                locate(step, current, timeout);

                // A drag starts only after some controls saw the pointer on its way.
                if (!pressedButtons.isEmpty()) {
                    postMouse(MouseEvent.MOUSE_DRAGGED,
                        new Point((from.x + position.x) / 2, (from.y + position.y) / 2), 0, 1);
                    postMouse(MouseEvent.MOUSE_DRAGGED, position, 0, 1);
                } else {
                    postMouse(MouseEvent.MOUSE_MOVED, position, 0, 0);
                }
                break;
            case "pointerDown":
                pressButton(getNumber(step, "button"), timeout);
                break;
            case "pointerUp":
                releaseButton(getNumber(step, "button"));
                break;
            case "scroll":
                locate(step, current, timeout);
                scroll(getNumber(step, "deltaX"), InputEvent.SHIFT_DOWN_MASK);
                scroll(getNumber(step, "deltaY"), 0);
                break;
            case "keyDown":
                pressKey(((String) step.get("key")).charAt(0), timeout);
                break;
            case "keyUp":
                releaseKey(((String) step.get("key")).charAt(0), timeout);
                break;
            default:
                throw new EngineException(EngineException.INVALID, "The step '" + type + "' is unknown.");
        }
    }

    /** Moves the position, and picks the control below it unless a pressed button holds the pointer. */
    private void locate(Map<String, Object> step, Window current, long timeout) throws Exception {
        EventThread.call(() -> {
            Point offset = new Point(getNumber(step, "x"), getNumber(step, "y"));
            String origin = (String) step.get("origin");
            Window target = null;
            Point targetLocation = null;

            if ("pointer".equals(origin)) {
                position = new Point(position.x + offset.x, position.y + offset.y);
            } else if ("viewport".equals(origin)) {
                position = offset;
            } else {
                Component component = registry.resolve(origin);
                Point point = ComponentActions.prepareClick(component, Items.resolve(component, origin));

                // An open menu can have a window of its own, while its item still belongs to the window of the menu.
                target = component.isShowing() && !(component instanceof Window)
                    ? SwingUtilities.getWindowAncestor(component)
                    : ComponentTree.getWindow(component);
                targetLocation = ComponentTree.getScreenLocation(target);
                point = SwingUtilities.convertPoint(component, point, target);
                position = new Point(targetLocation.x + point.x + offset.x, targetLocation.y + point.y + offset.y);
            }

            if (pressedButtons.isEmpty()) {
                Window found = target == null ? ComponentTree.getWindowAt(position, current) : target;
                window = found == null ? current : found;
            }

            // Read the place of a window only once. Linux moves a new window while it opens, so a second read can
            // differ from the first, and the click then lands beside the control.
            Point windowLocation = window == target ? targetLocation : ComponentTree.getScreenLocation(window);

            if (pressedButtons.isEmpty()) {
                source = getSource(window, new Point(position.x - windowLocation.x, position.y - windowLocation.y));
            }

            Point inside = SwingUtilities.convertPoint(source, new Point(), window);
            sourceLocation = new Point(windowLocation.x + inside.x, windowLocation.y + inside.y);

            return null;
        }, timeout);
    }

    /** Lightweight controls get their events from the window, which also adds enter, exit and drag. */
    private static Component getSource(Window window, Point inside) {
        Component component = SwingUtilities.getDeepestComponentAt(window, inside.x, inside.y);

        while (component != null && component.isLightweight()) {
            component = component.getParent();
        }

        return component == null ? window : component;
    }

    // Waits for the application. This time is not a pause of the caller, so it does not split a double click.
    private void waitForEvents(long timeout) throws Exception {
        long start = System.currentTimeMillis();
        EventThread.waitForEvents(timeout);
        clickTime += System.currentTimeMillis() - start;
    }

    // Presses a button and counts quick presses at one place, which makes a double click.
    private void pressButton(int button, long timeout) throws Exception {
        long now = System.currentTimeMillis();
        EventThread.call(() -> {
            ComponentTree.assertNotBlocked(window);
            Component clicked = SwingUtilities.getDeepestComponentAt(source, position.x - sourceLocation.x,
                position.y - sourceLocation.y);
            previousTarget = typingTarget == clicked ? previousTarget : typingTarget;
            typingTarget = takesKeys(clicked) ? clicked : null;
            isTyping = false;

            return null;
        }, timeout);

        boolean isRepeated = button == clickButton && position.equals(clickPosition)
            && now - clickTime <= MULTI_CLICK_TIME;
        clickCount = isRepeated ? clickCount + 1 : 1;
        clickButton = button;
        clickTime = now;
        clickPosition = position;
        pressedButtons.add(button);
        postMouse(MouseEvent.MOUSE_PRESSED, position, button, clickCount);
    }

    // Releases a button, and adds the click when the mouse stayed in place, as Java does.
    private void releaseButton(int button) {
        if (!pressedButtons.remove(button)) {
            return;
        }

        postMouse(MouseEvent.MOUSE_RELEASED, position, button, Math.max(clickCount, 1));

        // Moving between press and release makes it a drag and not a click.
        if (position.equals(clickPosition)) {
            postMouse(MouseEvent.MOUSE_CLICKED, position, button, Math.max(clickCount, 1));
        }
    }

    // Queues a mouse event at a place of the screen for the control that takes it.
    private void postMouse(int id, Point screen, int button, int clicks) {
        boolean isMenuTrigger = button == MouseEvent.BUTTON3 && id == MouseEvent.MOUSE_RELEASED;

        post(new MouseEvent(source, id, System.currentTimeMillis(), getModifiers(), screen.x - sourceLocation.x,
            screen.y - sourceLocation.y, clicks, isMenuTrigger, button));
    }

    // Turns pixels into notches of the wheel, which is all that Java knows.
    private void scroll(int distance, int modifiers) {
        if (distance == 0) {
            return;
        }

        // A short distance is still one notch, because half a notch does nothing.
        int notches = (int) (Math.signum(distance) * Math.max(Math.round(Math.abs(distance) / WHEEL_NOTCH), 1));
        post(new MouseWheelEvent(source, MouseEvent.MOUSE_WHEEL, System.currentTimeMillis(),
            getModifiers() | modifiers, position.x - sourceLocation.x, position.y - sourceLocation.y, 0,
            false, MouseWheelEvent.WHEEL_UNIT_SCROLL, WHEEL_LINES, notches));
    }

    // Presses a key, unless a modal dialog blocks the window.
    private void pressKey(char key, long timeout) throws Exception {
        EventThread.call(() -> {
            ComponentTree.assertNotBlocked(window);

            return null;
        }, timeout);
        pressedKeys.add(key);
        int modifiers = getModifiers();
        Component target = findFocusOwner(key, timeout);

        if (KeyMap.getModifier(key) != 0) {
            EventThread.post(() -> sendModifier(target, KeyEvent.KEY_PRESSED, key, modifiers));
        } else {
            EventThread.post(() -> ComponentActions.pressDown(target, key, modifiers));
        }
    }

    // Releases a key that is down, and ignores any other.
    private void releaseKey(char key, long timeout) throws Exception {
        if (!pressedKeys.remove(key)) {
            return;
        }

        int modifiers = getModifiers();
        Component target = findFocusOwner(key, timeout);

        if (KeyMap.getModifier(key) != 0) {
            EventThread.post(() -> sendModifier(target, KeyEvent.KEY_RELEASED, key, modifiers));
        } else {
            EventThread.post(() -> ComponentActions.pressUp(target, key, modifiers));
        }
    }

    // Sends Shift, Control, Alt or Meta alone, for controls that watch these keys.
    private static void sendModifier(Component target, int id, char key, int modifiers) {
        target.dispatchEvent(new KeyEvent(target, id, System.currentTimeMillis(), modifiers,
            KeyMap.getModifierCode(key), KeyEvent.CHAR_UNDEFINED));
    }

    /**
     * The control that gets a key: the clicked field, or the one with the focus inside the window. That also works while
     * another application has the keyboard. While a window is getting the focus Java names no control for a moment, and
     * a key that goes to the window instead is lost.
     */
    private Component findFocusOwner(char key, long timeout) throws Exception {
        Component clicked = findTypingTarget(key, timeout);

        if (clicked != null) {
            return clicked;
        }

        Component owner = Wait.until(() -> EventThread.call(window::getMostRecentFocusOwner, timeout), Wait.FOCUS_WAIT);

        return owner == null ? window : owner;
    }

    /**
     * The clicked field, or null when the focus decides. While a window is still opening, Java can first give the focus
     * to its first field or to the field of an earlier click, and the keys of a password would land there.
     */
    private Component findTypingTarget(char key, long timeout) throws Exception {
        Component target = typingTarget;

        // Tab, Enter and the other special keys can move the focus themselves, so the click decides nothing after them.
        if (key >= FIRST_SPECIAL_KEY) {
            typingTarget = null;
        }

        if (target == null) {
            return null;
        }

        Component owner = waitForFocus(target, timeout);

        // Ask once more when the opening window or the click before this one was served last. An application that checks
        // a field and sends the user back to it does so again, and then its choice counts.
        if (owner == null && EventThread.call(() -> isTakenBack(target), timeout)) {
            previousTarget = null;
            EventThread.call(target::requestFocusInWindow, timeout);
            owner = waitForFocus(target, timeout);
        }

        // Without any control that has the focus the click decides, because the key reaches the field anyway.
        if (owner == null && EventThread.call(() -> getFocusOwner(window) == null && target.isShowing(), timeout)) {
            owner = target;
        }

        // Otherwise the application moved the focus on purpose, for example to the next field.
        if (owner == null) {
            typingTarget = null;
        }

        isTyping = true;

        return owner;
    }

    // Tells whether the focus went where only a late request sends it, and not where the application wants it.
    private boolean isTakenBack(Component target) {
        Component owner = getFocusOwner(window);
        boolean isPrevious = owner != null && previousTarget != null
            && SwingUtilities.isDescendingFrom(owner, previousTarget);

        return target.isShowing() && (!isTyping || isPrevious);
    }

    // Waits until a control or its editor has the focus, and returns the one that has it.
    private static Component waitForFocus(Component target, long timeout) throws Exception {
        return Wait.until(() -> EventThread.call(() -> getFocusInside(target), timeout), Wait.FOCUS_WAIT);
    }

    // The editor of a cell is inside its table, and it takes the keys then.
    private static Component getFocusInside(Component target) {
        Window targetWindow = ComponentTree.getWindow(target);

        if (targetWindow == null || !target.isShowing()) {
            return null;
        }

        Component owner = getFocusOwner(targetWindow);

        return owner != null && SwingUtilities.isDescendingFrom(owner, target) ? owner : null;
    }

    // A window in the background only remembers who gets the focus next.
    private static Component getFocusOwner(Window window) {
        return window.isFocused() ? window.getFocusOwner() : window.getMostRecentFocusOwner();
    }

    // Tells whether a click moves the focus here. A button also takes it, but then often hands it on.
    private static boolean takesKeys(Component component) {
        boolean isField = component instanceof JTextComponent || component instanceof JTree
            || component instanceof JTable || component instanceof JList;

        // The open list of a combo box refuses the focus, and the keys stay with the box.
        return isField && component.isEnabled() && component.isFocusable()
            && ((JComponent) component).isRequestFocusEnabled();
    }

    // Collects the keys and buttons that are down, because every event carries them.
    private int getModifiers() {
        int modifiers = 0;

        for (char key : pressedKeys) {
            modifiers |= KeyMap.getModifier(key);
        }

        for (int button : pressedButtons) {
            modifiers |= InputEvent.getMaskForButton(button);
        }

        return modifiers;
    }

    // Uses the queue of the application, so the events keep their order.
    private static void post(InputEvent event) {
        Toolkit.getDefaultToolkit().getSystemEventQueue().postEvent(event);
    }

    // Plays one step with the real mouse and keyboard of the computer.
    private void playReal(Map<String, Object> step, Window current, long timeout) throws Exception {
        String type = (String) step.get("type");

        // The real mouse and keyboard act on whatever is in front, so make sure it is this application.
        takeFocus(window, timeout);

        Robot device = getRobot();

        switch (type) {
            case "pointerMove":
                locate(step, current, timeout);
                device.mouseMove(position.x, position.y);
                break;
            case "pointerDown":
                pressedButtons.add(getNumber(step, "button"));
                device.mousePress(InputEvent.getMaskForButton(getNumber(step, "button")));
                break;
            case "pointerUp":
                if (pressedButtons.remove(getNumber(step, "button"))) {
                    device.mouseRelease(InputEvent.getMaskForButton(getNumber(step, "button")));
                }
                break;
            case "scroll":
                locate(step, current, timeout);
                device.mouseMove(position.x, position.y);
                device.mouseWheel((int) Math.round(getNumber(step, "deltaY") / WHEEL_NOTCH));
                break;
            case "keyDown":
                char key = ((String) step.get("key")).charAt(0);
                pressRealKey(device, key);
                pressedKeys.add(key);
                break;
            case "keyUp":
                if (pressedKeys.remove(((String) step.get("key")).charAt(0))) {
                    device.keyRelease(getCode(((String) step.get("key")).charAt(0)));
                }
                break;
            default:
                throw new EngineException(EngineException.INVALID, "The step '" + type + "' is unknown.");
        }

        device.waitForIdle();
        EventThread.waitForEvents(timeout);
    }

    // Presses a real key, and says which character the keyboard does not have.
    private static void pressRealKey(Robot device, char key) {
        try {
            device.keyPress(getCode(key));
        } catch (IllegalArgumentException e) {
            throw new EngineException(EngineException.INVALID,
                "The real keyboard has no key for the character U+" + String.format("%04X", (int) key) + ".");
        }
    }

    // Brings the window to the front, because real input goes to whatever is there.
    private static void takeFocus(Window window, long timeout) throws Exception {
        if (window.isActive() || window.getType() == Window.Type.POPUP) {
            return;
        }

        EventThread.call(() -> {
            ComponentTree.assertNotBlocked(window);
            window.toFront();
            window.requestFocus();

            return null;
        }, timeout);

        if (Wait.until(() -> window.isActive() ? Boolean.TRUE : null, 1000) == null) {
            throw new EngineException(EngineException.NOT_INTERACTABLE,
                "Windows did not let the application come to the front, so no real input was sent.");
        }
    }

    // Creates the robot only when real input is wanted, because it needs a screen.
    private Robot getRobot() throws AWTException {
        if (robot == null) {
            if (GraphicsEnvironment.isHeadless()) {
                throw new EngineException(EngineException.UNSUPPORTED, "There is no real mouse and keyboard here.");
            }

            robot = new Robot();
            robot.setAutoDelay(10);
        }

        return robot;
    }

    // Finds the key code of a special key, a modifier or a character.
    private static int getCode(char key) {
        if (KeyMap.getModifier(key) != 0) {
            return KeyMap.getModifierCode(key);
        }

        return KeyMap.getCode(key) == KeyEvent.VK_UNDEFINED
            ? KeyEvent.getExtendedKeyCodeForChar(key)
            : KeyMap.getCode(key);
    }

    // A missing number counts as zero, which the protocol uses as its default.
    private static int getNumber(Map<String, Object> step, String name) {
        Object value = step.get(name);

        return value instanceof Number ? ((Number) value).intValue() : 0;
    }
}
