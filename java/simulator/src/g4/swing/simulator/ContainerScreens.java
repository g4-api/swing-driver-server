package g4.swing.simulator;

import java.awt.Dimension;
import java.awt.FlowLayout;
import javax.swing.BorderFactory;
import javax.swing.JComponent;
import javax.swing.JDesktopPane;
import javax.swing.JInternalFrame;
import javax.swing.JLabel;
import javax.swing.JMenu;
import javax.swing.JMenuItem;
import javax.swing.JPanel;
import javax.swing.JPopupMenu;
import javax.swing.JTabbedPane;
import javax.swing.JTextField;

/**
 * The screens with controls that hold other controls: tabs, internal frames and context menus.
 */
final class ContainerScreens {
    // Holds only static members, so nobody creates one.
    private ContainerScreens() {
    }

    // Creates tabs inside tabs, and one that is disabled.
    static JComponent newTabs(MainWindow window) {
        JTabbedPane inner = Layouts.name("innerTabs", new JTabbedPane());
        inner.addTab("Street", newPage("street", "Main street"));
        inner.addTab("City", newPage("addressCity", "Berlin"));

        JTabbedPane tabs = Layouts.name("mainTabs", new JTabbedPane());
        tabs.addTab("General", newPage("note", "General note"));
        tabs.addTab("Address", inner);
        tabs.addTab("Locked", newPage("lockedNote", "Locked note"));
        tabs.setEnabledAt(2, false);

        // Metal draws the text of a disabled tab too dark for this theme.
        JLabel locked = new JLabel("Locked");
        locked.setForeground(G4Theme.TEXT_DISABLED);
        tabs.setTabComponentAt(2, locked);

        // The field has the same name on two tabs. Only the one on the open tab can be found.
        tabs.addTab("History", newPage("note", "History note"));
        tabs.addChangeListener(e -> window.report("Tab " + tabs.getTitleAt(tabs.getSelectedIndex())));
        tabs.setPreferredSize(new Dimension(720, 300));

        return Layouts.screen("Tabs", "Nested tabs, a disabled tab and a name that repeats.", Layouts.stack(tabs));
    }

    // Creates a page with one field.
    private static JPanel newPage(String name, String text) {
        JPanel page = new JPanel(new FlowLayout(FlowLayout.LEFT, 16, 16));
        page.add(Layouts.name(name, new JTextField(text, 20)));

        return page;
    }

    // Creates two internal frames with the same content.
    static JComponent newFrames(MainWindow window) {
        JDesktopPane desktop = Layouts.name("desktop", new JDesktopPane());
        desktop.setPreferredSize(new Dimension(760, 420));

        for (int i = 1; i <= 2; i++) {
            String title = "Document " + i;
            JInternalFrame frame = Layouts.name("document" + i, new JInternalFrame(title, true, true, true, true));
            JPanel page = new JPanel(new FlowLayout(FlowLayout.LEFT, 12, 12));
            page.add(Layouts.name("text" + i, new JTextField("Text " + i, 14)));
            page.add(Layouts.button("print" + i, "Print", e -> window.report("Printed " + title)));
            frame.add(page);
            frame.setBounds(30 * i, 30 * i, 360, 180);
            frame.addInternalFrameListener(new javax.swing.event.InternalFrameAdapter() {
                @Override
                public void internalFrameClosed(javax.swing.event.InternalFrameEvent e) {
                    window.report("Closed " + title);
                }
            });
            desktop.add(frame);
            frame.setVisible(true);
        }

        return Layouts.screen("Internal frames", "Two documents inside one window.", Layouts.stack(desktop));
    }

    // Creates the area with the context menu.
    static JComponent newMenus(MainWindow window) {
        JPopupMenu menu = Layouts.name("contextMenu", new JPopupMenu());

        for (String text : new String[] {"Copy", "Paste"}) {
            menu.add(newItem(window, text));
        }
        JMenu more = new JMenu("More");
        more.add(newItem(window, "Rename"));
        menu.add(more);

        JLabel area = Layouts.name("contextArea", new JLabel("Right-click here", JLabel.CENTER));
        area.setPreferredSize(new Dimension(360, 160));
        area.setBorder(BorderFactory.createLineBorder(G4Theme.BORDER));
        area.setComponentPopupMenu(menu);

        return Layouts.screen("Menus", "A context menu. The menu bar has nested, locked and late entries.",
            Layouts.stack(area));
    }

    // Creates an item that reports its choice.
    private static JMenuItem newItem(MainWindow window, String text) {
        JMenuItem item = new JMenuItem(text);
        item.addActionListener(e -> window.report("Context " + text));

        return item;
    }
}
