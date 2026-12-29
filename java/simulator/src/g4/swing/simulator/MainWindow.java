package g4.swing.simulator;

import java.awt.BorderLayout;
import java.awt.CardLayout;
import java.awt.Dimension;
import java.awt.FlowLayout;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import javax.swing.BorderFactory;
import javax.swing.JComponent;
import javax.swing.JFrame;
import javax.swing.JLabel;
import javax.swing.JMenu;
import javax.swing.JMenuBar;
import javax.swing.JMenuItem;
import javax.swing.JOptionPane;
import javax.swing.JPanel;
import javax.swing.JTree;
import javax.swing.KeyStroke;
import javax.swing.event.MenuEvent;
import javax.swing.event.MenuListener;
import javax.swing.tree.DefaultMutableTreeNode;
import javax.swing.tree.DefaultTreeCellRenderer;

/**
 * The window of the simulator: the menu, the list of screens, the current screen and the status line.
 */
final class MainWindow {
    /** The names of the screens, as {@code --screen} and the navigation use them. */
    static final List<String> SCREENS = Collections.unmodifiableList(Arrays.asList(
        "logon", "start", "form", "tables", "trees", "tabs", "lists", "menus", "frames", "dialogs", "mouse",
        "challenge"));

    private final JFrame frame;
    private final CardLayout cards = new CardLayout();
    private final JPanel content = Layouts.name("content", new JPanel(cards));
    private final JLabel status = Layouts.name("status", new JLabel("Ready"));
    private final JPanel navigation = new JPanel(new BorderLayout());
    private final JMenuBar menuBar = Layouts.name("menuBar", new JMenuBar());

    MainWindow(String title, boolean isOffscreen) {
        frame = new JFrame(title);
        frame.setDefaultCloseOperation(JFrame.EXIT_ON_CLOSE);
        frame.setSize(1120, 760);
        frame.setMinimumSize(new Dimension(800, 560));

        if (isOffscreen) {
            // Keeps the windows of a test away from the person at this computer.
            frame.setAutoRequestFocus(false);
            frame.setLocation(-4000, -4000);
        } else {
            frame.setLocationRelativeTo(null);
        }
    }

    JFrame getFrame() {
        return frame;
    }

    /** Shows what the application noticed, which is what a test compares. */
    void report(String text) {
        status.setText(text);
    }

    void open(String screen) {
        status.setBorder(BorderFactory.createEmptyBorder(8, 24, 8, 24));
        buildMenus();
        frame.setJMenuBar(menuBar);
        buildNavigation();
        frame.add(navigation, BorderLayout.WEST);
        frame.add(content, BorderLayout.CENTER);
        frame.add(status, BorderLayout.SOUTH);
        show(screen);
        frame.setVisible(true);
    }

    /** Builds the screen again, so its data is the same on every visit. */
    void show(String screen) {
        content.removeAll();
        content.add(newScreen(screen), screen);
        boolean isOpen = !screen.equals("logon");
        navigation.setVisible(isOpen);
        menuBar.setVisible(isOpen);
        cards.show(content, screen);
        content.revalidate();
        content.repaint();
    }

    // Creates the screen with a name.
    private JComponent newScreen(String screen) {
        switch (screen) {
            case "logon":
                return FormScreens.newLogon(this);
            case "form":
                return FormScreens.newForm(this);
            case "tables":
                return DataScreens.newTables(this);
            case "trees":
                return DataScreens.newTrees(this);
            case "lists":
                return DataScreens.newLists(this);
            case "tabs":
                return ContainerScreens.newTabs(this);
            case "frames":
                return ContainerScreens.newFrames(this);
            case "menus":
                return ContainerScreens.newMenus(this);
            case "dialogs":
                return DialogScreens.newDialogs(this);
            case "mouse":
                return DialogScreens.newMouse(this);
            case "challenge":
                return ChallengeScreen.create(this);
            default:
                return Layouts.screen("Start", "Choose a screen on the left.", Layouts.stack(
                    new JLabel("Every screen has fixed content and is reset when you open it again."),
                    new JLabel("The line at the bottom shows what the application noticed.")));
        }
    }

