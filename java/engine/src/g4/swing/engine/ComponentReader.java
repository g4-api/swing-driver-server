package g4.swing.engine;

import java.awt.Button;
import java.awt.Checkbox;
import java.awt.Component;
import java.awt.Dialog;
import java.awt.Frame;
import java.awt.GraphicsDevice;
import java.awt.GraphicsEnvironment;
import java.awt.KeyboardFocusManager;
import java.awt.Label;
import java.awt.Point;
import java.awt.Rectangle;
import java.awt.TextComponent;
import java.awt.TextField;
import java.awt.Window;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import javax.swing.AbstractButton;
import javax.swing.JComboBox;
import javax.swing.JComponent;
import javax.swing.JInternalFrame;
import javax.swing.JLabel;
import javax.swing.JPasswordField;
import javax.swing.JProgressBar;
import javax.swing.JScrollBar;
import javax.swing.JSlider;
import javax.swing.JSpinner;
import javax.swing.SwingUtilities;
import javax.swing.text.JTextComponent;

/**
 * Turns windows and controls into the maps the driver receives. Runs on the event dispatch thread only.
 */
final class ComponentReader {
    /** Longer texts are cut, so one text area with a log file does not slow down every search. */
    private static final int MAXIMUM_TEXT = 4096;

    private final ComponentRegistry registry;

    ComponentReader(ComponentRegistry registry) {
        this.registry = registry;
    }

    /** Reads one control without its children. */
    Map<String, Object> readElement(String reference) {
        Component component = registry.resolve(reference);
        Item item = Items.resolve(component, reference);

        return item == null
            ? read(component, getPath(component))
            : read(item, registry.getReference(component), getPath(component));
    }

    /** Reads a control or its item with the controls around it, from the window down. */
    List<Object> readChain(Component component, Item item) {
        List<Object> nodes = new ArrayList<>();

        for (Component i = component; i != null; i = ComponentTree.getParent(i)) {
            nodes.add(0, read(i, getPath(i)));
        }

        if (item != null) {
            nodes.add(read(item, registry.getReference(component), getPath(component)));
        }

        return nodes;
    }

    /**
     * Reads a control with its locators and the controls around it, as a recorded step holds them. Returns null when no
     * window of the application is there.
     *
     * @param point the place on the screen, or null for the mouse
     * @param isFocused whether to take the control with the focus instead
     */
    Map<String, Object> describe(Point point, boolean isFocused) {
        Component component = null;
        Item item = null;

        if (isFocused) {
            component = findFocusOwner();
        } else {
            for (Window window : point == null ? ComponentTree.getWindows() : getWindowsAt(point)) {
                // The window system answers for the mouse, so a window of another program in front counts.
                Point inside = point == null
                    ? window.getMousePosition(true)
                    : getInside(window, point);

                if (inside != null) {
                    Component deepest = SwingUtilities.getDeepestComponentAt(window, inside.x, inside.y);
                    component = deepest == null ? window : deepest;
                    item = Items.getItemAt(component, SwingUtilities.convertPoint(window, inside, component));
                    break;
                }
            }
        }

        if (component == null) {
            return null;
        }

        Map<String, Object> description = new LinkedHashMap<>();
        description.put("locators", Locators.get(component, item));
        description.put("nodes", readChain(component, item));

        return description;
    }

    // Turns a place on the screen into one inside the window.
    private static Point getInside(Window window, Point point) {
        Point location = ComponentTree.getScreenLocation(window);

        return new Point(point.x - location.x, point.y - location.y);
    }

    // The window in front at a place, in the form of a list, which is empty beside all windows.
    private static List<Window> getWindowsAt(Point point) {
        Window window = ComponentTree.getWindowAt(point, null);

        return window == null ? Collections.emptyList() : Collections.singletonList(window);
    }

    // Java names no owner while another application has the keyboard, so ask the newest window for its last one.
    private static Component findFocusOwner() {
        Component owner = KeyboardFocusManager.getCurrentKeyboardFocusManager().getFocusOwner();
        List<Window> windows = ComponentTree.getWindows();

        for (int i = windows.size() - 1; i >= 0 && owner == null; i--) {
            owner = windows.get(i).getMostRecentFocusOwner();
        }

        return owner;
    }

    /** Reads the deepest control or item at a place of the screen, or returns null when there is none. */
    Map<String, Object> readElementAt(Point point, String windowReference) {
        Window preferred = windowReference == null
            ? null
            : ComponentTree.getWindow(registry.resolve(windowReference));
        Window window = ComponentTree.getWindowAt(point, preferred);

        return window == null
            ? null
            : readElementAt(window, getInside(window, point));
    }

    /**
     * Reads the deepest control or item under the mouse, or returns null when no window of the application is there.
     *
     * <p>The window system answers, so a window of another program in front counts, and no scaling has to be known.</p>
     */
    Map<String, Object> readElementAtPointer() {
        for (Window window : ComponentTree.getWindows()) {
            Point point = window.getMousePosition(true);

            if (point != null) {
                return readElementAt(window, point);
            }
        }

        return null;
    }

