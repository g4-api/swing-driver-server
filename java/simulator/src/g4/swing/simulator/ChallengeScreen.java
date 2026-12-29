package g4.swing.simulator;

import java.awt.GridBagLayout;
import javax.swing.JButton;
import javax.swing.JComponent;
import javax.swing.JLabel;
import javax.swing.JOptionPane;
import javax.swing.JPanel;
import javax.swing.JTextField;
import javax.swing.Timer;

/**
 * The traps of real applications: things that come late, freeze, repeat, have no name or interrupt.
 */
final class ChallengeScreen {
    /** The time until the delayed button appears. */
    private static final int DELAY = 2000;

    /** The time the event thread is blocked. */
    private static final int BUSY_TIME = 1500;

    // Holds only static members, so nobody creates one.
    private ChallengeScreen() {
    }

    // Creates the screen with the cases that make an automation fail.
    static JComponent create(MainWindow window) {
        JButton delayed = Layouts.button("delayed", "Delayed", e -> window.report("Delayed pressed"));
        delayed.setVisible(false);
        Timer timer = new Timer(DELAY, e -> delayed.setVisible(true));
        timer.setRepeats(false);
        timer.start();

        JButton busy = Layouts.button("busy", "Busy", e -> {
            try {
                Thread.sleep(BUSY_TIME);
            } catch (InterruptedException exception) {
                Thread.currentThread().interrupt();
            }
            window.report("Work done");
        });

        // Asks on the second press and on every third one after it, so a script cannot expect the question.
        int[] presses = new int[1];
        JButton post = Layouts.button("post", "Post", e -> {
            presses[0]++;
            boolean isAsking = presses[0] % 3 == 2;
            boolean isPosted = !isAsking || JOptionPane.showConfirmDialog(window.getFrame(), "Post it now?",
                "Unexpected", JOptionPane.YES_NO_OPTION) == JOptionPane.YES_OPTION;
            window.report((isPosted ? "Posted " : "Not posted ") + presses[0]);
        });

        // Two controls with the same text, and three fields without any name or label.
        JPanel same = Layouts.row(
            Layouts.button("selectFirst", "Select", e -> window.report("First selected")),
            Layouts.button("selectSecond", "Select", e -> window.report("Second selected")));
        JPanel unnamed = Layouts.row(new JTextField("one", 8), new JTextField("two", 8), new JTextField("three", 8));

        JPanel tall = new JPanel(new GridBagLayout());

        for (int i = 1; i <= 25; i++) {
            Layouts.field(tall, i, "Line " + i, Layouts.name("line" + i, new JTextField("Value " + i, 16)));
        }
        Layouts.field(tall, 26, "End", Layouts.button("bottom", "Bottom", e -> window.report("Bottom pressed")));

        return Layouts.screen("Challenge", "Late, frozen, repeated, unnamed, unexpected and hidden controls.",
            Layouts.stack(Layouts.row(busy, post, delayed), same, unnamed, new JLabel("Scroll to the end:"),
                Layouts.scroll("tallPane", tall, 480, 200)));
    }
}
