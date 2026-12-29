package g4.swing.engine;

import java.io.File;
import java.io.FileInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.util.Properties;

/**
 * Entry point of the engine: opens one connection to a driver for every load of the agent.
 */
public final class Engine {
    /** One registry for all connections, so a control keeps its reference across sessions. */
    private static final ComponentRegistry REGISTRY = new ComponentRegistry();

    // Holds only static members, so nobody creates one.
    private Engine() {
    }

    /**
     * Connects to the driver that wrote the connection file. Returns at once, because an application that is being
     * launched must not wait for the driver.
     *
     * @param connectionFile the file with the {@code port} and the one-time {@code token} of the driver
     */
    public static void connect(final String connectionFile) {
        Thread thread = new Thread(() -> open(connectionFile), "g4-swing-agent");
        thread.setDaemon(true);
        thread.setContextClassLoader(Engine.class.getClassLoader());
        thread.start();
    }

    // Reads where the driver listens and opens the connection. A failure must not reach the application.
    private static void open(String connectionFile) {
        try {
            Properties connection = readOnce(new File(connectionFile));
            int port = Integer.parseInt(connection.getProperty("port"));
            new Channel(port, connection.getProperty("token"), new Commands(REGISTRY)).run();
        } catch (IOException | RuntimeException e) {
            // The driver is gone, or a child process inherited the agent and the file was used before. Both leave
            // the application untouched.
        }
    }

    /** Reads the file and deletes it, so the token exists on disk only until the agent took it. */
    private static Properties readOnce(File file) throws IOException {
        Properties properties = new Properties();

        try (InputStream stream = new FileInputStream(file)) {
            properties.load(stream);
        }

        if (!file.delete()) {
            throw new IOException("The connection file cannot be deleted.");
        }

        return properties;
    }
}
