package g4.swing.engine;

import java.awt.AWTEvent;
import java.awt.Component;
import java.awt.EventQueue;
import java.awt.Point;
import java.awt.Toolkit;
import java.awt.Window;
import java.awt.event.ActionListener;
import java.awt.event.AWTEventListener;
import java.awt.event.FocusEvent;
import java.awt.event.InputEvent;
import java.awt.event.KeyEvent;
import java.awt.event.MouseEvent;
import java.awt.event.WindowEvent;
import java.beans.PropertyChangeListener;
import java.io.File;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Objects;
import java.util.function.Consumer;
import javax.swing.AbstractButton;
import javax.swing.JComboBox;
import javax.swing.JComponent;
import javax.swing.JFileChooser;
import javax.swing.JInternalFrame;
import javax.swing.JList;
import javax.swing.JMenu;
import javax.swing.JMenuBar;
import javax.swing.JMenuItem;
import javax.swing.JPopupMenu;
import javax.swing.JScrollBar;
import javax.swing.JSlider;
import javax.swing.JSpinner;
import javax.swing.JSplitPane;
import javax.swing.JTabbedPane;
import javax.swing.JTable;
import javax.swing.JTextField;
import javax.swing.JTree;
import javax.swing.KeyStroke;
import javax.swing.MenuElement;
import javax.swing.MenuSelectionManager;
import javax.swing.SwingUtilities;
import javax.swing.Timer;
import javax.swing.table.TableCellEditor;
import javax.swing.text.JTextComponent;
import javax.swing.tree.TreePath;

/**
 * Turns what the user does in the application into steps that a flow can repeat.
 *
 * <p>The recorder only listens. It sees an event before the application does, so it describes a control as the user saw
 * it, also when the click closes the window. It reads the mouse, the keyboard and the windows and no events of the
 * controls, because one click can cause many of those and only the click belongs into the flow.</p>
 *
 * <p>Some steps are complete only later: a text when the user leaves the field, or a click when no second one follows.
 * Such a step waits in {@link #pending}, and there is never more than one, so the steps keep their order.</p>
 *
 * <p>Runs on the event dispatch thread only. No failure may reach the application.</p>
 */
final class Recorder implements AWTEventListener {
    /** The events of the user. Everything else the application does itself. */
    private static final long EVENTS = AWTEvent.MOUSE_EVENT_MASK | AWTEvent.KEY_EVENT_MASK | AWTEvent.FOCUS_EVENT_MASK
        | AWTEvent.WINDOW_EVENT_MASK;

    /** The time in which a second click makes a double click, when the system names none. */
    private static final int DEFAULT_CLICK_INTERVAL = 500;

    /** The additional time for a second click that a busy application gets late. Any other action ends the wait. */
    private static final int CLICK_DELAY = 1000;

    /** A mouse that moves further than this between down and up drags something. */
    private static final int DRAG_DISTANCE = 5;

    /** Stands for the text of a password field, which never leaves the application. */
    private static final String REDACTED = "***";

    /** The keys that move a selection or a value. */
    private static final List<Integer> MOVING_KEYS = Arrays.asList(KeyEvent.VK_UP, KeyEvent.VK_DOWN, KeyEvent.VK_LEFT,
        KeyEvent.VK_RIGHT, KeyEvent.VK_HOME, KeyEvent.VK_END, KeyEvent.VK_PAGE_UP, KeyEvent.VK_PAGE_DOWN);

    /** The keys of a text field that work together with the control key and only change its text. */
    private static final List<Integer> EDITING_KEYS = Arrays.asList(KeyEvent.VK_A, KeyEvent.VK_C, KeyEvent.VK_V,
        KeyEvent.VK_X, KeyEvent.VK_Z, KeyEvent.VK_Y, KeyEvent.VK_BACK_SPACE, KeyEvent.VK_DELETE, KeyEvent.VK_INSERT);

    private final ComponentReader reader;
    private final Consumer<Map<String, Object>> receiver;

    /** Removes the listeners from the controls that needed their own. */
    private final List<Runnable> cleanups = new ArrayList<>();

    /** The controls that have a listener already. */
    private final List<Component> watched = new ArrayList<>();

    private boolean isRecording;
    private Pending pending;
    private Press press;

    /** The button that the user holds down with the space key, as it was before. */
    private Step keyPress;

    /** The button that belongs to the key press. */
    private AbstractButton keyButton;

    /** The cell the user touched last, as it was before. */
    private CellState cell;

    /** The step for the files, described while the chooser is open. Swing hides it before it tells the choice. */
    private Step chooserStep;

    /** The button or the key that the user pressed last inside a file chooser. */
    private Step chooserPress;

    /** The control that the open context menu belongs to. */
    private Step contextStep;

