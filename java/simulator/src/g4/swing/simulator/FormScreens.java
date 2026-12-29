package g4.swing.simulator;

import java.awt.GridBagLayout;
import javax.swing.ButtonGroup;
import javax.swing.JButton;
import javax.swing.JCheckBox;
import javax.swing.JComboBox;
import javax.swing.JComponent;
import javax.swing.JLabel;
import javax.swing.JPanel;
import javax.swing.JPasswordField;
import javax.swing.JProgressBar;
import javax.swing.JRadioButton;
import javax.swing.JSlider;
import javax.swing.JSpinner;
import javax.swing.JTextArea;
import javax.swing.JTextField;
import javax.swing.JToggleButton;
import javax.swing.SpinnerNumberModel;

/**
 * The logon and the form with one control of every simple kind.
 */
final class FormScreens {
    // Holds only static members, so nobody creates one.
    private FormScreens() {
    }

    // Creates the logon, which the Enter key also sends.
    static JComponent newLogon(MainWindow window) {
        JTextField user = Layouts.name("user", new JTextField(20));
        JPasswordField password = Layouts.name("password", new JPasswordField(20));
        JPanel fields = new JPanel(new GridBagLayout());
        Layouts.field(fields, 0, "User", user);
        Layouts.field(fields, 1, "Password", password);

        JButton logon = Layouts.button("logon", "Log on", e -> {
            boolean isComplete = !user.getText().isEmpty() && password.getPassword().length > 0;
            password.setText("");

            if (isComplete) {
                window.show("start");
                window.report("Welcome " + user.getText());
            } else {
                window.report("Enter a user and a password");
            }
        });
        password.addActionListener(e -> logon.doClick());

        return Layouts.screen("Log on", "Any user and password will do. Nothing is stored.",
            Layouts.stack(fields, logon));
    }

    // Creates the form with one control of every kind.
    static JComponent newForm(MainWindow window) {
        JTextField order = Layouts.name("order", new JTextField("1001", 18));
        JTextArea notes = Layouts.name("notes", new JTextArea("First line\nSecond line", 3, 26));
        JTextField locked = Layouts.name("locked", new JTextField("Read only", 18));
        locked.setEditable(false);
        JTextField disabled = Layouts.name("disabled", new JTextField("Disabled", 18));
        disabled.setEnabled(false);

        JCheckBox express = Layouts.name("express", new JCheckBox("Express"));
        express.addActionListener(e -> window.report("Express " + express.isSelected()));
        JToggleButton pin = Layouts.name("pin", new JToggleButton("Pin"));
        pin.addActionListener(e -> window.report("Pin " + pin.isSelected()));
        JRadioButton economy = Layouts.name("economy", new JRadioButton("Economy", true));
        JRadioButton business = Layouts.name("business", new JRadioButton("Business"));
        ButtonGroup group = new ButtonGroup();
        group.add(economy);
        group.add(business);

        JComboBox<String> country = Layouts.name("country",
            new JComboBox<>(new String[] {"Austria", "France", "Germany", "Israel", "Japan"}));
        country.addActionListener(e -> window.report("Country " + country.getSelectedItem()));
        JComboBox<String> city = Layouts.name("city", new JComboBox<>(new String[] {"Berlin", "Paris", "Vienna"}));
        city.setEditable(true);
        JSpinner quantity = Layouts.name("quantity", new JSpinner(new SpinnerNumberModel(1, 0, 99, 1)));
        JSlider priority = Layouts.name("priority", new JSlider(0, 100, 20));
        priority.addChangeListener(e -> window.report("Priority " + priority.getValue()));
        JProgressBar progress = Layouts.name("progress", new JProgressBar());
        progress.setValue(40);

        JPanel fields = new JPanel(new GridBagLayout());
        Layouts.field(fields, 0, "Order", order);
        Layouts.field(fields, 1, "Notes", Layouts.scroll("notesPane", notes, 320, 72));
        Layouts.field(fields, 2, "Locked", locked);
        Layouts.field(fields, 3, "Disabled", disabled);
        Layouts.field(fields, 4, "Country", country);
        Layouts.field(fields, 5, "City", city);
        Layouts.field(fields, 6, "Quantity", quantity);
        Layouts.field(fields, 7, "Priority", priority);
        Layouts.field(fields, 8, "Progress", progress);
        Layouts.field(fields, 9, "Options", Layouts.row(express, pin, economy, business));

        JButton save = Layouts.button("save", "Save",
            e -> window.report("Saved " + order.getText() + ", " + city.getEditor().getItem() + ", "
                + quantity.getValue()));
        save.setToolTipText("Saves the order");

        // The failure of a listener belongs to the application and must not disturb the driver.
        JButton fail = Layouts.button("fail", "Fail", e -> {
            window.report("Failed");
            throw new IllegalStateException("The simulator failed on purpose.");
        });

        return Layouts.screen("Form", "Fields of every simple kind.",
            Layouts.stack(fields, Layouts.row(save, fail, new JLabel())));
    }
}
