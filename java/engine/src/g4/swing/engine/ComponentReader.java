package g4.swing.engine;

import java.awt.Button;
import java.awt.Checkbox;
import java.awt.Component;
import java.awt.Container;
import java.awt.Dialog;
import java.awt.Frame;
import java.awt.KeyboardFocusManager;
import java.awt.Label;
import java.awt.Point;
import java.awt.TextComponent;
import java.awt.TextField;
import java.awt.Window;
import java.util.ArrayList;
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

        return read(component, getPath(component));
    }

    /** Reads the subtree of a control, or every open window when there is no reference. */
    List<Object> readTree(String reference) {
        List<Object> nodes = new ArrayList<>();

        if (reference != null) {
            Component component = registry.resolve(reference);
            nodes.add(readBranch(component, getPath(component)));

            return nodes;
        }

        List<Window> windows = getWindows();
        for (Window window : windows) {
            nodes.add(readBranch(window, getPath(window)));
        }

        return nodes;
    }

    /** Reads the open windows without their content. */
    List<Object> readWindows() {
        List<Object> nodes = new ArrayList<>();

        for (Window window : getWindows()) {
            nodes.add(read(window, getPath(window)));
        }

        return nodes;
    }

    private Map<String, Object> readBranch(Component component, String path) {
        Map<String, Object> node = read(component, path);

        if (!(component instanceof Container)) {
            return node;
        }

        List<Object> children = new ArrayList<>();
        Map<String, Integer> positions = new HashMap<>();

        for (Component child : ((Container) component).getComponents()) {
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

    private Map<String, Object> read(Component component, String path) {
        Map<String, Object> node = new LinkedHashMap<>();
        node.put("ref", registry.getReference(component));
        node.put("id", path);
        node.put("type", getType(component));
        node.put("className", component.getClass().getName());
        put(node, "name", component.getName());
        put(node, "text", getText(component));
        put(node, "label", getLabel(component));
        put(node, "tooltip", component instanceof JComponent ? ((JComponent) component).getToolTipText() : null);
        node.put("enabled", component.isEnabled());
        node.put("focused", component == KeyboardFocusManager.getCurrentKeyboardFocusManager().getFocusOwner());

        if (component instanceof AbstractButton) {
            node.put("selected", ((AbstractButton) component).isSelected());
        }

        if (component instanceof JTextComponent) {
            node.put("editable", ((JTextComponent) component).isEditable());
        }

        if (component instanceof Dialog) {
            node.put("modal", ((Dialog) component).isModal());
        }

        // A control can lose its window between two reads; it then has a size but no place on the screen.
        Point location = component.isShowing() ? component.getLocationOnScreen() : component.getLocation();
        node.put("x", location.x);
        node.put("y", location.y);
        node.put("width", component.getWidth());
        node.put("height", component.getHeight());

        return node;
    }

    /** The path from the window to the control, for example {@code /JFrame[0]/JRootPane[0]/JButton[2]}. */
    private static String getPath(Component component) {
        Container parent = component instanceof Window ? null : component.getParent();
        String type = getType(component);
        Object[] siblings = parent == null ? getWindows().toArray() : parent.getComponents();
        int position = 0;

        for (Object sibling : siblings) {
            if (sibling == component) {
                break;
            }
            if (getType((Component) sibling).equals(type)) {
                position++;
            }
        }

        return (parent == null ? "" : getPath(parent)) + "/" + type + "[" + position + "]";
    }

    /** The class of Swing or AWT behind the control, so {@code class SaveButton extends JButton} is a JButton. */
    private static String getType(Component component) {
        Class<?> type = component.getClass();

        while (!type.getName().startsWith("javax.swing.") && !type.getName().startsWith("java.awt.")
            || type.getName().indexOf('$') >= 0 || type.getName().contains(".plaf.")) {
            type = type.getSuperclass();
        }

        return type.getSimpleName();
    }

    /** The text of the label that belongs to a field through {@code setLabelFor}. */
    private static String getLabel(Component component) {
        Object label = component instanceof JComponent
            ? ((JComponent) component).getClientProperty("labeledBy")
            : null;

        return label instanceof JLabel ? ((JLabel) label).getText() : null;
    }

    private static String getText(Component component) {
        // A password never leaves the application, whatever the driver asks for.
        if (component instanceof JPasswordField
            || component instanceof TextField && ((TextField) component).echoCharIsSet()) {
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
            Object item = ((JComboBox<?>) component).getSelectedItem();

            return item == null ? null : item.toString();
        }
        if (component instanceof Frame) {
            return ((Frame) component).getTitle();
        }
        if (component instanceof Dialog) {
            return ((Dialog) component).getTitle();
        }
        if (component instanceof JInternalFrame) {
            return ((JInternalFrame) component).getTitle();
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

    private static List<Window> getWindows() {
        List<Window> windows = new ArrayList<>();

        for (Window window : Window.getWindows()) {
            if (window.isShowing()) {
                windows.add(window);
            }
        }

        return windows;
    }

    private static void put(Map<String, Object> node, String name, String value) {
        if (value != null) {
            node.put(name, value.length() > MAXIMUM_TEXT ? value.substring(0, MAXIMUM_TEXT) : value);
        }
    }
}