    /**
     * Creates a recorder that does not listen yet.
     *
     * @param reader reads the controls
     * @param receiver takes every step. It is called on the event dispatch thread and must not wait
     */
    Recorder(ComponentReader reader, Consumer<Map<String, Object>> receiver) {
        this.reader = reader;
        this.receiver = receiver;
    }

    /** Starts to listen. While it already listens, the call only sends the step that still waits. */
    void start() {
        if (isRecording) {
            run(() -> settle(null));

            return;
        }

        isRecording = true;
        Toolkit.getDefaultToolkit().addAWTEventListener(this, EVENTS);
    }

    /** Sends the step that still waits and leaves the application without a trace. */
    void stop() {
        if (!isRecording) {
            return;
        }

        isRecording = false;
        Toolkit.getDefaultToolkit().removeAWTEventListener(this);
        run(() -> settle(null));
        cleanups.forEach(Recorder::run);
        cleanups.clear();
        watched.clear();

        // Forget what the user began, because the next recording starts at another place.
        press = null;
        keyPress = null;
        keyButton = null;
        cell = null;
        chooserStep = null;
        chooserPress = null;
        contextStep = null;
    }

    @Override
    public void eventDispatched(AWTEvent event) {
        run(() -> {
            if (event instanceof MouseEvent) {
                record((MouseEvent) event);
            } else if (event instanceof KeyEvent) {
                record((KeyEvent) event);
            } else if (event.getID() == FocusEvent.FOCUS_LOST && !((FocusEvent) event).isTemporary()) {
                // A user who only looks at another window comes back to the same field and goes on.
                leave((Component) event.getSource());
            } else if (event.getID() == WindowEvent.WINDOW_CLOSING) {
                closeWindow((Window) event.getSource());
            }
        });
    }

    // A mistake of the recorder costs one step at most. It must never change what the application does.
    private static void run(Runnable work) {
        try {
            work.run();
        } catch (RuntimeException | LinkageError e) {
            // The user goes on working, and the next step is recorded again.
        }
    }

    // ---- Mouse ----

    private void record(MouseEvent event) {
        if (event.getID() == MouseEvent.MOUSE_PRESSED) {
            pressMouse(event);
        } else if (event.getID() == MouseEvent.MOUSE_RELEASED) {
            releaseMouse(event);
        }
    }

    // Describes the control before the application reacts, and decides which kind of step this can become.
    private void pressMouse(MouseEvent event) {
        Component source = event.getComponent();
        Component component = getDeepest(source, event.getPoint());
        press = null;

        if (isMenu(component)) {
            // The step is complete when the user releases the mouse on an item.
            return;
        }

        contextStep = null;

        if (find(component, JScrollBar.class) != null || isDecoration(component) || !isEnabled(component)) {
            return;
        }

        if (track(component, null)) {
            return;
        }

        Point point = SwingUtilities.convertPoint(source, event.getPoint(), component);
        Item item = Items.getItemAt(component, point);

        // The empty part of a list is no target. In a tree the user can open a folder there.
        if (item == null && Items.isOwner(component)) {
            settle(null);
            watchExpansion(component, point);

            return;
        }

        // Without a listener below the mouse nothing happens, so the click does not belong into the flow.
        boolean isField = component instanceof JTextComponent && ((JTextComponent) component).isEditable();
        boolean isPlain = SwingUtilities.isLeftMouseButton(event);

        if (source instanceof Window || isField && isPlain) {
            settle(component);

            return;
        }

        // The first click of a double click waits for the second one, so it must not be sent now.
        boolean isSecond = event.getClickCount() == 2 && pending instanceof Click
            && ((Click) pending).isOn(component, item);

        if (!isSecond) {
            settle(null);
        }

        press = new Press(event, component, item, isSecond
            ? ((Click) pending).step
            : new Step("InvokeClick", "Mouse", component, item));

        if (component instanceof AbstractButton) {
            watchAction((AbstractButton) component);
        }
    }

    /**
     * Hears a pressed button that acts without a release. Java does that when the button loses the focus, for example
     * because another window opens at that moment. A dialog of the button can even keep the release away for ever.
     */
    private void watchAction(AbstractButton button) {
        if (watched.contains(button)) {
            return;
        }

        // The listener that was added last is called first, before the application opens a dialog.
        ActionListener listener = e -> run(() -> {
            if (press != null && press.component == button) {
                Press current = press;
                press = null;
                pend(new Click(current));
            } else if (keyPress != null && keyButton == button) {
                releaseSpace();
            }
        });
        watched.add(button);
        button.addActionListener(listener);
        cleanups.add(() -> button.removeActionListener(listener));
    }

