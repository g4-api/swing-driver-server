package g4.swing.engine;

import java.awt.Component;
import java.awt.Dialog;
import java.awt.Frame;
import java.awt.Graphics2D;
import java.awt.Point;
import java.awt.Rectangle;
import java.awt.Window;
import java.awt.event.InputEvent;
import java.awt.event.KeyEvent;
import java.awt.image.BufferedImage;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.util.ArrayList;
import java.util.Base64;
import java.util.List;
import javax.imageio.ImageIO;
import javax.swing.JComboBox;
import javax.swing.JComponent;
import javax.swing.JSpinner;
import javax.swing.SwingUtilities;
import javax.swing.text.JTextComponent;
import org.netbeans.jemmy.Timeout;
import org.netbeans.jemmy.operators.ComponentOperator;

/**
 * Acts on controls the way a user does, through events in the queue of the application. The real mouse and keyboard
 * stay free, and the window needs neither the focus nor a place on the visible screen.
 *
 * <p>Called from the thread of the channel. An action that opens a modal dialog returns when the dialog is open.</p>
 */
final class ComponentActions {
    private final ComponentRegistry registry;

    ComponentActions(ComponentRegistry registry) {
        this.registry = registry;
    }

    /** Clicks the middle of the visible part of a control with the left button. */
    void click(String reference, long timeout) throws Exception {
        JemmySetup.initialize();
        Component component = registry.resolve(reference);
        Point point = EventThread.call(() -> prepareClick(component), timeout);

        // Outside the event thread the driver only posts its events, so a dialog cannot block this thread.
        new SilentMouseDriver().clickMouse(new ComponentOperator(component), point.x, point.y, 1,
            InputEvent.BUTTON1_MASK, 0, new Timeout("click", 0));
        EventThread.waitForEvents(timeout);
    }

    /** Removes the text of an editable text control. */
    void clear(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);

