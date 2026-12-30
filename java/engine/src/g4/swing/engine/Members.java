package g4.swing.engine;

import java.awt.Component;
import java.lang.reflect.InvocationTargetException;
import java.lang.reflect.Method;
import java.util.Arrays;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import javax.swing.AbstractButton;
import javax.swing.JComboBox;
import javax.swing.JComponent;
import javax.swing.JList;
import javax.swing.JProgressBar;
import javax.swing.JScrollBar;
import javax.swing.JSlider;
import javax.swing.JSpinner;
import javax.swing.JSplitPane;
import javax.swing.JTabbedPane;
import javax.swing.JTable;
import javax.swing.JTree;
import javax.swing.SpinnerNumberModel;
import javax.swing.text.JTextComponent;

/**
 * The methods and properties of Swing that a client may use directly. Everything else is refused, because a free call
 * can run any code of the application.
 */
final class Members {
    /** Methods with whole numbers as parameters, or none. */
    private static final Map<Class<?>, List<String>> METHODS = new LinkedHashMap<>();

    /** Properties a client can read. */
    private static final Map<Class<?>, List<String>> READABLE = new LinkedHashMap<>();

    /** Properties a client can also write. */
    private static final Map<Class<?>, List<String>> WRITABLE = new LinkedHashMap<>();

    static {
        METHODS.put(JTable.class, Arrays.asList(
            "clearSelection", "selectAll", "setRowSelectionInterval", "addRowSelectionInterval",
            "setColumnSelectionInterval"));
        METHODS.put(JTree.class, Arrays.asList("clearSelection", "expandRow", "collapseRow", "setSelectionRow"));
        METHODS.put(JList.class, Arrays.asList(
            "clearSelection", "setSelectionInterval", "addSelectionInterval", "ensureIndexIsVisible"));
        METHODS.put(JTextComponent.class, Arrays.asList("selectAll", "select"));
        METHODS.put(JComponent.class, Arrays.asList("requestFocusInWindow"));

        READABLE.put(JTable.class, Arrays.asList("rowCount", "columnCount", "selectedRow", "selectedRowCount",
            "selectedColumn"));
        READABLE.put(JTree.class, Arrays.asList("rowCount", "selectionCount"));
        READABLE.put(JComboBox.class, Arrays.asList("itemCount", "selectedIndex", "editable"));
        READABLE.put(JTabbedPane.class, Arrays.asList("tabCount", "selectedIndex"));
        READABLE.put(JList.class, Arrays.asList("selectedIndex"));
        READABLE.put(JSlider.class, Arrays.asList("value", "minimum", "maximum"));
        READABLE.put(JScrollBar.class, Arrays.asList("value", "minimum", "maximum", "visibleAmount"));
        READABLE.put(JProgressBar.class, Arrays.asList("value", "minimum", "maximum", "indeterminate"));
        READABLE.put(JSpinner.class, Arrays.asList("value"));
        READABLE.put(JSplitPane.class, Arrays.asList("dividerLocation"));
        READABLE.put(JTextComponent.class, Arrays.asList("caretPosition", "selectionStart", "selectionEnd",
            "editable"));
        READABLE.put(AbstractButton.class, Arrays.asList("selected", "mnemonic"));
        READABLE.put(JComponent.class, Arrays.asList("toolTipText", "visible", "enabled"));

        WRITABLE.put(JSlider.class, Arrays.asList("value"));
        WRITABLE.put(JSpinner.class, Arrays.asList("value"));
        WRITABLE.put(JScrollBar.class, Arrays.asList("value"));
        WRITABLE.put(JSplitPane.class, Arrays.asList("dividerLocation"));
        WRITABLE.put(JTextComponent.class, Arrays.asList("caretPosition"));
        WRITABLE.put(JTabbedPane.class, Arrays.asList("selectedIndex"));
        WRITABLE.put(JComboBox.class, Arrays.asList("selectedIndex"));
        WRITABLE.put(JList.class, Arrays.asList("selectedIndex"));
    }

    // Holds only static members, so nobody creates one.
    private Members() {
    }

    // Calls a method that is on the list.
    static Object call(Component component, String name, List<Object> arguments) throws Exception {
        assertAllowed(METHODS, component, name);

        return invoke(component, name, arguments);
    }

    // Reads a property that is on a list.
    static Object get(Component component, String name) throws Exception {
        // A property that can be written can always be read.
        assertAllowed(READABLE, component, name);
        String suffix = Character.toUpperCase(name.charAt(0)) + name.substring(1);

        for (Method method : component.getClass().getMethods()) {
            if (method.getParameterCount() == 0
                && (method.getName().equals("get" + suffix) || method.getName().equals("is" + suffix))) {
                return invoke(component, method.getName(), Arrays.asList());
            }
        }

        throw newException(component, name);
    }