    // Completes the click that the press started.
    private void releaseMouse(MouseEvent event) {
        JMenuItem menuItem = getMenuItem(event);

        if (menuItem != null) {
            chooseMenu(menuItem);

            return;
        }

        Press current = press;
        press = null;

        // The control that belongs to a value changes it during this event, so look at it afterwards.
        if (pending instanceof Change) {
            settleLater();
        }

        if (current == null || current.isDragged(event)) {
            return;
        }

        if (event.isPopupTrigger() || current.isPopupTrigger || SwingUtilities.isRightMouseButton(event)) {
            clickRight(current);

            return;
        }

        if (!SwingUtilities.isLeftMouseButton(event)) {
            return;
        }

        if (event.getClickCount() == 2 && pending instanceof Click) {
            current.step.name = "InvokeDoubleClick";
            settle(null);

            return;
        }

        pend(new Click(current));
    }

    // A context menu replaces the right click, because the flow opens and chooses in one step.
    private void clickRight(Press current) {
        settle(null);
        contextStep = current.step;
        EventQueue.invokeLater(() -> run(() -> {
            if (MenuActions.getContextMenu() == null && contextStep == current.step) {
                contextStep = null;
                current.step.name = "InvokeContextClick";
                send(current.step);
            }
        }));
    }

    // The deepest control is the one the user sees. Java names one with a listener, which can be around it.
    private static Component getDeepest(Component source, Point point) {
        Component deepest = SwingUtilities.getDeepestComponentAt(source, point.x, point.y);

        return deepest == null ? source : deepest;
    }

    // The bars that a look draws around a window or an internal frame. Their buttons count, except for a window,
    // whose close button is reported by the window itself.
    private static boolean isDecoration(Component component) {
        boolean isPainted = component.getClass().getName().contains(".plaf.");

        for (Component i = component; i != null && !(i instanceof JInternalFrame); i = i.getParent()) {
            if (i.getClass().getName().contains("TitlePane") && getInternalFrame(i) == null) {
                return true;
            }
        }

        return isPainted && component.getClass().getName().contains("TitlePane")
            && !(component instanceof AbstractButton);
    }

    private static JInternalFrame getInternalFrame(Component component) {
        return find(component, JInternalFrame.class);
    }

    // A disabled parent does not disable its children in Swing, so only the control itself counts.
    private static boolean isEnabled(Component component) {
        return component.isEnabled();
    }

    // ---- Controls with a value ----

    /**
     * Watches a control whose step is its new value or selection, and tells whether there is one.
     *
     * @param key the key the user pressed, or null for the mouse
     */
    private boolean track(Component component, KeyEvent key) {
        JFileChooser chooser = find(component, JFileChooser.class);

        if (chooser != null) {
            settle(null);
            watch(chooser);

            if (chooserStep == null) {
                chooserStep = new Step("SelectSwingFiles", "Form", chooser, null);
            }

            // One of these closes the chooser without a file.
            chooserPress = null;

            if (key == null && component instanceof AbstractButton) {
                chooserPress = new Step("InvokeClick", "Mouse", component, null);
            } else if (key != null && key.getKeyCode() == KeyEvent.VK_ESCAPE) {
                chooserPress = new Step("SendKeyboardKey", "Keyboard", component, null);
                chooserPress.value.put("key", "Escape");
            }

            return true;
        }

        JTable table = getTable(component);

        if (table != null) {
            watch(table);

            // The editor inside a table is part of the cell.
            if (component != table) {
                return true;
            }
        }

        JComboBox<?> combo = getCombo(component);

        if (combo != null) {
            // A text in an editable combo box is a text like any other.
            if (key != null && component instanceof JTextComponent && !MOVING_KEYS.contains(key.getKeyCode())) {
                return false;
            }

            pend(new Change(combo));

            return true;
        }

        for (Class<? extends Component> type : Arrays.asList(JSpinner.class, JSlider.class)) {
            Component owner = find(component, type);

            if (owner != null) {
                pend(new Change(owner));

                return true;
            }
        }

        if (component.getParent() instanceof JSplitPane && component.getClass().getName().contains("Divider")) {
            pend(new Change(component.getParent()));

            return true;
        }

        return false;
    }

    // Returns the table around a control, also for the list of a combo box that edits a cell.
    private static JTable getTable(Component component) {
        JComboBox<?> combo = getCombo(component);

        return find(combo == null ? component : combo, JTable.class);
    }

    // The open list of a combo box is a window of its own, and only its menu knows the combo box.
    private static JComboBox<?> getCombo(Component component) {
        JPopupMenu popup = find(component, JPopupMenu.class);
        Component start = popup != null && popup.getInvoker() instanceof JComboBox ? popup.getInvoker() : component;

        return find(start, JComboBox.class);
    }

