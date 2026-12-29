package g4.swing.simulator;

import java.awt.Component;
import java.util.regex.Pattern;
import javax.swing.DefaultCellEditor;
import javax.swing.DefaultListCellRenderer;
import javax.swing.DefaultListModel;
import javax.swing.JComboBox;
import javax.swing.JComponent;
import javax.swing.JLabel;
import javax.swing.JList;
import javax.swing.JTable;
import javax.swing.JTextField;
import javax.swing.JTree;
import javax.swing.RowFilter;
import javax.swing.Timer;
import javax.swing.event.TreeExpansionEvent;
import javax.swing.event.TreeWillExpandListener;
import javax.swing.table.AbstractTableModel;
import javax.swing.table.DefaultTableModel;
import javax.swing.table.TableRowSorter;
import javax.swing.tree.DefaultMutableTreeNode;
import javax.swing.tree.DefaultTreeModel;

/**
 * The screens with controls that paint their items: tables, trees and lists.
 */
final class DataScreens {
    /** The time a folder of the lazy tree needs, which is long enough for a driver that does not wait to fail. */
    private static final int LOAD_TIME = 600;

    private static final int ROW_HEIGHT = 26;

    private static final String[] COUNTRIES = {"Austria", "France", "Germany", "Israel", "Japan"};

    // Holds only static members, so nobody creates one.
    private DataScreens() {
    }

    // Creates a table that can be edited and one with 100,000 rows.
    static JComponent newTables(MainWindow window) {
        DefaultTableModel model = new DefaultTableModel(new String[] {"Order", "Country", "Quantity", "Paid"}, 0) {
            private static final long serialVersionUID = 1L;

            @Override
            public Class<?> getColumnClass(int column) {
                return column == 2 ? Integer.class : column == 3 ? Boolean.class : String.class;
            }

            @Override
            public boolean isCellEditable(int row, int column) {
                return column > 0;
            }
        };

        for (int i = 0; i < 60; i++) {
            model.addRow(new Object[] {String.valueOf(1001 + i), COUNTRIES[i % 5], (i * 7) % 50, i % 2 == 0});
        }

        JTable orders = Layouts.name("orders", new JTable(model));
        TableRowSorter<DefaultTableModel> sorter = new TableRowSorter<>(model);
        orders.setRowSorter(sorter);
        orders.setRowHeight(ROW_HEIGHT);
        orders.getColumnModel().getColumn(1).setCellEditor(new DefaultCellEditor(new JComboBox<>(COUNTRIES)));
        orders.getSelectionModel().addListSelectionListener(e -> {
            if (!e.getValueIsAdjusting() && orders.getSelectedRow() >= 0) {
                window.report("Selected " + orders.getValueAt(orders.getSelectedRow(), 0) + ", "
                    + orders.getSelectedRowCount() + " rows");
            }
        });

        JTextField filter = Layouts.name("filter", new JTextField(16));
        JLabel label = new JLabel("Country");
        label.setLabelFor(filter);

        // Far more cells than a driver may read for one search.
        JTable large = Layouts.name("large", new JTable(new AbstractTableModel() {
            private static final long serialVersionUID = 1L;

            @Override
            public int getRowCount() {
                return 100000;
            }

            @Override
            public int getColumnCount() {
                return 6;
            }

            @Override
            public Object getValueAt(int row, int column) {
                return row + "-" + column;
            }
        }));

        large.setRowHeight(ROW_HEIGHT);

        return Layouts.screen("Tables", "A table to sort, filter and edit, and one with 100,000 rows.", Layouts.stack(
            Layouts.row(label, filter, Layouts.button("applyFilter", "Filter", e -> sorter.setRowFilter(
                RowFilter.regexFilter("^" + Pattern.quote(filter.getText()), 1)))),
            Layouts.scroll("ordersPane", orders, 760, 230),
            Layouts.scroll("largePane", large, 760, 190)));
    }