    // Fills the tree that opens the screens.
    private void buildNavigation() {
        DefaultMutableTreeNode root = new DefaultMutableTreeNode("Simulator");
        root.add(new DefaultMutableTreeNode("start"));
        root.add(new DefaultMutableTreeNode("form"));
        DefaultMutableTreeNode lab = new DefaultMutableTreeNode("Test lab");
        SCREENS.subList(3, SCREENS.size()).forEach(i -> lab.add(new DefaultMutableTreeNode(i)));
        root.add(lab);

        JTree tree = Layouts.name("navigation", new JTree(root));
        clearIcons(tree);
        tree.setRootVisible(false);
        tree.setShowsRootHandles(true);
        tree.expandRow(tree.getRowCount() - 1);
        tree.addTreeSelectionListener(e -> {
            Object node = tree.getLastSelectedPathComponent();

            if (node instanceof DefaultMutableTreeNode && ((DefaultMutableTreeNode) node).isLeaf()) {
                show(node.toString());
                report("Opened " + node);
            }
        });

        JLabel brand = new JLabel("G4 Swing Simulator");
        brand.setFont(G4Theme.getStrongFont(15f));
        JPanel top = new JPanel(new FlowLayout(FlowLayout.LEFT, 16, 14));
        top.add(brand);
        navigation.add(top, BorderLayout.NORTH);
        navigation.add(Layouts.scroll("navigationPane", tree, 210, 400), BorderLayout.CENTER);
    }

    /** The folder pictures of Metal are made for a light window. */
    static void clearIcons(JTree tree) {
        if (tree.getCellRenderer() instanceof DefaultTreeCellRenderer) {
            DefaultTreeCellRenderer renderer = (DefaultTreeCellRenderer) tree.getCellRenderer();
            renderer.setLeafIcon(null);
            renderer.setOpenIcon(null);
            renderer.setClosedIcon(null);
        }
    }

    // Fills the menu bar, with a nested menu, a late one and a disabled item.
    private void buildMenus() {
        JMenu file = new JMenu("File");
        JMenuItem save = newItem("Save");
        save.setAccelerator(KeyStroke.getKeyStroke("control S"));
        file.add(save);
        JMenu export = new JMenu("Export");
        export.add(newItem("PDF"));
        export.add(newItem("CSV"));
        file.add(export);
        JMenuItem locked = newItem("Locked");
        locked.setEnabled(false);
        file.add(locked);
        file.addSeparator();
        JMenuItem exit = new JMenuItem("Exit");
        exit.addActionListener(e -> System.exit(0));
        file.add(exit);

        // Filled when it opens, as many applications do for recent files.
        JMenu recent = new JMenu("Recent");
        recent.addMenuListener(new MenuListener() {
            @Override
            public void menuSelected(MenuEvent e) {
                recent.removeAll();
                recent.add(newItem("Order 1001"));
                recent.add(newItem("Order 1002"));
            }

            @Override
            public void menuDeselected(MenuEvent e) {
                // The entries stay until the menu opens again.
            }

            @Override
            public void menuCanceled(MenuEvent e) {
                // The entries stay until the menu opens again.
            }
        });

        JMenu help = new JMenu("Help");
        JMenuItem about = new JMenuItem("About");
        about.addActionListener(e -> {
            JOptionPane.showMessageDialog(frame, "A test application for the Swing driver.", "About",
                JOptionPane.PLAIN_MESSAGE);
            report("About closed");
        });
        help.add(about);

        menuBar.add(file);
        menuBar.add(recent);
        menuBar.add(help);
    }

    // Creates an item that reports its choice.
    private JMenuItem newItem(String text) {
        JMenuItem item = new JMenuItem(text);
        item.addActionListener(e -> report("Menu " + text));

        return item;
    }
}