    // Adds the listener that a table or a file chooser needs, once.
    private void watch(Component component) {
        if (component instanceof JTable) {
            JTable table = (JTable) component;

            // Remember the cell before the application can change it.
            cell = table.isEditing() ? cell : null;
        }

        if (watched.contains(component)) {
            return;
        }

        watched.add(component);

        if (component instanceof JTable) {
            PropertyChangeListener listener = e -> run(() -> editCell((JTable) component,
                (TableCellEditor) e.getOldValue(), (TableCellEditor) e.getNewValue()));
            component.addPropertyChangeListener("tableCellEditor", listener);
            cleanups.add(() -> component.removePropertyChangeListener("tableCellEditor", listener));
        } else {
            JFileChooser chooser = (JFileChooser) component;
            ActionListener listener = e -> run(() -> closeChooser(chooser, e.getActionCommand()));

            // The listener that was added last is called first, before the application closes the dialog.
            chooser.addActionListener(listener);
            cleanups.add(() -> chooser.removeActionListener(listener));
        }
    }

    // A file chooser is one step, whatever the user did to find the files.
    private void closeChooser(JFileChooser chooser, String command) {
        // The application can close the chooser itself, and then the user did nothing.
        if (JFileChooser.APPROVE_SELECTION.equals(command) && chooserStep != null) {
            File[] files = chooser.isMultiSelectionEnabled()
                ? chooser.getSelectedFiles()
                : new File[] {chooser.getSelectedFile()};
            List<Object> paths = new ArrayList<>();

            for (File file : files) {
                if (file != null) {
                    paths.add(file.getAbsolutePath());
                }
            }

            chooserStep.value.put("paths", paths);
            send(chooserStep);
        } else if (chooserPress != null) {
            send(chooserPress);
        }

        chooserStep = null;
        chooserPress = null;
    }

    // ---- Tables and trees ----

    // Called when a cell opens its editor, and again when it closes it.
    private void editCell(JTable table, TableCellEditor closed, TableCellEditor opened) {
        if (opened != null) {
            cell = new CellState(table);

            return;
        }

        CellState state = cell;
        cell = null;
        Object value = closed == null ? null : closed.getCellEditorValue();
        int row = table.getEditingRow();
        int column = table.getEditingColumn();

        // A check box changes with the click itself, which is a step already.
        if (state == null || value instanceof Boolean || row < 0 || column < 0) {
            return;
        }

        // The table still has the editor here. A cell can hide its text, and then only the value tells of a change.
        boolean isSecret = isSecretEditor(table.getEditorComponent());
        boolean isSame = isSecret
            ? Objects.equals(state.getValue(row, column), table.getValueAt(row, column))
            : Objects.equals(state.getText(row, column), new TableItems.Cell(table, row, column).getText());

        if (isSame) {
            return;
        }

        // The clicks that opened the editor are part of this step.
        if (pending instanceof Click && ((Click) pending).press.component == table) {
            pending.cancel();
            pending = null;
        }

        settle(null);
        Step step = new Step("SetSwingCell", "Form", table, null);
        Map<String, String> where = state.getWhere(row, column);
        String header = TableItems.getColumnText(table, column);
        step.value.put("column", header);

        if (where.isEmpty()) {
            step.value.put("row", row);
        } else {
            step.value.put("where", where);
        }

        if (isSecret) {
            step.value.put("value", REDACTED);
            step.value.put("isRedacted", true);
        } else {
            step.value.put("value", value == null ? "" : value.toString());
        }

        send(step);
    }

    // An editor can be a panel around its field, so look inside it too.
    private static boolean isSecretEditor(Component editor) {
        return editor != null && (ComponentReader.isSecret(editor)
            || ComponentTree.getChildren(editor).stream().anyMatch(Recorder::isSecretEditor));
    }

    // The handle of a folder lies beside its node, so compare the folder before and after the event.
    private void watchExpansion(Component component, Point point) {
        if (!(component instanceof JTree)) {
            return;
        }

        JTree tree = (JTree) component;
        TreePath path = tree.getClosestPathForLocation(point.x, point.y);

        if (path != null) {
            watchExpansion(tree, path);
        }
    }

    private void watchExpansion(JTree tree, TreePath path) {
        boolean wasExpanded = tree.isExpanded(path);
        int row = tree.getRowForPath(path);
        Step step = new Step("InvokeSwingMethod", "Form", tree, null);
        EventQueue.invokeLater(() -> run(() -> {
            if (tree.isExpanded(path) != wasExpanded) {
                step.value.put("method", wasExpanded ? "collapseRow" : "expandRow");
                step.value.put("arguments", Collections.singletonList(row));
                send(step);
            }
        }));
    }

    // ---- Menus ----

    private static boolean isMenu(Component component) {
        JPopupMenu popup = find(component, JPopupMenu.class);

        // The list of a combo box is a menu for Swing and not for the user.
        return component instanceof MenuElement && getCombo(component) == null
            || popup != null && !(popup.getInvoker() instanceof JComboBox);
    }