    /** Reads an item that was just found. */
    Map<String, Object> readItem(Item item) {
        return read(item, registry.getReference(item.owner), getPath(item.owner));
    }

    /** Reads the subtree of a control, or every open window when there is no reference. */
    List<Object> readTree(String reference) {
        List<Object> nodes = new ArrayList<>();

        if (reference != null) {
            Component component = registry.resolve(reference);
            Item item = Items.resolve(component, reference);
            nodes.add(item == null
                ? readBranch(component, getPath(component))
                : readBranch(item, registry.getReference(component), getPath(component)));

            return nodes;
        }

        for (Window window : ComponentTree.getWindows()) {
            nodes.add(readBranch(window, getPath(window)));
        }

        return nodes;
    }

    /** Reads the place and size of every screen, the main one first. */
    List<Object> readScreens() {
        GraphicsEnvironment environment = GraphicsEnvironment.getLocalGraphicsEnvironment();
        GraphicsDevice main = environment.getDefaultScreenDevice();
        List<Object> screens = new ArrayList<>();

        for (GraphicsDevice device : environment.getScreenDevices()) {
            Rectangle bounds = device.getDefaultConfiguration().getBounds();
            Map<String, Object> screen = new LinkedHashMap<>();
            screen.put("x", bounds.x);
            screen.put("y", bounds.y);
            screen.put("width", bounds.width);
            screen.put("height", bounds.height);
            screens.add(device.equals(main) ? 0 : screens.size(), screen);
        }

        return screens;
    }

    /** Reads the open windows without their content. */
    List<Object> readWindows() {
        List<Object> nodes = new ArrayList<>();

        for (Window window : ComponentTree.getWindows()) {
            nodes.add(read(window, getPath(window)));
        }

        return nodes;
    }

    /** Reads the deepest control or item at a place of one window. The window itself counts where it is empty. */
    private Map<String, Object> readElementAt(Window window, Point point) {
        Component component = SwingUtilities.getDeepestComponentAt(window, point.x, point.y);
        component = component == null ? window : component;

        Item item = Items.getItemAt(component, SwingUtilities.convertPoint(window, point, component));

        return item == null
            ? read(component, getPath(component))
            : read(item, registry.getReference(component), getPath(component));
    }

    // Reads a control with its items first and then the controls inside it.
    private Map<String, Object> readBranch(Component component, String path) {
        Map<String, Object> node = read(component, path);

        List<Object> children = new ArrayList<>();

        for (Item item : Items.getItems(component)) {
            children.add(readBranch(item, (String) node.get("ref"), path));
        }

        Map<String, Integer> positions = new HashMap<>();

        for (Component child : ComponentTree.getChildren(component)) {
            // Count hidden controls too, so a path does not change when a sibling is shown.
            String type = getType(child);
            int position = positions.merge(type, 1, Integer::sum) - 1;

            // A hidden page of a card layout or a tab is not part of what the user sees.
            if (child.isVisible()) {
                children.add(readBranch(child, path + "/" + type + "[" + position + "]"));
            }
        }

        if (!children.isEmpty()) {
            node.put("children", children);
        }

        return node;
    }

    // Reads an item with the items inside it, such as the nodes of a folder.
    private Map<String, Object> readBranch(Item item, String ownerReference, String ownerPath) {
        Map<String, Object> node = read(item, ownerReference, ownerPath);
        List<Object> children = new ArrayList<>();

        for (Item child : item.getChildren()) {
            children.add(readBranch(child, ownerReference, ownerPath));
        }

        if (!children.isEmpty()) {
            node.put("children", children);
        }

        return node;
    }

    // Describes an item in the same form as a control, so locators treat both alike.
    private static Map<String, Object> read(Item item, String ownerReference, String ownerPath) {
        Map<String, Object> node = new LinkedHashMap<>();
        node.put("ref", ownerReference + Items.SEPARATOR + item.getKey());
        node.put("id", ownerPath + item.getPath());
        node.put("type", item.getType());
        put(node, "text", item.getText());
        node.put("enabled", item.isEnabled());
        node.put("focused", false);
        node.put("selected", item.isSelected());
        item.describe(node);

        // An item without a place, such as an entry of a closed combo box, has a size of zero.
        Rectangle bounds = item.getBounds();
        bounds = bounds == null ? new Rectangle() : bounds;
        Point location = item.owner.isShowing() ? item.owner.getLocationOnScreen() : item.owner.getLocation();
        node.put("x", location.x + bounds.x);
        node.put("y", location.y + bounds.y);
        node.put("width", bounds.width);
        node.put("height", bounds.height);

        return node;
    }

