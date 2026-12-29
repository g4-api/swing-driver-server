package g4.swing.bootstrap;

import java.io.File;
import java.lang.instrument.Instrumentation;
import java.lang.reflect.Method;
import java.net.URL;
import java.net.URLClassLoader;

/**
 * Starts the driver engine inside the application.
 *
 * <p>This is the only class the application class loader sees. The engine and Jemmy load through a separate class
 * loader whose parent holds only the Java platform, so a copy of Jemmy on the class path of the application is never
 * mixed with ours. A failure is swallowed on purpose: the driver reports the missing connection, and the application
 * must keep running as if no agent was present.</p>
 */
public final class AgentBootstrap {
    /** The engine jars, which the build places next to the jar of this class. */
    private static final String[] ENGINE_JARS = {"swing-agent-engine.jar", "jemmy.jar"};

    /** The class the engine jar starts with. */
    private static final String ENGINE_CLASS = "g4.swing.engine.Engine";

    /** Kept for the life of the JVM, so a second load talks to the engine that already runs. */
    private static ClassLoader engineLoader;

    // Holds only static members, so nobody creates one.
    private AgentBootstrap() {
    }

    /** Called when the agent is loaded into a running application. */
    public static void agentmain(String connectionFile, Instrumentation instrumentation) {
        start(connectionFile);
    }

    /** Called before {@code main} when the application is launched with the agent. */
    public static void premain(String connectionFile, Instrumentation instrumentation) {
        start(connectionFile);
    }

    // Loads the engine once and connects it. A failure is only printed, because the application has to go on.
    private static synchronized void start(String connectionFile) {
        try {
            if (engineLoader == null) {
                engineLoader = newEngineLoader();
            }

            // Every load opens its own connection on the one engine, so a new driver session can attach again.
            Method connect = Class.forName(ENGINE_CLASS, true, engineLoader).getMethod("connect", String.class);
            connect.invoke(null, connectionFile);
        } catch (Exception | LinkageError e) {
            // Reset, so a later attach can try again; the driver sees no handshake and reports the failure.
            engineLoader = null;
        }
    }

    // Loads the engine and Jemmy apart from the application, so their versions cannot clash with its own.
    private static ClassLoader newEngineLoader() throws Exception {
        File folder = new File(AgentBootstrap.class.getProtectionDomain().getCodeSource().getLocation().toURI())
            .getParentFile();
        URL[] locations = new URL[ENGINE_JARS.length];

        for (int i = 0; i < ENGINE_JARS.length; i++) {
            locations[i] = new File(folder, ENGINE_JARS[i]).toURI().toURL();
        }

        // The parent of the system loader knows the platform, including Swing, but no class of the application.
        return new URLClassLoader(locations, ClassLoader.getSystemClassLoader().getParent());
    }
}