    // The item below the mouse. A user can also press on the menu, move to the item and release there.
    private static JMenuItem getMenuItem(MouseEvent event) {
        Component component = event.getComponent();

        if (!isMenu(component)) {
            return null;
        }

        JMenuItem selected = getSelectedMenuItem();
        boolean isInside = component instanceof JMenuItem && component.contains(event.getPoint());
        JMenuItem item = isInside ? (JMenuItem) component : selected;

        return item == null || item instanceof JMenu || !item.isEnabled() ? null : item;
    }

    private static JMenuItem getSelectedMenuItem() {
        MenuElement[] path = MenuSelectionManager.defaultManager().getSelectedPath();
        MenuElement last = path.length == 0 ? null : path[path.length - 1];

        return last instanceof JMenuItem ? (JMenuItem) last : null;
    }

    // Writes the way through the menus as one step.
    private void chooseMenu(JMenuItem item) {
        List<Object> path = new ArrayList<>();
        Component current = item;

        while (current instanceof JMenuItem) {
            path.add(0, ((JMenuItem) current).getText());
            current = ComponentTree.getParent(current);
        }

        settle(null);
        boolean isContext = current instanceof JPopupMenu;
        Component invoker = isContext ? ((JPopupMenu) current).getInvoker() : current;

        // The control was described when the user clicked it, before the menu lay above it.
        Step step = isContext && contextStep != null
            ? contextStep
            : new Step("", "", invoker == null ? item : invoker, null);
        contextStep = null;
        step.name = "SelectSwingMenu";
        step.type = "Mouse";
        step.value.put("path", path);
        step.value.put("isContextMenu", isContext);
        send(step);
    }

    // Finds the item of the menu bar that a shortcut belongs to.
    private static JMenuItem getAccelerated(Component component, KeyStroke stroke) {
        Window window = ComponentTree.getWindow(component);

        return window == null ? null : findItem(window, i -> stroke.equals(i.getAccelerator()));
    }

    private static JMenuItem findItem(Component component, java.util.function.Predicate<JMenuItem> condition) {
        // A menu of its own can belong to a hidden page, so look only at what the user can reach.
        if (!component.isVisible()) {
            return null;
        }

        for (Component child : ComponentTree.getChildren(component)) {
            boolean isItem = child instanceof JMenuItem && child.isEnabled();

            if (isItem && ComponentTree.getParent(child) != null && condition.test((JMenuItem) child)
                && isInMenuBar(child)) {
                return (JMenuItem) child;
            }

            JMenuItem found = findItem(child, condition);

            if (found != null) {
                return found;
            }
        }

        return null;
    }

    private static boolean isInMenuBar(Component component) {
        Component current = component;

        while (current instanceof JMenuItem) {
            current = ComponentTree.getParent(current);
        }

        return current instanceof JMenuBar;
    }

    // ---- Keyboard ----

    private void record(KeyEvent event) {
        if (event.getID() == KeyEvent.KEY_RELEASED) {
            // A button acts when the user releases the space key.
            if (event.getKeyCode() == KeyEvent.VK_SPACE && keyPress != null) {
                releaseSpace();
            }
        } else if (event.getID() == KeyEvent.KEY_PRESSED) {
            pressKey(event);
        } else if (pending == null && event.getComponent() instanceof JTextComponent) {
            // Some input methods send the character and no key.
            pressKey(event);
        }
    }

    private void releaseSpace() {
        Step step = keyPress;
        keyPress = null;
        settle(null);
        send(step);
    }

    private void pressKey(KeyEvent event) {
        Component component = event.getComponent();
        int key = event.getKeyCode();
        keyPress = null;

        // An open menu takes the keys. Only the one that chooses an item is a step.
        if (MenuSelectionManager.defaultManager().getSelectedPath().length > 0 && getCombo(component) == null) {
            JMenuItem item = getSelectedMenuItem();

            if ((key == KeyEvent.VK_ENTER || key == KeyEvent.VK_SPACE) && item != null && !(item instanceof JMenu)) {
                chooseMenu(item);
            }

            return;
        }

        if (isModifier(key) || pressShortcut(event)) {
            return;
        }

        if (track(component, event)) {
            return;
        }

        if (component instanceof JTextComponent) {
            pressTextKey((JTextComponent) component, event);
        } else if (component instanceof AbstractButton && key == KeyEvent.VK_SPACE) {
            settle(null);
            keyPress = new Step("InvokeClick", "Mouse", component, null);
            keyButton = (AbstractButton) component;
            watchAction(keyButton);
        } else if (component instanceof JTable && ((JTable) component).isEditing()) {
            // The cell reports its text when the editor closes.
            return;
        } else if (MOVING_KEYS.contains(key) || key == KeyEvent.VK_SPACE) {
            moveSelection(component);
        } else {
            pressPlainKey(component, event);
        }
    }

    // The arrow keys choose an item, and in a tree they also open and close folders.
    private void moveSelection(Component component) {
        if (component instanceof JTree) {
            JTree tree = (JTree) component;
            pend(new Change(tree));

            if (tree.getLeadSelectionPath() != null) {
                watchExpansion(tree, tree.getLeadSelectionPath());
            }
        } else if (Items.isOwner(component)) {
            pend(new Change(component));
        }
    }

