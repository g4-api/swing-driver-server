package g4.swing.engine;

import java.awt.Button;
import java.awt.Checkbox;
import java.awt.Component;
import java.awt.Label;
import java.awt.Window;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Pattern;
import javax.swing.AbstractButton;
import javax.swing.JInternalFrame;
import javax.swing.JLabel;

/**
 * Writes the XPath locators of a control or an item, the most stable one first.
 *
 * <p>Every locator is counted in the open windows before it is offered, so it finds exactly one element at the moment
 * of the recording. The last one is the position, which always works until the layout changes. Runs on the event
 * dispatch thread only.</p>
 */
final class Locators {
    /** Matches the names that Java gives to windows and to the panes inside them. They change between two runs. */
    private static final Pattern GENERATED_NAME = Pattern.compile("(?:dialog|frame|win)\\d+|null\\..+");

    /** A longer text is content and no title, so it makes no good locator. */
    private static final int MAXIMUM_TEXT = 100;

    // Holds only static members, so nobody creates one.
    private Locators() {
    }

    /** The locators of a control, or of the item inside it. */
    static List<String> get(Component component, Item item) {
        List<String> locators = getControl(component);

        if (item == null) {
            return locators;
        }

        String suffix = getItem(item);
        locators.replaceAll(i -> i + suffix);

        return locators;
    }

    // Tries the attributes alone, then inside the closest parent that can be told apart, and ends with the position.
    private static List<String> getControl(Component component) {
        List<String> locators = new ArrayList<>();
        List<String> conditions = getConditions(component);
        String type = ComponentReader.getType(component);

        for (String condition : conditions) {
            if (count(null, type, condition) == 1) {
                locators.add("//" + type + "[" + condition + "]");
            }
        }

        if (locators.isEmpty()) {
            addInsideParent(component, type, conditions, locators);
        }

        locators.add("//" + type + "[@id=" + quote(ComponentReader.getPath(component)) + "]");

        return locators;
    }

    // Starts from a parent with its own locator, because a name can repeat on another page of the application.
    private static void addInsideParent(Component component, String type, List<String> conditions,
        List<String> locators) {
        Component parent = ComponentTree.getParent(component);

        for (; parent != null && locators.isEmpty(); parent = ComponentTree.getParent(parent)) {
            String parentType = ComponentReader.getType(parent);

            for (String parentCondition : getConditions(parent)) {
                if (count(null, parentType, parentCondition) != 1) {
                    continue;
                }

                String prefix = "//" + parentType + "[" + parentCondition + "]//" + type;

                for (String condition : conditions) {
                    if (count(parent, type, condition) == 1) {
                        locators.add(prefix + "[" + condition + "]");
                    }
                }

                // A control without any text is still found when its parent has only one of its kind.
                if (locators.isEmpty() && count(parent, type, null) == 1) {
                    locators.add(prefix);
                }

                break;
            }
        }
    }

    /** The conditions that identify a control for a person. The content of a field is none, because it changes. */
    private static List<String> getConditions(Component component) {
        Map<String, String> attributes = getAttributes(component);
        List<String> conditions = new ArrayList<>();

        for (Map.Entry<String, String> entry : attributes.entrySet()) {
            conditions.add("@" + entry.getKey() + "=" + quote(entry.getValue()));
        }

        return conditions;
    }

    // Reads the attributes in the order of their stability.
    private static Map<String, String> getAttributes(Component component) {
        Map<String, String> attributes = new LinkedHashMap<>();
        String name = component.getName();

        if (name != null && !GENERATED_NAME.matcher(name).matches()) {
            put(attributes, "name", name);
        }

        if (isTitled(component)) {
            put(attributes, "text", ComponentReader.getText(component));
        }

        put(attributes, "label", ComponentReader.getLabel(component));
        put(attributes, "tooltip", ComponentReader.getTooltip(component));

        return attributes;
    }

    // Tells whether the text belongs to the control and is not what the user typed or chose.
    private static boolean isTitled(Component component) {
        return component instanceof AbstractButton || component instanceof JLabel || component instanceof Window
            || component instanceof JInternalFrame || component instanceof Label || component instanceof Button
            || component instanceof Checkbox;
    }

    // Leaves out a text that cannot stand in a locator.
    private static void put(Map<String, String> attributes, String name, String value) {
        boolean isUsable = value != null && !value.trim().isEmpty() && value.length() <= MAXIMUM_TEXT
            && value.chars().noneMatch(Character::isISOControl);

        if (isUsable) {
            attributes.put(name, value);
        }
    }

    /** Counts the visible controls of a type that match, and stops at two, because more make no difference. */
    private static int count(Component start, String type, String condition) {
        int found = 0;
        List<? extends Component> children = start == null
            ? ComponentTree.getWindows()
            : ComponentTree.getChildren(start);

        for (Component child : children) {
            if (!child.isVisible()) {
                continue;
            }

            boolean isMatch = ComponentReader.getType(child).equals(type)
                && (condition == null || getConditions(child).contains(condition));
            found += (isMatch ? 1 : 0) + count(child, type, condition);

            if (found > 1) {
                return found;
            }
        }

        return found;
    }

    // Writes the way from the control to one of its items.
    private static String getItem(Item item) {
        if (item instanceof TreeItem) {
            return ((TreeItem) item).getLocator();
        }

        if (item instanceof TableItems.Cell) {
            return ((TableItems.Cell) item).getLocator();
        }

        String text = item.getText();
        boolean isUnique = isUsable(text)
            && Items.getItems(item.owner).stream().filter(i -> text.equals(i.getText())).count() == 1;

        return "/" + item.getType() + (isUnique
            ? "[@text=" + quote(text) + "]"
            : "[@index='" + item.getIndex() + "']");
    }

    /** Tells whether a text can stand in a locator. */
    static boolean isUsable(String text) {
        Map<String, String> attributes = new LinkedHashMap<>();
        put(attributes, "text", text);

        return !attributes.isEmpty();
    }

    /** Writes a text as an XPath string. XPath doubles the quote that surrounds the text. */
    static String quote(String text) {
        return text.indexOf('\'') < 0
            ? "'" + text + "'"
            : "\"" + text.replace("\"", "\"\"") + "\"";
    }
}