        EventThread.perform(() -> {
            Component target = getInputTarget(component);
            assertInteractable(target);

            if (!(target instanceof JTextComponent) || !((JTextComponent) target).isEditable()) {
                throw new EngineException(EngineException.NOT_INTERACTABLE, "The control has no editable text.");
            }

            ((JTextComponent) target).setText("");
        }, timeout);
    }

    /** Types behind the existing text. Characters from U+E000 on are the special keys of WebDriver. */
    void type(String reference, String text, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        Component target = EventThread.call(() -> prepareTyping(component), timeout);
        int modifiers = 0;

        // Post one step per key, so the keys after one that opens a dialog are not lost.
        for (char key : text.toCharArray()) {
            int modifier = KeyMap.getModifier(key);

            if (key == KeyMap.NULL_KEY) {
                modifiers = 0;
            } else if (modifier != 0) {
                modifiers ^= modifier;
            } else {
                int held = modifiers;
                EventThread.post(() -> press(target, key, held));
            }
        }

        EventThread.waitForEvents(timeout);
    }

    /** Brings the window of a control to the front. */
    void activate(String reference, long timeout) throws Exception {
        Window window = getWindow(registry.resolve(reference));
        EventThread.perform(window::toFront, timeout);
    }

    /** Maximizes the window of a control, when the window can be maximized. */
    void maximize(String reference, long timeout) throws Exception {
        Window window = getWindow(registry.resolve(reference));

        EventThread.perform(() -> {
            if (!(window instanceof Frame) || !((Frame) window).isResizable()) {
                throw new EngineException(EngineException.NOT_INTERACTABLE, "This window cannot be maximized.");
            }

            ((Frame) window).setExtendedState(((Frame) window).getExtendedState() | Frame.MAXIMIZED_BOTH);
        }, timeout);
    }

    /** Lets a control paint itself, also when other windows cover it, and returns the picture as Base64 PNG. */
    String capture(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        BufferedImage image = EventThread.call(() -> paint(component), timeout);
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();

        // Encode on this thread, so a large window does not hold up the application longer than it has to.
        if (!ImageIO.write(image, "png", bytes)) {
            throw new IOException("This Java runtime cannot write PNG images.");
        }

        return Base64.getEncoder().encodeToString(bytes.toByteArray());
    }

    private static BufferedImage paint(Component component) {
        int width = Math.max(component.getWidth(), 1);
        int height = Math.max(component.getHeight(), 1);
        BufferedImage image = new BufferedImage(width, height, BufferedImage.TYPE_INT_RGB);
        Graphics2D graphics = image.createGraphics();

        try {
            graphics.setColor(component.getBackground());
            graphics.fillRect(0, 0, width, height);
            component.printAll(graphics);
        } finally {
            graphics.dispose();
        }

        return image;
    }

    private static Point prepareClick(Component component) {
        assertInteractable(component);

        if (!(component instanceof JComponent)) {
            return new Point(component.getWidth() / 2, component.getHeight() / 2);
        }

        JComponent control = (JComponent) component;
        control.scrollRectToVisible(new Rectangle(control.getSize()));
        Rectangle visible = control.getVisibleRect();

        if (visible.isEmpty()) {
            throw new EngineException(EngineException.NOT_INTERACTABLE, "No part of the control is visible.");
        }

        return new Point(visible.x + visible.width / 2, visible.y + visible.height / 2);
    }

    private static Component prepareTyping(Component component) {
        Component target = getInputTarget(component);
        assertInteractable(target);

        if (target instanceof JTextComponent) {
            JTextComponent field = (JTextComponent) target;

            if (!field.isEditable()) {
                throw new EngineException(EngineException.NOT_INTERACTABLE, "The text of the control is read-only.");
            }

            field.setCaretPosition(field.getDocument().getLength());
        }

        // Moves the focus inside the window only, so the window the user works in keeps the keyboard.
        target.requestFocusInWindow();

        return target;
    }

    /** The control inside a combo box or a spinner that takes the text. */
    private static Component getInputTarget(Component component) {
        if (component instanceof JComboBox && ((JComboBox<?>) component).isEditable()) {
            return ((JComboBox<?>) component).getEditor().getEditorComponent();
        }
        if (component instanceof JSpinner && ((JSpinner) component).getEditor() instanceof JSpinner.DefaultEditor) {
            return ((JSpinner.DefaultEditor) ((JSpinner) component).getEditor()).getTextField();
        }

        return component;
    }

    private static void press(Component target, char key, int modifiers) {
        int special = KeyMap.getCode(key);
        int code = special == KeyEvent.VK_UNDEFINED ? KeyEvent.getExtendedKeyCodeForChar(key) : special;
        char character = special == KeyEvent.VK_UNDEFINED ? key : KeyMap.getCharacter(special);

        // Sent to the control itself. The queue would send it to the focus owner, and drop it without one.
        send(target, KeyEvent.KEY_PRESSED, modifiers, code, character);
        if (character != KeyEvent.CHAR_UNDEFINED) {
            send(target, KeyEvent.KEY_TYPED, modifiers, KeyEvent.VK_UNDEFINED, character);
        }
        send(target, KeyEvent.KEY_RELEASED, modifiers, code, character);
    }

    private static void send(Component target, int id, int modifiers, int code, char character) {
        target.dispatchEvent(new KeyEvent(target, id, System.currentTimeMillis(), modifiers, code, character));
    }

    private static void assertInteractable(Component component) {
        if (!component.isEnabled()) {
            throw new EngineException(EngineException.NOT_INTERACTABLE, "The control is disabled.");
        }

        // Swing drops events for a blocked window without a word, so say what is in the way.
        Dialog dialog = getBlockingDialog(getWindow(component));
        if (dialog != null) {
            throw new EngineException(EngineException.NOT_INTERACTABLE,
                "The dialog '" + dialog.getTitle() + "' blocks the window of the control.");
        }
    }

    private static Dialog getBlockingDialog(Window window) {
        // A modal dialog that is open was opened last or owns the ones after it, so it is not checked itself.
        if (window instanceof Dialog && ((Dialog) window).isModal()) {
            return null;
        }

        List<Window> owners = new ArrayList<>();
        for (Window owner = window; owner != null; owner = owner.getOwner()) {
            owners.add(owner);
        }

        for (Window other : Window.getWindows()) {
            if (!(other instanceof Dialog) || !other.isShowing() || owners.contains(other)) {
                continue;
            }

            Dialog dialog = (Dialog) other;
            boolean isBlocking = dialog.getModalityType() == Dialog.ModalityType.DOCUMENT_MODAL
                ? isOwnedBy(dialog, owners.get(owners.size() - 1))
                : dialog.isModal() && window.getModalExclusionType() == Dialog.ModalExclusionType.NO_EXCLUDE;

            if (isBlocking) {
                return dialog;
            }
        }

        return null;
    }

    private static boolean isOwnedBy(Window window, Window owner) {
        for (Window current = window; current != null; current = current.getOwner()) {
            if (current == owner) {
                return true;
            }
        }

        return false;
    }

    private static Window getWindow(Component component) {
        return component instanceof Window ? (Window) component : SwingUtilities.getWindowAncestor(component);
    }
}
