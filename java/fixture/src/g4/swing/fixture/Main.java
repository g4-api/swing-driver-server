package g4.swing.fixture;

import java.awt.FlowLayout;
import java.awt.Rectangle;
import java.awt.event.KeyAdapter;
import java.awt.event.KeyEvent;
import java.awt.event.MouseEvent;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.lang.ref.WeakReference;
import java.nio.charset.StandardCharsets;
import java.util.concurrent.Semaphore;
import javax.swing.DefaultCellEditor;
import javax.swing.JButton;
import javax.swing.JDialog;
import javax.swing.JFrame;
import javax.swing.JLabel;
import javax.swing.JPasswordField;
import javax.swing.JTable;
import javax.swing.JTextField;
import javax.swing.SwingUtilities;

/**
 * Small application for the tests of the agent. It opens outside the screen and ends by itself, so a test that fails
 * leaves nothing behind.
 */
public final class Main {
    /** Holds the event thread from the "busy" command until the "free" command. */
    private static final Semaphore RELEASE = new Semaphore(0);

    /** The control that the "remove" command takes off the screen. */
    private static JButton temporary;

    /** The control after it was taken off the screen. */
    private static WeakReference<JButton> removed;

    // Holds only static members, so nobody creates one.
    private Main() {
    }

    // Opens the window and then obeys the commands that the test writes to the input.
    public static void main(String[] arguments) throws Exception {
        String title = arguments.length > 0 ? arguments[0] : "Fixture";
        SwingUtilities.invokeAndWait(() -> temporary = show(title));
        System.out.println("fixture started");

        // End also when no test closes the application.
        Thread watchdog = new Thread(() -> {
            try {
                Thread.sleep(60000);
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
            }
            System.exit(0);
        });
        watchdog.setDaemon(true);
        watchdog.start();

        BufferedReader reader = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.UTF_8));

        for (String line = reader.readLine(); line != null; line = reader.readLine()) {
            String command = line;
            // The event thread cannot read this command itself, because it is the one that waits for it.
            if (command.equals("free")) {
                RELEASE.release();
            }
            SwingUtilities.invokeLater(() -> run(command));
        }
    }

    /** Runs one command of a test. Every command answers with a line, so the test knows when it is done. */
    private static void run(String command) {
        if (command.equals("remove")) {
            temporary.getParent().remove(temporary);
            removed = new WeakReference<>(temporary);
            temporary = null;
        } else if (command.equals("collect")) {
            // Tells whether anything, such as the agent, still holds the control that was removed.
            for (int i = 0; i < 20 && removed.get() != null; i++) {
                System.gc();
            }
            System.out.println(removed.get() == null ? "done collected" : "done alive");

            return;
        } else if (command.equals("busy")) {
            // Answer first: the test needs to know that the event thread is about to be blocked.
            System.out.println("done busy");
            RELEASE.acquireUninterruptibly();

            return;
        } else if (command.equals("passwords")) {
            editPasswords();
        }

        System.out.println("done " + command);
    }

    // Clicks two cells and writes a password into each. The first cell shows its text, and the second one hides it.
    private static void editPasswords() {
        JTable table = new JTable(new Object[][] {{"anna", "old", "old"}}, new Object[] {"User", "Shown", "Hidden"});
        table.setName("accounts");
        table.setSize(300, 20);
        table.getColumnModel().getColumn(2).setCellRenderer((owner, value, isSelected, hasFocus, row, column) ->
            new JPasswordField(String.valueOf(value)));
        temporary.getParent().add(table);

        for (int column = 1; column < 3; column++) {
            table.getColumnModel().getColumn(column).setCellEditor(new DefaultCellEditor(new JPasswordField()));
            Rectangle bounds = table.getCellRect(0, column, false);

            for (int id : new int[] {MouseEvent.MOUSE_PRESSED, MouseEvent.MOUSE_RELEASED}) {
                table.dispatchEvent(new MouseEvent(table, id, System.currentTimeMillis(), 0, bounds.x + 5,
                    bounds.y + 5, 1, false, MouseEvent.BUTTON1));
            }

            table.changeSelection(0, column, false, false);
            table.editCellAt(0, column);
            ((JPasswordField) table.getEditorComponent()).setText("do-not-read");
            table.getCellEditor().stopCellEditing();
        }
    }

    // Creates the window with the controls that the tests use.
    private static JButton show(String title) {
        JFrame frame = new JFrame(title);
        frame.setAutoRequestFocus(false);
        frame.setDefaultCloseOperation(JFrame.EXIT_ON_CLOSE);
        frame.setLayout(new FlowLayout());

        JLabel label = new JLabel("Order");
        JTextField field = new JTextField("42 \u05D0 \"quoted\" \uD83D\uDE00", 12);
        field.setName("order");
        label.setLabelFor(field);

        JPasswordField password = new JPasswordField("do-not-read", 12);
        password.setName("password");

        JButton save = new JButton("Save");
        save.setToolTipText("Saves the order");

        // A hidden control must not show up in the tree, and an anonymous class must be reported as a JButton.
        JLabel hidden = new JLabel("Hidden");
        hidden.setVisible(false);
        JButton anonymous = new JButton("Temporary") {
            private static final long serialVersionUID = 1L;
        };
        anonymous.setName("temporary");

        // Shows what the controls received, so a test sees the effect and not only the call.
        JLabel status = new JLabel("Ready");
        status.setName("status");
        int[] pressed = new int[1];
        field.addKeyListener(new KeyAdapter() {
            @Override
            public void keyPressed(KeyEvent e) {
                pressed[0]++;
            }
        });
        save.addActionListener(e -> status.setText("Saved " + field.getText() + " after " + pressed[0] + " keys"));

        JButton disabled = new JButton("Disabled");
        disabled.setEnabled(false);
        JButton open = new JButton("Open");
        open.addActionListener(e -> {
            JDialog dialog = new JDialog(frame, "Question", true);
            JButton close = new JButton("Close");
            close.addActionListener(event -> dialog.dispose());
            dialog.add(close);
            dialog.setBounds(-3000, -3000, 240, 120);
            dialog.setVisible(true);
            status.setText("Closed");
        });

        frame.add(status);
        frame.add(disabled);
        frame.add(open);
        frame.add(label);
        frame.add(field);
        frame.add(password);
        frame.add(save);
        frame.add(hidden);
        frame.add(anonymous);
        frame.setBounds(-4000, -4000, 480, 200);
        frame.setVisible(true);

        return anonymous;
    }
}