    // Remembers the text before the first key, and sends it when the user leaves the field.
    private void pressTextKey(JTextComponent field, KeyEvent event) {
        boolean isLine = field instanceof JTextField;
        boolean isText = event.getKeyChar() != KeyEvent.CHAR_UNDEFINED && event.getKeyCode() != KeyEvent.VK_ESCAPE
            && (event.getKeyCode() != KeyEvent.VK_ENTER || !isLine) && event.getKeyCode() != KeyEvent.VK_TAB;

        if (field.isEditable() && isText) {
            pend(new Text(field));
        } else {
            pressPlainKey(field, event);
        }
    }

    // Enter, Escape and the function keys can start something in the application.
    private void pressPlainKey(Component component, KeyEvent event) {
        int key = event.getKeyCode();
        boolean isFunction = key >= KeyEvent.VK_F1 && key <= KeyEvent.VK_F12;
        String name = key == KeyEvent.VK_ENTER ? "Enter"
            : key == KeyEvent.VK_ESCAPE ? "Escape"
            : isFunction ? "F" + (key - KeyEvent.VK_F1 + 1) : null;

        if (name == null) {
            return;
        }

        settle(null);
        Step step = new Step("SendKeyboardKey", "Keyboard", component, null);
        step.value.put("key", name);
        send(step);
    }

    // A shortcut of a menu becomes the menu step, which also works on a computer with another keyboard.
    private boolean pressShortcut(KeyEvent event) {
        KeyStroke stroke = KeyStroke.getKeyStrokeForEvent(event);
        JMenuItem item = getAccelerated(event.getComponent(), stroke);

        if (item != null) {
            chooseMenu(item);

            return true;
        }

        // The control key together with Alt writes a character on many keyboards.
        boolean isCharacter = event.isControlDown() && event.isAltDown() || event.isAltGraphDown();
        boolean isShortcut = (event.isControlDown() || event.isAltDown() || event.isMetaDown()) && !isCharacter;

        if (!isShortcut) {
            return false;
        }

        boolean isEditing = event.getComponent() instanceof JTextComponent && !event.isAltDown()
            && EDITING_KEYS.contains(event.getKeyCode());
        boolean isMoving = MOVING_KEYS.contains(event.getKeyCode());

        if (isEditing || isMoving) {
            return false;
        }

        int key = event.getKeyCode();
        boolean isSimple = key >= KeyEvent.VK_0 && key <= KeyEvent.VK_9 || key >= KeyEvent.VK_A && key <= KeyEvent.VK_Z;
        int code = key;

        // Alt and a letter can open a menu, and the item that follows is the step.
        boolean isMenuKey = event.isAltDown() && findItem(ComponentTree.getWindow(event.getComponent()),
            i -> i instanceof JMenu && i.getMnemonic() == code) != null;

        if (isSimple && !isMenuKey) {
            settle(null);
            Step step = new Step("SendKeys", "Keyboard", event.getComponent(), null);
            step.value.put("text", String.valueOf((char) Character.toLowerCase(key)));
            step.value.put("modifiers", getModifiers(event));
            send(step);
        }

        return true;
    }

    private static List<Object> getModifiers(InputEvent event) {
        List<Object> modifiers = new ArrayList<>();

        if (event.isControlDown()) {
            modifiers.add("Control");
        }

        if (event.isAltDown()) {
            modifiers.add("Alt");
        }

        if (event.isShiftDown()) {
            modifiers.add("Shift");
        }

        if (event.isMetaDown()) {
            modifiers.add("Meta");
        }

        return modifiers;
    }

    private static boolean isModifier(int key) {
        return key == KeyEvent.VK_SHIFT || key == KeyEvent.VK_CONTROL || key == KeyEvent.VK_ALT
            || key == KeyEvent.VK_META || key == KeyEvent.VK_ALT_GRAPH || key == KeyEvent.VK_CAPS_LOCK
            || key == KeyEvent.VK_WINDOWS;
    }

    // ---- Windows ----

    // The text of a field is complete when the user leaves it.
    private void leave(Component component) {
        boolean isLeft = pending instanceof Text && pending.owner == component
            || pending instanceof Change && pending.owner instanceof JSpinner
                && SwingUtilities.isDescendingFrom(component, pending.owner);

        if (isLeft) {
            settle(null);
        }
    }

    // The close button of a window belongs to the system or to the look, so only the window reports it.
    private void closeWindow(Window window) {
        settle(null);
        Step step = new Step("InvokeSwingMethod", "Form", window, null);
        step.value.put("method", "close");
        step.value.put("arguments", Collections.emptyList());
        send(step);
    }

    // ---- Steps ----

