package g4.swing.engine;

import java.awt.EventQueue;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.FutureTask;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;

/**
 * Runs work on the event dispatch thread, the only thread that may touch Swing controls.
 */
final class EventThread {
    // Holds only static members, so nobody creates one.
    private EventThread() {
    }

    /** Runs the work and waits for it, but never longer than the timeout. */
    static <T> T call(Callable<T> work, long timeout) throws Exception {
        FutureTask<T> task = new FutureTask<>(work);
        EventQueue.invokeLater(task);

        try {
            return task.get(timeout, TimeUnit.MILLISECONDS);
        } catch (TimeoutException e) {
            // Work that still waits in the queue is dropped, so it cannot run after the driver gave up on it.
            // Work that already runs is not interrupted, because an interrupt can break the application.
            task.cancel(false);
            throw new EngineException(EngineException.TIMEOUT,
                "The application did not answer within " + timeout + " ms. Its event thread is busy.");
        } catch (ExecutionException e) {
            if (e.getCause() instanceof Exception) {
                throw (Exception) e.getCause();
            }
            throw e;
        }
    }

    /** Adds work to the end of the queue and returns at once. */
    static void post(Runnable work) {
        EventQueue.invokeLater(work);
    }

    /**
     * Runs work that may open a modal dialog. Returns when the work is done or when the dialog is open, because the
     * work only ends when somebody closes the dialog.
     */
    static void perform(Runnable work, long timeout) throws Exception {
        FutureTask<Void> task = new FutureTask<>(work, null);
        EventQueue.invokeLater(task);

        try {
            waitForEvents(timeout);
        } catch (EngineException e) {
            // Drop work that never started, so it cannot run after the driver gave up on it.
            task.cancel(false);
            throw e;
        }

        if (task.isDone()) {
            try {
                task.get();
            } catch (ExecutionException e) {
                if (e.getCause() instanceof Exception) {
                    throw (Exception) e.getCause();
                }
                throw e;
            }
        }
    }

    /**
     * Waits until everything that was in the queue has run. A modal dialog runs the queue as well while it is open, so
     * the wait also ends when an event opened one.
     */
    static void waitForEvents(long timeout) throws Exception {
        call(() -> null, timeout);
    }

    /** Tells whether the application uses AWT yet, without starting it. */
    static boolean isStarted() {
        for (Thread thread : Thread.getAllStackTraces().keySet()) {
            if (thread.getName().startsWith("AWT-EventQueue")) {
                return true;
            }
        }

        return false;
    }
}