    // Creates a normal tree and one whose folders load late.
    static JComponent newTrees(MainWindow window) {
        DefaultMutableTreeNode root = new DefaultMutableTreeNode("Company");

        for (String name : new String[] {"Sales", "Finance"}) {
            DefaultMutableTreeNode folder = new DefaultMutableTreeNode(name);
            folder.add(new DefaultMutableTreeNode(name + " report"));
            folder.add(new DefaultMutableTreeNode(name + " plan"));
            root.add(folder);
        }
        JTree plain = Layouts.name("plain", new JTree(root));
        MainWindow.clearIcons(plain);
        plain.addTreeSelectionListener(e -> window.report("Node " + e.getPath().getLastPathComponent()));

        DefaultMutableTreeNode server = new DefaultMutableTreeNode("Server");

        for (int i = 1; i <= 3; i++) {
            DefaultMutableTreeNode folder = new DefaultMutableTreeNode("Folder " + i);
            folder.add(new DefaultMutableTreeNode("Loading..."));
            server.add(folder);
        }
        DefaultTreeModel model = new DefaultTreeModel(server);
        JTree lazy = Layouts.name("lazy", new JTree(model));
        MainWindow.clearIcons(lazy);
        lazy.setRootVisible(false);
        lazy.setShowsRootHandles(true);
        lazy.addTreeSelectionListener(e -> window.report("Node " + e.getPath().getLastPathComponent()));
        lazy.addTreeWillExpandListener(new TreeWillExpandListener() {
            @Override
            public void treeWillExpand(TreeExpansionEvent event) {
                load(model, (DefaultMutableTreeNode) event.getPath().getLastPathComponent());
            }

            @Override
            public void treeWillCollapse(TreeExpansionEvent event) {
                // The files stay loaded.
            }
        });

        return Layouts.screen("Trees", "A plain tree, and one that loads its files after a folder opens.", Layouts.row(
            Layouts.scroll("plainPane", plain, 300, 360), Layouts.scroll("lazyPane", lazy, 300, 360)));
    }

    // Replaces the placeholder of a folder after a delay, as a slow server does.
    private static void load(DefaultTreeModel model, DefaultMutableTreeNode folder) {
        if (folder.getChildCount() != 1 || !folder.getFirstChild().toString().equals("Loading...")) {
            return;
        }

        Timer timer = new Timer(LOAD_TIME, e -> {
            folder.removeAllChildren();

            for (int i = 1; i <= 4; i++) {
                folder.add(new DefaultMutableTreeNode("File " + i));
            }
            model.nodeStructureChanged(folder);
        });
        timer.setRepeats(false);
        timer.start();
    }

    // Creates a list, a very long one and a combo box.
    static JComponent newLists(MainWindow window) {
        DefaultListModel<Integer> products = new DefaultListModel<>();

        for (int i = 1; i <= 50; i++) {
            products.addElement(i);
        }
        JList<Integer> list = Layouts.name("products", new JList<>(products));

        // The text on the screen is not the value, so a driver has to read what the user sees.
        list.setCellRenderer(new DefaultListCellRenderer() {
            private static final long serialVersionUID = 1L;

            @Override
            public Component getListCellRendererComponent(
                JList<?> owner, Object value, int index, boolean isSelected, boolean hasFocus) {
                return super.getListCellRendererComponent(owner, "Product " + value, index, isSelected, hasFocus);
            }
        });
        list.addListSelectionListener(e -> {
            if (!e.getValueIsAdjusting()) {
                window.report("Products " + list.getSelectedValuesList());
            }
        });

        DefaultListModel<String> entries = new DefaultListModel<>();

        for (int i = 0; i < 5000; i++) {
            entries.addElement("Entry " + i);
        }
        JList<String> large = Layouts.name("entries", new JList<>(entries));
        large.addListSelectionListener(e -> {
            if (!e.getValueIsAdjusting()) {
                window.report("Entries " + large.getSelectedValuesList());
            }
        });

        return Layouts.screen("Lists", "A list with its own texts, and one with 5,000 entries.", Layouts.row(
            Layouts.scroll("productsPane", list, 300, 360), Layouts.scroll("entriesPane", large, 300, 360)));
    }
}