    // Describes a control. A value that it does not have is left out.
    private Map<String, Object> read(Component component, String path) {
        // These facts belong to every control.
        Map<String, Object> node = new LinkedHashMap<>();
        node.put("ref", registry.getReference(component));
        node.put("id", path);
        node.put("type", getType(component));
        node.put("className", component.getClass().getName());
        put(node, "name", component.getName());
        put(node, "text", getText(component));
        put(node, "label", getLabel(component));
        put(node, "tooltip", getTooltip(component));
        node.put("enabled", component.isEnabled());
        node.put("focused", component == KeyboardFocusManager.getCurrentKeyboardFocusManager().getFocusOwner());

        // These states exist only for some types, so a locator can test whether they are there.
        if (component instanceof AbstractButton) {
            node.put("selected", ((AbstractButton) component).isSelected());
        }

        if (component instanceof JTextComponent) {
            node.put("editable", ((JTextComponent) component).isEditable());
        }

        if (component instanceof Dialog) {
            node.put("modal", ((Dialog) component).isModal());
        }

        put(node, "value", getValue(component));
        Items.describe(component, node);

        // A control can lose its window between two reads; it then has a size but no place on the screen.
        Point location = component.isShowing() ? component.getLocationOnScreen() : component.getLocation();
        node.put("x", location.x);
        node.put("y", location.y);
        node.put("width", component.getWidth());
        node.put("height", component.getHeight());

        return node;
    }

    /** The path from the window to the control, for example {@code /JFrame[0]/JRootPane[0]/JButton[2]}. */
    static String getPath(Component component) {
        Component parent = ComponentTree.getParent(component);
        String type = getType(component);
        List<? extends Component> siblings = parent == null
            ? ComponentTree.getWindows()
            : ComponentTree.getChildren(parent);
        int position = 0;

        for (Component sibling : siblings) {
            if (sibling == component) {
                break;
            }

            if (getType(sibling).equals(type)) {
                position++;
            }
        }

        return (parent == null ? "" : getPath(parent)) + "/" + type + "[" + position + "]";
    }

    /** The class of Swing or AWT behind the control, so {@code class SaveButton extends JButton} is a JButton. */
    static String getType(Component component) {
        // The icon of a minimized internal frame is a nested class, which the rule below skips.
        if (component instanceof JInternalFrame.JDesktopIcon) {
            return "JDesktopIcon";
        }

        Class<?> type = component.getClass();

        while (!type.getName().startsWith("javax.swing.") && !type.getName().startsWith("java.awt.")
            || type.getName().indexOf('$') >= 0 || type.getName().contains(".plaf.")) {
            type = type.getSuperclass();
        }

        return type.getSimpleName();
    }

    /** The text of the label that belongs to a field through {@code setLabelFor}. */
    static String getLabel(Component component) {
        Object label = component instanceof JComponent
            ? ((JComponent) component).getClientProperty("labeledBy")
            : null;

        return label instanceof JLabel ? ((JLabel) label).getText() : null;
    }

    /** The text that appears when the mouse rests on the control. */
    static String getTooltip(Component component) {
        return component instanceof JComponent ? ((JComponent) component).getToolTipText() : null;
    }

    /** The position of a slider and similar controls. */
    private static String getValue(Component component) {
        if (component instanceof JSlider) {
            return String.valueOf(((JSlider) component).getValue());
        }

        if (component instanceof JProgressBar) {
            return String.valueOf(((JProgressBar) component).getValue());
        }

        if (component instanceof JScrollBar) {
            return String.valueOf(((JScrollBar) component).getValue());
        }

        return component instanceof JSpinner ? String.valueOf(((JSpinner) component).getValue()) : null;
    }

    /** Tells whether a control hides its text. A password never leaves the application, whatever the driver asks. */
    static boolean isSecret(Component component) {
        return component instanceof JPasswordField
            || component instanceof TextField && ((TextField) component).echoCharIsSet();
    }

    // Returns the text a person sees, and never the one of a password field.
    static String getText(Component component) {
        if (isSecret(component)) {
            return null;
        }

        if (component instanceof JLabel) {
            return ((JLabel) component).getText();
        }

        if (component instanceof AbstractButton) {
            return ((AbstractButton) component).getText();
        }

        if (component instanceof JTextComponent) {
            return ((JTextComponent) component).getText();
        }

        if (component instanceof JComboBox) {
            JComboBox<?> combo = (JComboBox<?>) component;

            // Show an entry the way the entry itself does. An editable combo box can hold a text that is no entry.
            if (combo.getSelectedIndex() >= 0) {
                return new ListItem(combo, combo.getSelectedIndex()).getText();
            }

            return combo.getSelectedItem() == null ? null : combo.getSelectedItem().toString();
        }

        if (component instanceof Frame) {
            return ((Frame) component).getTitle();
        }

        if (component instanceof Dialog) {
            return ((Dialog) component).getTitle();
        }

        if (ComponentTree.getInternalFrame(component) != null) {
            return ComponentTree.getInternalFrame(component).getTitle();
        }

        if (component instanceof Label) {
            return ((Label) component).getText();
        }

        if (component instanceof Button) {
            return ((Button) component).getLabel();
        }

        if (component instanceof Checkbox) {
            return ((Checkbox) component).getLabel();
        }

        if (component instanceof TextComponent) {
            return ((TextComponent) component).getText();
        }

        return null;
    }

    // Leaves out what is missing and shortens what is very long, so one control cannot fill the answer.
    private static void put(Map<String, Object> node, String name, String value) {
        if (value != null) {
            node.put(name, value.length() > MAXIMUM_TEXT ? value.substring(0, MAXIMUM_TEXT) : value);
        }
    }
}