    // Writes a property that is on the list, on a control that takes input.
    static void set(Component component, String name, Object value) throws Exception {
        assertAllowed(WRITABLE, component, name);
        ComponentTree.assertInteractable(component);

        if (component instanceof JSpinner) {
            setSpinner((JSpinner) component, value);

            return;
        }

        invoke(component, "set" + Character.toUpperCase(name.charAt(0)) + name.substring(1), Arrays.asList(value));
    }

    // A spinner takes any object and fails later with a wrong one, so give it the type it holds now.
    private static void setSpinner(JSpinner spinner, Object value) {
        Object current = spinner.getValue();
        Object converted = null;

        if (value instanceof Long && current instanceof Integer) {
            converted = Math.toIntExact((Long) value);
        } else if (value instanceof Long && current instanceof Long) {
            converted = value;
        } else if (value instanceof Long && current instanceof Double) {
            converted = ((Long) value).doubleValue();
        }

        // The model does not check the limits, but the user cannot pass them.
        boolean isOutside = converted != null && spinner.getModel() instanceof SpinnerNumberModel
            && isOutside((SpinnerNumberModel) spinner.getModel(), ((Number) converted).doubleValue());

        if (converted == null || isOutside) {
            throw new EngineException(EngineException.INVALID, "The spinner does not take the value '" + value + "'.");
        }

        spinner.setValue(converted);
    }

    private static boolean isOutside(SpinnerNumberModel model, double value) {
        return model.getMinimum() instanceof Number && value < ((Number) model.getMinimum()).doubleValue()
            || model.getMaximum() instanceof Number && value > ((Number) model.getMaximum()).doubleValue();
    }

    // Refuses everything that is not on the list for the type of the control.
    private static void assertAllowed(Map<Class<?>, List<String>> allowed, Component component, String name) {
        for (Map.Entry<Class<?>, List<String>> entry : allowed.entrySet()) {
            if (entry.getKey().isInstance(component) && entry.getValue().contains(name)) {
                return;
            }
        }

        throw newException(component, name);
    }

    // Finds the overload that takes these arguments and calls it.
    private static Object invoke(Component component, String name, List<Object> arguments) throws Exception {
        for (Method method : component.getClass().getMethods()) {
            // The class of the application can be hidden from this one, so call the declaration of Swing.
            if (!method.getName().equals(name) || method.getParameterCount() != arguments.size()) {
                continue;
            }

            // JSON knows fewer types than Java, so try to fit the values to this overload.
            Object[] values = convert(method.getParameterTypes(), arguments);

            if (values == null) {
                continue;
            }

            // Return only plain values, because a control cannot travel to the driver.
            try {
                Object result = getSwingMethod(component.getClass(), method).invoke(component, values);

                return result == null || result instanceof Number || result instanceof Boolean
                    ? result
                    : result.toString();
            } catch (InvocationTargetException e) {
                if (e.getCause() instanceof IllegalArgumentException
                    || e.getCause() instanceof IndexOutOfBoundsException) {
                    throw new EngineException(EngineException.INVALID, "'" + name + "' refused its arguments. "
                        + e.getCause().getMessage());
                }
                throw e.getCause() instanceof Exception ? (Exception) e.getCause() : e;
            }
        }

        throw new EngineException(EngineException.INVALID,
            "'" + name + "' does not take these arguments: " + arguments + ".");
    }

    // Finds the method in a public class of Swing, because Java refuses calls through hidden classes.
    private static Method getSwingMethod(Class<?> type, Method method) throws NoSuchMethodException {
        Method found = method;

        for (Class<?> current = type; current != null; current = current.getSuperclass()) {
            boolean isSwing = current.getName().startsWith("javax.swing.");

            if (isSwing && java.lang.reflect.Modifier.isPublic(current.getModifiers())) {
                found = current.getMethod(method.getName(), method.getParameterTypes());
                break;
            }
        }

        return found;
    }

    /** Converts whole numbers and flags to the types of a method, or returns null when they do not fit. */
    private static Object[] convert(Class<?>[] types, List<Object> arguments) {
        Object[] values = new Object[types.length];

        for (int i = 0; i < types.length; i++) {
            Object argument = arguments.get(i);

            if (types[i] == int.class && argument instanceof Long) {
                values[i] = Math.toIntExact((Long) argument);
            } else if (types[i] == boolean.class && argument instanceof Boolean) {
                values[i] = argument;
            } else {
                return null;
            }
        }

        return values;
    }

    // Names the member and the type, so the caller sees what does not fit.
    private static EngineException newException(Component component, String name) {
        return new EngineException(EngineException.UNSUPPORTED,
            "'" + name + "' cannot be used on a " + ComponentReader.getType(component) + ".");
    }
}
