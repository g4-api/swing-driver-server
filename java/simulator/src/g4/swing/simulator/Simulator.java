package g4.swing.simulator;

import java.util.Arrays;
import java.util.List;
import javax.swing.SwingUtilities;
import javax.swing.Timer;
import javax.swing.UIManager;

/**
 * A Swing application with fixed content, to try the driver and the inspector and to test them.
 */
public final class Simulator {
    private static final String USAGE = "Options: --screen <" + String.join("|", MainWindow.SCREENS) + "> "
        + "--look <g4|metal|nimbus|motif|system> --title <text> --offscreen --exit-after <seconds>";

    private String screen = "logon";
    private String look = "g4";
    private String title = "G4 Swing Simulator";
    private boolean isOffscreen;
    private int seconds;

    // Only main creates one.
    private Simulator() {
    }

    /**
     * Opens the simulator.
     *
     * @param arguments the options, see {@code USAGE}
     */
    public static void main(String[] arguments) {
        Simulator simulator = new Simulator();

        try {
            simulator.read(Arrays.asList(arguments));
        } catch (IllegalArgumentException e) {
            System.err.println(e.getMessage());
            System.err.println(USAGE);
            System.exit(2);
        }

        SwingUtilities.invokeLater(simulator::open);
    }

    // Reads the options, and ends with the usage for a wrong one.
    private void read(List<String> arguments) {
        for (int i = 0; i < arguments.size(); i++) {
            String name = arguments.get(i);

            if (name.equals("--offscreen")) {
                isOffscreen = true;
                continue;
            }

            if (i + 1 == arguments.size()) {
                throw new IllegalArgumentException("The option '" + name + "' is unknown or has no value.");
            }

            String value = arguments.get(++i);

            switch (name) {
                case "--screen":
                    if (!MainWindow.SCREENS.contains(value)) {
                        throw new IllegalArgumentException("There is no screen '" + value + "'.");
                    }
                    screen = value;
                    break;
                case "--look":
                    look = value;
                    break;
                case "--title":
                    title = value;
                    break;
                case "--exit-after":
                    seconds = Integer.parseInt(value);
                    break;
                default:
                    throw new IllegalArgumentException("The option '" + name + "' is unknown.");
            }
        }
    }

    // Sets the look first, because it only reaches the controls that are created after it.
    private void open() {
        try {
            applyLook();
        } catch (ReflectiveOperationException | javax.swing.UnsupportedLookAndFeelException e) {
            System.err.println("The look '" + look + "' is not available. " + e.getMessage());
            System.exit(2);
        }

        // A test that fails must not leave the application open.
        if (seconds > 0) {
            Timer timer = new Timer(seconds * 1000, e -> System.exit(0));
            timer.setRepeats(false);
            timer.start();
        }

        new MainWindow(title, isOffscreen).open(screen);
    }

    // Sets the chosen look, which changes how the controls are built inside.
    private void applyLook() throws ReflectiveOperationException, javax.swing.UnsupportedLookAndFeelException {
        switch (look) {
            case "g4":
                G4Theme.apply();
                break;
            case "metal":
                UIManager.setLookAndFeel(UIManager.getCrossPlatformLookAndFeelClassName());
                break;
            case "nimbus":
                UIManager.setLookAndFeel("javax.swing.plaf.nimbus.NimbusLookAndFeel");
                break;
            case "motif":
                UIManager.setLookAndFeel("com.sun.java.swing.plaf.motif.MotifLookAndFeel");
                break;
            case "system":
                UIManager.setLookAndFeel(UIManager.getSystemLookAndFeelClassName());
                break;
            default:
                throw new ClassNotFoundException(look);
        }
    }
}
