package g4.swing.simulator;

import java.awt.Dimension;
import java.awt.FlowLayout;
import java.awt.event.MouseAdapter;
import java.awt.event.MouseEvent;
import java.awt.event.MouseWheelEvent;
import java.io.File;
import java.util.Arrays;
import java.util.stream.Collectors;
import javax.swing.BorderFactory;
import javax.swing.JButton;
import javax.swing.JComponent;
import javax.swing.JDialog;
import javax.swing.JFileChooser;
import javax.swing.JLabel;
import javax.swing.JOptionPane;
import javax.swing.JTextField;

/**
 * The screens for dialogs and for the mouse and keyboard.
 */
final class DialogScreens {
    // Holds only static members, so nobody creates one.
    private DialogScreens() {
    }

    // Creates the buttons that open the dialogs.
    static JComponent newDialogs(MainWindow window) {
        JButton message = Layouts.button("message", "Message", e -> {
            JOptionPane.showMessageDialog(window.getFrame(), "The order was saved.", "Message",
                JOptionPane.INFORMATION_MESSAGE);
            window.report("Message closed");
        });
        JButton confirm = Layouts.button("confirm", "Confirm", e -> {
            int answer = JOptionPane.showConfirmDialog(window.getFrame(), "Delete the order?", "Confirm",
                JOptionPane.YES_NO_OPTION);
            window.report(answer == JOptionPane.YES_OPTION ? "Deleted" : "Kept");
        });
        JButton input = Layouts.button("input", "Input", e -> window.report("Input "
            + JOptionPane.showInputDialog(window.getFrame(), "New name", "Input", JOptionPane.PLAIN_MESSAGE)));
        JButton modeless = Layouts.button("modeless", "Tools", e -> {
            JDialog dialog = new JDialog(window.getFrame(), "Tools", false);
            dialog.setLayout(new FlowLayout());
            dialog.add(Layouts.button("tool", "Use tool", event -> window.report("Tool used")));
            dialog.setSize(260, 120);
            dialog.setLocationRelativeTo(window.getFrame());
            dialog.setVisible(true);
        });
        JButton open = Layouts.button("openFile", "Open file", e -> {
            JFileChooser chooser = newChooser();
            window.report(chooser.showOpenDialog(window.getFrame()) == JFileChooser.APPROVE_OPTION
                ? "File " + chooser.getSelectedFile().getName()
                : "No file");
        });
        JButton openMany = Layouts.button("openFiles", "Open files", e -> {
            JFileChooser chooser = newChooser();
            chooser.setMultiSelectionEnabled(true);
            window.report(chooser.showOpenDialog(window.getFrame()) == JFileChooser.APPROVE_OPTION
                ? "Files " + Arrays.stream(chooser.getSelectedFiles()).map(File::getName).collect(Collectors.toList())
                : "No files");
        });

        return Layouts.screen("Dialogs", "Dialogs that block the window, one that does not, and a file chooser.",
            Layouts.stack(Layouts.row(message, confirm, input), Layouts.row(modeless, open, openMany)));
    }

    // Starts in the temporary folder, which every computer has.
    private static JFileChooser newChooser() {
        return Layouts.name("chooser", new JFileChooser(System.getProperty("java.io.tmpdir")));
    }

    // Creates the area that reports every mouse action.
    static JComponent newMouse(MainWindow window) {
        JLabel pad = Layouts.name("pad", new JLabel("Click, drag or scroll here", JLabel.CENTER));
        pad.setPreferredSize(new Dimension(520, 240));
        pad.setBorder(BorderFactory.createLineBorder(G4Theme.BORDER));
        MouseAdapter listener = new MouseAdapter() {
            private MouseEvent start;
            private boolean isDragged;

            @Override
            public void mousePressed(MouseEvent e) {
                start = e;
                isDragged = false;
            }

            @Override
            public void mouseDragged(MouseEvent e) {
                isDragged = true;
            }

            @Override
            public void mouseReleased(MouseEvent e) {
                if (isDragged) {
                    window.report("Dragged " + (e.getX() - start.getX()) + "," + (e.getY() - start.getY()));
                }
            }

            @Override
            public void mouseClicked(MouseEvent e) {
                window.report("Button " + e.getButton() + " clicks " + e.getClickCount()
                    + (e.isShiftDown() ? " with shift" : "") + (e.isControlDown() ? " with control" : ""));
            }

            @Override
            public void mouseWheelMoved(MouseWheelEvent e) {
                window.report("Wheel " + e.getWheelRotation());
            }
        };
        pad.addMouseListener(listener);
        pad.addMouseMotionListener(listener);
        pad.addMouseWheelListener(listener);

        return Layouts.screen("Mouse and keys", "Shows the buttons, the clicks, the distance of a drag and the wheel.",
            Layouts.stack(pad, Layouts.name("keys", new JTextField("abc def", 24))));
    }
}