    // Makes a step wait. One for the same control goes on, and any other is complete now.
    private void pend(Pending next) {
        if (pending != null && pending.getClass() == next.getClass() && pending.owner == next.owner
            && !(next instanceof Click)) {
            return;
        }

        settle(null);
        pending = next;
        next.begin();
    }

    // Sends the step that waits, unless it belongs to the control that the user still works with.
    private void settle(Component current) {
        if (pending != null && (current == null || pending.owner != current)) {
            Pending complete = pending;
            pending = null;
            complete.cancel();
            complete.complete();
        }
    }

    // Looks again after the application handled the event, because its own listeners come later.
    private void settleLater() {
        Pending current = pending;
        EventQueue.invokeLater(() -> run(() -> {
            boolean isOpen = current.owner instanceof JComboBox && ((JComboBox<?>) current.owner).isPopupVisible();

            // The buttons of a spinner are often pressed several times, which makes one step.
            if (pending == current && !isOpen && !(current.owner instanceof JSpinner)) {
                settle(null);
            }
        }));
    }

    private void send(Step step) {
        Map<String, Object> event = new LinkedHashMap<>();
        event.put("name", step.name);
        event.put("type", step.type);
        event.put("time", step.time);
        event.put("value", step.value);
        event.put("locators", step.locators);
        event.put("nodes", step.nodes);
        receiver.accept(event);
    }

    // Finds the control itself or the closest one around it that has the type.
    private static <T> T find(Component component, Class<T> type) {
        Component current = component;

        while (current != null && !type.isInstance(current)) {
            current = current.getParent();
        }

        return type.cast(current);
    }

    /** One step of the flow, with the control as it was when the user started. */
    private final class Step {
        final long time = System.currentTimeMillis();
        final Map<String, Object> value = new LinkedHashMap<>();
        final List<String> locators;
        final List<Object> nodes;
        String name;
        String type;

        Step(String name, String type, Component component, Item item) {
            this.name = name;
            this.type = type;
            locators = Locators.get(component, item);
            nodes = reader.readChain(component, item);
        }
    }

    /** The mouse button that is down. */
    private static final class Press {
        final Component component;
        final String key;
        final Step step;
        final boolean isPopupTrigger;
        private final Point location;

        Press(MouseEvent event, Component component, Item item, Step step) {
            this.component = component;
            this.step = step;
            key = item == null ? "" : item.getKey();
            isPopupTrigger = event.isPopupTrigger();
            location = event.getLocationOnScreen();
        }

        // A button ignores small and large moves inside its area, and everything else is dragged.
        boolean isDragged(MouseEvent event) {
            if (component instanceof AbstractButton) {
                Point point = SwingUtilities.convertPoint(event.getComponent(), event.getPoint(), component);

                return !component.contains(point);
            }

            return location.distance(event.getLocationOnScreen()) > DRAG_DISTANCE;
        }
    }

    /** A step that is not complete yet. */
    private abstract static class Pending {
        final Component owner;

        Pending(Component owner) {
            this.owner = owner;
        }

        void begin() {
        }

        void cancel() {
        }

        abstract void complete();
    }

    /** A click that can become a double click. */
    private final class Click extends Pending {
        final Press press;
        final Step step;
        private Timer timer;

        Click(Press press) {
            super(press.component);
            this.press = press;
            step = press.step;
        }

        boolean isOn(Component component, Item item) {
            return owner == component && press.key.equals(item == null ? "" : item.getKey());
        }

        @Override
        void begin() {
            Object interval = Toolkit.getDefaultToolkit().getDesktopProperty("awt.multiClickInterval");
            int wait = (interval instanceof Integer ? (Integer) interval : DEFAULT_CLICK_INTERVAL) + CLICK_DELAY;
            timer = new Timer(wait, e -> run(() -> {
                if (pending == this) {
                    settle(null);
                }
            }));
            timer.setRepeats(false);
            timer.start();
        }

        @Override
        void cancel() {
            timer.stop();
        }

        @Override
        void complete() {
            send(step);
        }
    }

    /** A text that the user still writes. */
    private final class Text extends Pending {
        private final JTextComponent field;
        private final boolean isSecret;
        private final String before;
        private final Step step;

        Text(JTextComponent field) {
            super(field);
            this.field = field;
            isSecret = ComponentReader.isSecret(field);
            before = isSecret ? null : field.getText();
            step = new Step("SendKeys", "Keyboard", field, null);
        }

        @Override
        void complete() {
            String after = isSecret ? REDACTED : field.getText();

            if (after.equals(before)) {
                return;
            }

            step.value.put("text", after);
            step.value.put("clear", isSecret || !before.isEmpty());

            if (isSecret) {
                step.value.put("isRedacted", true);
            }

            send(step);
        }
    }

    /** A value or a selection that the user still changes. */
    private final class Change extends Pending {
        private final Object before;
        private final Step step;

