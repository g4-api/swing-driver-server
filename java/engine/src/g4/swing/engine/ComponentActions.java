package g4.swing.engine;

import java.awt.Component;
import java.awt.Frame;
import java.awt.Graphics2D;
import java.awt.Point;
import java.awt.Rectangle;
import java.awt.Window;
import java.awt.event.FocusEvent;
import java.awt.event.FocusListener;
import java.awt.event.InputEvent;
import java.awt.event.KeyEvent;
import java.awt.event.WindowEvent;
import java.awt.image.BufferedImage;
import java.beans.PropertyVetoException;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.util.Base64;
import javax.imageio.ImageIO;
import javax.swing.JComboBox;
import javax.swing.JComponent;
import javax.swing.JInternalFrame;
import javax.swing.JMenuItem;
import javax.swing.JSpinner;
import javax.swing.JTable;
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

        if (ComponentTree.isMenuItem(component)) {
            new MenuActions(registry).choose((JMenuItem) component, timeout);

            return;
        }

        // An item without a place to click is selected by its control.
        // Some items have no place on the screen, such as the entries of a closed combo box.
        Item selected = EventThread.call(() -> {
            Item item = Items.resolve(component, reference);

            return item == null || item.isPainted() ? null : item;
        }, timeout);

        // Select such an item directly, because there is nothing to click.
        if (selected != null) {
            EventThread.call(() -> {
                assertInteractable(component, selected);

                return null;
            }, timeout);
            EventThread.post(selected::select);
            EventThread.waitForEvents(timeout);

            return;
        }

        // Bring everything else into view first, so the click hits it.
        Point point = EventThread.call(() -> prepareClick(component, Items.resolve(component, reference)), timeout);

        // Outside the event thread the driver only posts its events, so a dialog cannot block this thread.
        new SilentMouseDriver().clickMouse(new ComponentOperator(component), point.x, point.y, 1,
            InputEvent.BUTTON1_MASK, 0, new Timeout("click", 0));
        EventThread.waitForEvents(timeout);
    }

    /** Removes the text of an editable text control. */
    void clear(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);

        if (reference.indexOf(Items.SEPARATOR) >= 0) {
            EventThread.perform(() -> {
                Component editor = openEditor(component, reference);
                ((JTextComponent) editor).setText("");

                // A cell that takes no empty value stays open, so the text that follows can complete it.
                ((JTable) component).getCellEditor().stopCellEditing();
            }, timeout);

            return;
        }

        EventThread.perform(() -> {
            Component target = getInputTarget(component);
            ComponentTree.assertInteractable(target);

            if (!(target instanceof JTextComponent) || !((JTextComponent) target).isEditable()) {
                throw new EngineException(EngineException.NOT_INTERACTABLE, "The control has no editable text.");
            }

            ((JTextComponent) target).setText("");
        }, timeout);
    }

    /** Types behind the existing text. Characters from U+E000 on are the special keys of WebDriver. */
    void type(String reference, String text, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        boolean isCell = reference.indexOf(Items.SEPARATOR) >= 0;
        Component target = EventThread.call(
            () -> prepareTyping(isCell ? openEditor(component, reference) : component), timeout);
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

        // Store the text of a cell. A key such as Enter may have closed the editor already.
        if (isCell) {
            EventThread.perform(() -> {
                JTable table = (JTable) component;

                if (table.isEditing() && !table.getCellEditor().stopCellEditing()) {
                    throw new EngineException(EngineException.NOT_INTERACTABLE, "The cell does not accept the text.");
                }
            }, timeout);
        }
    }

    /** Brings an internal frame, or the window of a control, to the front. */
    void activate(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        JInternalFrame frame = ComponentTree.getInternalFrame(component);

        EventThread.perform(() -> {
            if (frame == null) {
                ComponentTree.getWindow(component).toFront();

                return;
            }

            change(() -> {
                frame.setIcon(false);
                frame.setSelected(true);
            });
            frame.moveToFront();
        }, timeout);
    }

    /** Closes an internal frame or the window of a control the way its close button does. */
    void close(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        JInternalFrame frame = ComponentTree.getInternalFrame(component);
        Window window = ComponentTree.getWindow(component);

        EventThread.call(() -> {
            ComponentTree.assertNotBlocked(window);

            if (frame != null && !frame.isClosable()) {
                throw new EngineException(EngineException.NOT_INTERACTABLE, "This frame cannot be closed.");
            }

            return null;
        }, timeout);

        // The application may ask a question first, so do not wait for the end of its work.
        EventThread.post(frame == null
            ? () -> window.dispatchEvent(new WindowEvent(window, WindowEvent.WINDOW_CLOSING))
            : frame::doDefaultCloseAction);
        EventThread.waitForEvents(timeout);
    }

    /** Gives an internal frame, its icon or a window the normal size. */
    void restore(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        JInternalFrame frame = ComponentTree.getInternalFrame(component);
        Window window = ComponentTree.getWindow(component);

        EventThread.perform(() -> {
            if (frame != null) {
                change(() -> {
                    frame.setIcon(false);
                    frame.setMaximum(false);
                });
            } else if (window instanceof Frame) {
                ((Frame) window).setExtendedState(Frame.NORMAL);
            }
        }, timeout);
    }

    /** Maximizes an internal frame or the window of a control, when it can be maximized. */
    void maximize(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        JInternalFrame frame = ComponentTree.getInternalFrame(component);
        Window window = ComponentTree.getWindow(component);

        EventThread.perform(() -> {
            if (frame != null && frame.isMaximizable()) {
                change(() -> frame.setMaximum(true));

                return;
            }

            if (frame != null || !(window instanceof Frame) || !((Frame) window).isResizable()) {
                throw new EngineException(EngineException.NOT_INTERACTABLE, "This window cannot be maximized.");
            }

            ((Frame) window).setExtendedState(((Frame) window).getExtendedState() | Frame.MAXIMIZED_BOTH);
        }, timeout);
    }

    /** Lets a control paint itself, also when other windows cover it, and returns the picture as Base64 PNG. */
    String capture(String reference, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        BufferedImage image = EventThread.call(() -> {
            Item item = Items.resolve(component, reference);
            Rectangle bounds = item == null ? new Rectangle(component.getSize()) : item.reveal();

            return paint(component, bounds == null ? new Rectangle() : bounds);
        }, timeout);
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();

        // Encode on this thread, so a large window does not hold up the application longer than it has to.
        if (!ImageIO.write(image, "png", bytes)) {
            throw new IOException("This Java runtime cannot write PNG images.");
        }

        return Base64.getEncoder().encodeToString(bytes.toByteArray());
    }

    // Lets the control draw itself into a picture, which also works while its window is covered.
    private static BufferedImage paint(Component component, Rectangle bounds) {
        int width = Math.max(bounds.width, 1);
        int height = Math.max(bounds.height, 1);
        BufferedImage image = new BufferedImage(width, height, BufferedImage.TYPE_INT_RGB);
        Graphics2D graphics = image.createGraphics();

        try {
            graphics.setColor(component.getBackground());
            graphics.fillRect(0, 0, width, height);
            graphics.translate(-bounds.x, -bounds.y);
            component.printAll(graphics);
        } finally {
            graphics.dispose();
        }

        return image;
    }

    /** Scrolls a control or one of its items into view and returns the place to click. */
    static Point prepareClick(Component component, Item item) {
        assertInteractable(component, item);

        if (item != null) {
            return item.getClickPoint();
        }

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

    // Finds the field that takes the text, and puts its caret at the end as a person does.
    private static Component prepareTyping(Component component) {
        Component target = getInputTarget(component);
        ComponentTree.assertInteractable(target);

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

    /** Opens the editor of a cell, or keeps the one that is open, and returns the text control in it. */
    private static Component openEditor(Component component, String reference) {
        Item item = Items.resolve(component, reference);

        if (!(item instanceof TableItems.Cell)) {
            throw new EngineException(EngineException.NOT_INTERACTABLE, "This item takes no text.");
        }

        // Bring the cell into view, because its editor only opens there.
        TableItems.Cell cell = (TableItems.Cell) item;
        JTable table = cell.table;
        assertInteractable(component, cell);
        cell.reveal();

        // Keep an open editor of this cell, so a second text is added to the first.
        boolean isOpen = table.isEditing() && table.getEditingRow() == cell.row
            && table.getEditingColumn() == cell.column;

        if (!isOpen && !table.editCellAt(cell.row, cell.column)) {
            throw new EngineException(EngineException.NOT_INTERACTABLE, "The cell is read-only.");
        }

        // A check box is an editor too. Close it again, because it takes no text.
        Component editor = getInputTarget(table.getEditorComponent());

        if (!(editor instanceof JTextComponent)) {
            table.getCellEditor().cancelCellEditing();
            throw new EngineException(EngineException.NOT_INTERACTABLE,
                "The editor of the cell takes no text. Click the cell instead.");
        }

        return editor;
    }

    // A control can be enabled while one of its items is not, so both are checked.
    private static void assertInteractable(Component component, Item item) {
        ComponentTree.assertInteractable(component);

        if (item != null && !item.isEnabled()) {
            throw new EngineException(EngineException.NOT_INTERACTABLE, "The item is disabled.");
        }
    }

    /** Runs a change that a listener of the application can refuse. */
    private static void change(FrameChange change) {
        try {
            change.run();
        } catch (PropertyVetoException e) {
            throw new EngineException(EngineException.NOT_INTERACTABLE,
                "The application refused the change. " + e.getMessage());
        }
    }

    private interface FrameChange {
        void run() throws PropertyVetoException;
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

    // Presses and releases one key.
    private static void press(Component target, char key, int modifiers) {
        pressDown(target, key, modifiers);
        pressUp(target, key, modifiers);
    }

    /** Presses a key. Sent to the control itself: the queue drops it when no control has the focus. */
    static void pressDown(Component target, char key, int modifiers) {
        markFocused(target);
        int special = KeyMap.getCode(key);
        int code = special == KeyEvent.VK_UNDEFINED ? KeyEvent.getExtendedKeyCodeForChar(key) : special;
        char character = special == KeyEvent.VK_UNDEFINED ? key : KeyMap.getCharacter(special);

        send(target, KeyEvent.KEY_PRESSED, modifiers, code, character);

        if (character != KeyEvent.CHAR_UNDEFINED) {
            send(target, KeyEvent.KEY_TYPED, modifiers, KeyEvent.VK_UNDEFINED, character);
        }
    }

    /**
     * Makes a text control the one that Swing takes for focused. Its Enter key asks for that control and does nothing
     * while the window has no focus. Only the listener of Swing is told, so the application sees no focus change.
     */
    private static void markFocused(Component target) {
        if (!(target instanceof JTextComponent) || target.isFocusOwner()) {
            return;
        }

        for (FocusListener listener : target.getFocusListeners()) {
            if (listener.getClass().getName().startsWith("javax.swing.text.JTextComponent$")) {
                listener.focusGained(new FocusEvent(target, FocusEvent.FOCUS_GAINED));
            }
        }
    }

    // Releases a key with the same code that pressing it used.
    static void pressUp(Component target, char key, int modifiers) {
        int special = KeyMap.getCode(key);
        int code = special == KeyEvent.VK_UNDEFINED ? KeyEvent.getExtendedKeyCodeForChar(key) : special;
        char character = special == KeyEvent.VK_UNDEFINED ? key : KeyMap.getCharacter(special);
        send(target, KeyEvent.KEY_RELEASED, modifiers, code, character);
    }

    // Sends a key to the control itself, so it arrives without the keyboard focus.
    private static void send(Component target, int id, int modifiers, int code, char character) {
        target.dispatchEvent(new KeyEvent(target, id, System.currentTimeMillis(), modifiers, code, character));
    }
}
