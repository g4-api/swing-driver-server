package g4.swing.engine;

import java.awt.Component;
import java.io.File;
import java.util.List;
import java.util.Map;
import javax.swing.JComboBox;
import javax.swing.JFileChooser;
import javax.swing.JList;
import javax.swing.JTabbedPane;
import javax.swing.JTable;
import javax.swing.JTree;

/**
 * Finds items by what the user knows about them, and operates the controls that have their own rules.
 */
final class ItemActions {
    private final ComponentRegistry registry;

    ItemActions(ComponentRegistry registry) {
        this.registry = registry;
    }

    /**
     * Finds a cell by its row and column, or a row when there is no column.
     *
     * @param row the position of the row in the order the user sees, or null to search
     * @param where the texts of the row by column, used without a row
     * @param column the position or the header of the column, or null
     */
    Map<String, Object> findCell(String reference, Long row, Map<String, Object> where, Object column, long timeout)
        throws Exception {
        JTable table = resolve(reference, JTable.class, "table");

        return EventThread.call(() -> {
            int rowIndex = row == null ? findRow(table, where) : row.intValue();

            if (rowIndex < 0 || rowIndex >= table.getRowCount()) {
                throw new EngineException(EngineException.NOT_FOUND, 
                    "The table has no row " + (row == null ? where : row)
                    + ". It shows " + table.getRowCount() + " rows.");
            }

            Item item = column == null
                ? new TableItems.Row(table, rowIndex)
                : new TableItems.Cell(table, rowIndex, getColumn(table, column));

            return new ComponentReader(registry).readItem(item);
        }, timeout);
    }

    /** Finds an entry of a list or a combo box, or a tab, by its text or its position. */
    Map<String, Object> findItem(String reference, Object key, long timeout) throws Exception {
        Component component = registry.resolve(reference);

        if (!(component instanceof JList || component instanceof JComboBox || component instanceof JTabbedPane)) {
            throw newTypeException("list, combo box or tabbed pane");
        }

        return EventThread.call(() -> {
            int count = ListItem.getCount(component);

            for (int i = 0; i < count; i++) {
                ListItem item = new ListItem(component, i);

                if (key instanceof Number ? ((Number) key).intValue() == i : key.equals(item.getText())) {
                    return new ComponentReader(registry).readItem(item);
                }
            }

            throw new EngineException(EngineException.NOT_FOUND,
                "The control has no item '" + key + "'. It has " + count + " items.");
        }, timeout);
    }

    /** Finds a node by the texts from the top of the tree. Opens the folders and waits for nodes that load late. */
    Map<String, Object> findNode(String reference, List<String> names, long wait, long timeout) throws Exception {
        JTree tree = resolve(reference, JTree.class, "tree");

        if (names.isEmpty()) {
            throw new EngineException(EngineException.INVALID, "The path of the node is empty.");
        }

        for (int i = 1; i <= names.size(); i++) {
            List<String> part = names.subList(0, i);
            Map<String, Object> node = Wait.until(() -> EventThread.call(() -> findNode(tree, part), timeout), wait);

            if (node == null) {
                throw new EngineException(EngineException.NOT_FOUND,
                    "The tree has no node '" + names.get(i - 1) + "' at position " + i + " of the path " + names + ".");
            }

            if (i == names.size()) {
                return node;
            }
        }

        throw new IllegalStateException();
    }

    /** Opens or closes a node, and waits until an open one has its children. */
    void setExpanded(String reference, boolean isExpanded, long wait, long timeout) throws Exception {
        Component component = registry.resolve(reference);
        EventThread.perform(() -> {
            ComponentTree.assertInteractable(component);
            resolveNode(component, reference).setExpanded(isExpanded);
        }, timeout);

        if (isExpanded) {
            // A folder can really be empty, so the end of the time is no failure.
            Wait.until(() -> EventThread.call(() -> {
                TreeItem node = resolveNode(component, reference);

                return node.isLeaf() || node.getChildCount() > 0 ? Boolean.TRUE : null;
            }, timeout), wait);
        }
    }

