package g4.swing.simulator;

import java.awt.BorderLayout;
import java.awt.Component;
import java.awt.Dimension;
import java.awt.GridBagConstraints;
import java.awt.GridBagLayout;
import java.awt.Insets;
import java.awt.event.ActionListener;
import javax.swing.BorderFactory;
import javax.swing.JButton;
import javax.swing.JComponent;
import javax.swing.JLabel;
import javax.swing.JPanel;
import javax.swing.JScrollPane;

/**
 * Builds the parts that every screen uses, so all of them look the same.
 */
final class Layouts {
    private static final int GAP = 12;

    // Holds only static members, so nobody creates one.
    private Layouts() {
    }

    /** Gives a control the name that a locator uses. */
    static <T extends Component> T name(String name, T component) {
        component.setName(name);

        return component;
    }

    // Creates a button with a name that a locator can use.
    static JButton button(String name, String text, ActionListener listener) {
        JButton button = name(name, new JButton(text));
        button.addActionListener(listener);

        return button;
    }

    // Puts a title and a hint above the content.
    static JPanel screen(String title, String hint, JComponent content) {
        JLabel heading = new JLabel(title);
        heading.setFont(G4Theme.getStrongFont(20f));
        JPanel top = new JPanel(new BorderLayout(0, 2));
        top.add(heading, BorderLayout.NORTH);
        top.add(new JLabel(hint), BorderLayout.SOUTH);

        JPanel panel = new JPanel(new BorderLayout(0, GAP + 4));
        panel.setBorder(BorderFactory.createEmptyBorder(20, 24, 16, 24));
        panel.add(top, BorderLayout.NORTH);
        panel.add(content, BorderLayout.CENTER);

        return panel;
    }

    // Puts controls beside each other.
    static JPanel row(Component... components) {
        JPanel panel = new JPanel(new GridBagLayout());
        GridBagConstraints place = new GridBagConstraints();

        for (Component component : components) {
            panel.add(component, place);
            place.insets = new Insets(0, GAP, 0, 0);
        }

        return panel;
    }

    /** Puts components below each other without stretching them. */
    static JPanel stack(Component... components) {
        JPanel panel = new JPanel(new GridBagLayout());
        GridBagConstraints place = new GridBagConstraints();
        place.gridx = 0;
        place.anchor = GridBagConstraints.NORTHWEST;
        place.weightx = 1;
        place.insets = new Insets(0, 0, GAP, 0);

        for (Component component : components) {
            panel.add(component, place);
        }

        place.weighty = 1;
        panel.add(new JLabel(), place);

        return panel;
    }

    // Puts scroll bars around a control.
    static JScrollPane scroll(String name, Component component, int width, int height) {
        JScrollPane pane = name(name, new JScrollPane(component));
        pane.setPreferredSize(new Dimension(width, height));

        // On a small screen the layout uses the minimum sizes, and the one of Swing hides the whole content.
        pane.setMinimumSize(new Dimension(width / 2, height / 2));
        pane.getVerticalScrollBar().setUnitIncrement(16);

        return pane;
    }

    /** Adds a label and its field. The label belongs to the field, as in a well-made application. */
    static void field(JPanel panel, int row, String text, JComponent component) {
        JLabel label = new JLabel(text);
        label.setLabelFor(component);
        GridBagConstraints place = new GridBagConstraints();
        place.gridy = row;
        place.gridx = 0;
        place.anchor = GridBagConstraints.WEST;
        place.insets = new Insets(0, 0, GAP - 2, 20);
        panel.add(label, place);
        place.gridx = 1;
        place.weightx = 1;
        panel.add(component, place);
    }
}
