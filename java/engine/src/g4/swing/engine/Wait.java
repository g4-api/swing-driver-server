package g4.swing.engine;

import java.util.concurrent.Callable;

/**
 * Waits on the thread of the channel for something the application loads late.
 */
final class Wait {
    private static final long INTERVAL = 50;

    /** The longest wait in milliseconds for a window that is just getting the focus. */
    static final long FOCUS_WAIT = 1000;

    // Holds only static members, so nobody creates one.
    private Wait() {
    }

    /** Asks until there is a result, at least once, and returns null when the time is over. */
    static <T> T until(Callable<T> question, long wait) throws Exception {
        long end = System.nanoTime() + wait * 1000000;

        while (true) {
            T result = question.call();

            if (result != null || System.nanoTime() >= end) {
                return result;
            }

            Thread.sleep(INTERVAL);
        }
    }
}
