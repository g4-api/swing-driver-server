package g4.swing.engine;

import java.awt.Component;
import java.awt.Point;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Map;
import javax.swing.AbstractButton;
import javax.swing.JComboBox;
import javax.swing.JList;
import javax.swing.JTabbedPane;
import javax.swing.JTable;
import javax.swing.JTree;
import javax.swing.table.JTableHeader;

/**
 * Finds the painted items of a control. Runs on the event dispatch thread only.
 */
final class Items {
    /** Stands between the reference of a control and the key of its item. */
    static final char SEPARATOR = '~';

    /** A control with more items reports only the visible ones, so a large table does not slow down every search. */
    static final int MAXIMUM_ITEMS = 1000;

    // Holds only static members, so nobody creates one.
    private Items() {
    }

    /** Tells whether the control paints items. */
    static boolean isOwner(Component component) {
        return component instanceof JTable || component instanceof JTableHeader || component instanceof JTree
            || component instanceof JList || component instanceof JComboBox || component instanceof JTabbedPane;
    }

    /** The items directly below a control. */
    static List<? extends Item> getItems(Component owner) {
        if (owner instanceof JTable) {
            return TableItems.getRows((JTable) owner);
        }

        if (owner instanceof JTableHeader) {
            return TableItems.getColumns((JTableHeader) owner);
        }

        if (owner instanceof JTree) {
            return TreeItem.getRoots((JTree) owner);
        }

        if (owner instanceof JList || owner instanceof JComboBox || owner instanceof JTabbedPane) {
            return ListItem.getItems(owner);
        }

        return Collections.emptyList();
    }

    /** Adds the number of items to the description of a control. */
    static void describe(Component owner, Map<String, Object> node) {
        if (owner instanceof JTable) {
            JTable table = (JTable) owner;
            node.put("rowCount", table.getRowCount());
            node.put("columnCount", table.getColumnCount());
            node.put("partial", TableItems.isPartial(table));
        } else if (owner instanceof JTree) {
            node.put("rowCount", ((JTree) owner).getRowCount());
            node.put("partial", TreeItem.isPartial((JTree) owner));
        } else if (owner instanceof JList || owner instanceof JComboBox || owner instanceof JTabbedPane) {
            node.put("itemCount", ListItem.getCount(owner));
            node.put("partial", ListItem.getCount(owner) > MAXIMUM_ITEMS);
        }
    }

    /** Returns the item a reference names, or null when it names a control. */
    static Item resolve(Component owner, String reference) {
        int start = reference.indexOf(SEPARATOR);

        if (start < 0) {
            return null;
        }

        // The first part names the kind of the item, and the others are its positions.
        String[] parts = reference.substring(start + 1).split("\\.");
        List<Integer> positions = new ArrayList<>();
        Item item = null;

        try {
            for (int i = 1; i < parts.length; i++) {
                positions.add(Integer.valueOf(parts[i]));
            }
        } catch (NumberFormatException e) {
            throw newStaleException(reference);
        }

        // Look the item up again every time, because the data can change between two requests.
        if (owner instanceof JTable) {
            item = TableItems.resolve((JTable) owner, positions);
        } else if (owner instanceof JTableHeader) {
            item = TableItems.resolve((JTableHeader) owner, positions);
        } else if (owner instanceof JTree) {
            item = TreeItem.resolve((JTree) owner, positions);
        } else if (positions.size() == 1 && positions.get(0) >= 0 && positions.get(0) < ListItem.getCount(owner)) {
            item = new ListItem(owner, positions.get(0));
        }

        if (item == null) {
            throw newStaleException(reference);
        }

        return item;
    }

    /** The item at a place inside a control, or null when there is none. */
    static Item getItemAt(Component owner, Point point) {
        if (owner instanceof JTable) {
            return TableItems.getCellAt((JTable) owner, point);
        }

        if (owner instanceof JTableHeader) {
            int column = ((JTableHeader) owner).columnAtPoint(point);

            return column < 0 ? null : new TableItems.Column((JTableHeader) owner, column);
        }

        if (owner instanceof JTree) {
            return TreeItem.getNodeAt((JTree) owner, point);
        }

        return ListItem.getItemAt(owner, point);
    }

    /**
     * The text a renderer shows for a value. A renderer that shows no text, such as a check box, gives the value.
     */
    static String getText(Component renderer, Object value) {
        // A renderer that hides its text hides the value as well.
        if (ComponentReader.isSecret(renderer)) {
            return null;
        }

        String text = ComponentReader.getText(renderer);
        boolean isMissing = text == null || text.isEmpty() && renderer instanceof AbstractButton;

        return isMissing ? value == null ? "" : value.toString() : text;
    }

    // Tells the client to search again.
    private static EngineException newStaleException(String reference) {
        return new EngineException(EngineException.STALE, "The item '" + reference + "' no longer exists.");
    }
}