        Change(Component owner) {
            super(owner);
            before = read();
            step = isSelection() ? null : new Step("SetSwingProperty", "Form", owner, null);
        }

        private boolean isSelection() {
            return Items.isOwner(owner);
        }

        // Reads what the user changes, in a form that can be compared.
        private Object read() {
            if (owner instanceof JSlider) {
                return ((JSlider) owner).getValue();
            }

            if (owner instanceof JSplitPane) {
                return ((JSplitPane) owner).getDividerLocation();
            }

            if (owner instanceof JSpinner) {
                return readSpinner((JSpinner) owner);
            }

            Item item = getSelected();

            return item == null ? "" : item.getKey();
        }

        // The spinner takes its text only when the user leaves it, so read the text and not the value.
        private Object readSpinner(JSpinner spinner) {
            if (spinner.getEditor() instanceof JSpinner.DefaultEditor) {
                javax.swing.JFormattedTextField field = ((JSpinner.DefaultEditor) spinner.getEditor()).getTextField();

                try {
                    return field.getFormatter().stringToValue(field.getText());
                } catch (java.text.ParseException e) {
                    // The spinner drops such a text too and keeps its value.
                }
            }

            return spinner.getValue();
        }

        private Item getSelected() {
            if (owner instanceof JTable) {
                JTable table = (JTable) owner;
                int row = table.getSelectionModel().getLeadSelectionIndex();
                int column = table.getColumnModel().getSelectionModel().getLeadSelectionIndex();
                boolean isInside = row >= 0 && column >= 0 && row < table.getRowCount()
                    && column < table.getColumnCount();

                return isInside ? new TableItems.Cell(table, row, column) : null;
            }

            if (owner instanceof JTree) {
                TreePath path = ((JTree) owner).getSelectionPath();

                return path == null ? null : TreeItem.get((JTree) owner, path);
            }

            int index = owner instanceof JList ? ((JList<?>) owner).getSelectedIndex()
                : owner instanceof JComboBox ? ((JComboBox<?>) owner).getSelectedIndex()
                : owner instanceof JTabbedPane ? ((JTabbedPane) owner).getSelectedIndex() : -1;

            return index < 0 ? null : new ListItem(owner, index);
        }

        @Override
        void complete() {
            Object after = read();

            if (Objects.equals(before, after)) {
                return;
            }

            if (isSelection()) {
                Item item = getSelected();

                if (item != null) {
                    send(new Step("InvokeClick", "Mouse", owner, item));
                }

                return;
            }

            boolean isWhole = after instanceof Integer || after instanceof Long || after instanceof Short;

            if (isWhole) {
                step.value.put("name", owner instanceof JSplitPane ? "dividerLocation" : "value");
                step.value.put("value", after);
                send(step);
            } else if (owner instanceof JSpinner) {
                sendSpinnerText((JSpinner) owner);
            }
        }

        // A date or a word in a spinner has no property that a flow can set, so the flow types it.
        private void sendSpinnerText(JSpinner spinner) {
            if (!(spinner.getEditor() instanceof JSpinner.DefaultEditor)) {
                return;
            }

            step.name = "SendKeys";
            step.type = "Keyboard";
            step.value.put("text", ((JSpinner.DefaultEditor) spinner.getEditor()).getTextField().getText());
            step.value.put("clear", true);
            send(step);
            Step enter = new Step("SendKeyboardKey", "Keyboard", spinner, null);
            enter.value.put("key", "Enter");
            send(enter);
        }
    }

    /** The texts of a table before the user edits one of its cells. */
    private static final class CellState {
        private final JTable table;
        private final int row;
        private final int column;
        private final String text;
        private final Object value;
        private final Map<String, String> where;

        // The table opens the editor in the cell that has the selection.
        CellState(JTable table) {
            this.table = table;
            row = table.getSelectionModel().getLeadSelectionIndex();
            column = table.getColumnModel().getSelectionModel().getLeadSelectionIndex();
            boolean isInside = row >= 0 && column >= 0 && row < table.getRowCount() && column < table.getColumnCount();
            text = isInside ? new TableItems.Cell(table, row, column).getText() : null;
            value = isInside ? table.getValueAt(row, column) : null;
            where = isInside ? TableItems.getRowTexts(table, row, column) : Collections.emptyMap();
        }

        // Another cell than expected has no known text, which counts as a change.
        String getText(int editedRow, int editedColumn) {
            return editedRow == row && editedColumn == column ? text : null;
        }

        // Only for the comparison. The value of a password cell is never sent.
        Object getValue(int editedRow, int editedColumn) {
            return editedRow == row && editedColumn == column ? value : null;
        }

        Map<String, String> getWhere(int editedRow, int editedColumn) {
            return editedRow == row && editedColumn == column
                ? where
                : TableItems.getRowTexts(table, editedRow, editedColumn);
        }
    }
}
