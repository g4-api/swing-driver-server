package g4.swing.engine;

import java.io.OutputStream;
import java.io.PrintStream;
import org.netbeans.jemmy.JemmyProperties;
import org.netbeans.jemmy.TestOut;

/**
 * Prepares Jemmy once: events go through the event queue of the application, never through the real mouse, and the
 * messages of Jemmy stay out of the console of the application.
 */
final class JemmySetup {
    private static boolean isReady;

    // Holds only static members, so nobody creates one.
    private JemmySetup() {
    }

    // Reads the version, which also proves that Jemmy loads in this application.
    static synchronized String getVersion() {
        initialize();

        return JemmyProperties.getMajorVersion() + "." + JemmyProperties.getMinorVersion();
    }

    // Prepares Jemmy once, before its first use.
    static synchronized void initialize() {
        if (isReady) {
            return;
        }

        // Jemmy prints a line while its first class loads, before an output can be set. Hide what this thread prints
        // during that moment, and pass on what every other thread of the application prints.
        PrintStream original = System.out;
        PrintStream filter = new PrintStream(new ThreadFilter(original, Thread.currentThread()), true);
        System.setOut(filter);

        try {
            JemmyProperties.setCurrentOutput(TestOut.getNullOutput());
            JemmyProperties.setCurrentDispatchingModel(JemmyProperties.QUEUE_MODEL_MASK);
        } finally {
            // Leave a stream alone that the application installed in the meantime.
            if (System.out == filter) {
                System.setOut(original);
            }
        }

        isReady = true;
    }

    private static final class ThreadFilter extends OutputStream {
        private final PrintStream target;
        private final Thread silent;

        ThreadFilter(PrintStream target, Thread silent) {
            this.target = target;
            this.silent = silent;
        }

        @Override
        public void write(int value) {
            if (Thread.currentThread() != silent) {
                target.write(value);
            }
        }

        @Override
        public void write(byte[] bytes, int offset, int length) {
            if (Thread.currentThread() != silent) {
                target.write(bytes, offset, length);
            }
        }

        @Override
        public void flush() {
            target.flush();
        }
    }
}