    /** Chooses files in a file chooser and confirms it. */
    void chooseFiles(String reference, List<String> paths, long timeout) throws Exception {
        JFileChooser chooser = resolve(reference, JFileChooser.class, "file chooser");

        File[] files = paths.stream().map(File::new).toArray(File[]::new);

        EventThread.call(() -> {
            ComponentTree.assertInteractable(chooser);
            assertAccepted(chooser, files);

            return null;
        }, timeout);

        // Choose and confirm in one event. Between two events the folder can finish loading, and the chooser then
        // replaces the files with the selection of its list, in another order.
        EventThread.post(() -> {
            if (chooser.isMultiSelectionEnabled()) {
                chooser.setSelectedFiles(files);
            } else {
                chooser.setSelectedFile(files[0]);
            }

            chooser.approveSelection();
        });
        EventThread.waitForEvents(timeout);
    }

    // Checks the files as the dialog does, because setting them directly skips its checks.
    private static void assertAccepted(JFileChooser chooser, File[] files) {
        if (files.length == 0 || files.length > 1 && !chooser.isMultiSelectionEnabled()) {
            throw new EngineException(EngineException.INVALID, "The file chooser takes one file, not " + files.length
                + ".");
        }

        for (File file : files) {
            if (!file.isAbsolute()) {
                throw new EngineException(EngineException.INVALID, "The path '" + file + "' is not absolute.");
            }

            if (chooser.getDialogType() == JFileChooser.OPEN_DIALOG && !file.exists()) {
                throw new EngineException(EngineException.INVALID, "The file '" + file + "' does not exist.");
            }

            if (file.isDirectory() ? !chooser.isDirectorySelectionEnabled() : !chooser.isFileSelectionEnabled()) {
                throw new EngineException(EngineException.INVALID, "The file chooser does not take '" + file
                    + "', because it is " + (file.isDirectory() ? "a folder." : "no folder."));
            }
        }
    }

    // Goes down the tree one name at a time. The caller asks again while a folder still loads.
    private Map<String, Object> findNode(JTree tree, List<String> names) {
        List<TreeItem> nodes = new java.util.ArrayList<>();
        TreeItem root = TreeItem.newRoot(tree);

        if (root != null && tree.isRootVisible()) {
            nodes.add(root);
        } else if (root != null) {
            root.setExpanded(true);
            nodes.addAll(root.getChildren());
        }

        TreeItem found = null;

        for (String name : names) {
            // Open a folder only to look inside it, so the node itself stays as it is.
            if (found != null) {
                found.setExpanded(true);
                nodes = found.getChildren();
            }

            found = nodes.stream().filter(i -> name.equals(i.getText())).findFirst().orElse(null);

            if (found == null) {
                return null;
            }
        }

        return new ComponentReader(registry).readItem(found);
    }

    // Compares the texts in the table itself, so a long table is searched without listing it.
    private static int findRow(JTable table, Map<String, Object> where) {
        int[] columns = where.keySet().stream().mapToInt(i -> getColumn(table, i)).toArray();
        Object[] texts = where.values().toArray();

        for (int row = 0; row < table.getRowCount(); row++) {
            boolean isMatch = true;

            for (int i = 0; i < columns.length && isMatch; i++) {
                isMatch = String.valueOf(texts[i]).equals(new TableItems.Cell(table, row, columns[i]).getText());
            }

            if (isMatch) {
                return row;
            }
        }

        return -1;
    }

    // Accepts the number or the title of a column.
    private static int getColumn(JTable table, Object column) {
        for (int i = 0; i < table.getColumnCount(); i++) {
            if (column instanceof Number
                ? ((Number) column).intValue() == i
                : column.equals(TableItems.getColumnText(table, i))) {
                return i;
            }
        }

        throw new EngineException(EngineException.NOT_FOUND, "The table has no column '" + column + "'.");
    }

    // Only the nodes of a tree can open and close.
    private static TreeItem resolveNode(Component component, String reference) {
        Item item = Items.resolve(component, reference);

        if (!(item instanceof TreeItem)) {
            throw newTypeException("node of a tree");
        }

        return (TreeItem) item;
    }

    // Finds a control and makes sure that it is of the needed type.
    private <T> T resolve(String reference, Class<T> type, String name) {
        Component component = registry.resolve(reference);

        if (!type.isInstance(component)) {
            throw newTypeException(name);
        }

        return type.cast(component);
    }

    // Names the needed type, so the caller sees which control to use.
    private static EngineException newTypeException(String name) {
        return new EngineException(EngineException.UNSUPPORTED, "The control is no " + name + ".");
    }
}
