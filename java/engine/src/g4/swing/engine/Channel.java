package g4.swing.engine;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.io.Writer;
import java.lang.management.ManagementFactory;
import java.net.InetAddress;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * The connection to one driver: one JSON object per line, in both directions.
 *
 * <p>The agent opens the connection, so the application never listens on a port. Every request runs on its own worker
 * thread; a request that waits for a busy application does not block the ones after it.</p>
 */
final class Channel {
    private final Commands commands;
    private final int port;
    private final String token;

    Channel(int port, String token, Commands commands) {
        this.port = port;
        this.token = token;
        this.commands = commands;
    }

    /** Serves requests until the driver closes the connection. */
    void run() throws IOException {
        ExecutorService workers = Executors.newCachedThreadPool(work -> {
            Thread thread = new Thread(work, "g4-swing-agent-worker");
            thread.setDaemon(true);

            return thread;
        });

        try (Socket socket = new Socket(InetAddress.getLoopbackAddress(), port)) {
            socket.setTcpNoDelay(true);
            BufferedReader reader = new BufferedReader(
                new InputStreamReader(socket.getInputStream(), StandardCharsets.UTF_8));
            Writer writer = new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.UTF_8);

            // The token proves to the driver that this is the application it asked for.
            write(writer, newHello());

            for (String line = reader.readLine(); line != null; line = reader.readLine()) {
                String request = line;
                workers.execute(() -> answer(writer, request));
            }
        } finally {
            workers.shutdownNow();
        }
    }

    // The first message proves with the secret that this is the right application, and describes its JVM.
    private Map<String, Object> newHello() {
        Map<String, Object> hello = new LinkedHashMap<>();
        hello.put("token", token);
        // The name of the runtime is "processId@machine" on every JVM since Java 5; ProcessHandle needs Java 9.
        hello.put("processId", Long.valueOf(ManagementFactory.getRuntimeMXBean().getName().split("@")[0]));
        hello.put("javaVersion", System.getProperty("java.version"));
        hello.put("architecture", System.getProperty("os.arch"));

        return hello;
    }

    // Answers one request. Every failure becomes an answer too, so the driver never waits in vain.
    private void answer(Writer writer, String line) {
        Map<String, Object> response = new LinkedHashMap<>();

        try {
            Map<String, Object> request = Json.asObject(Json.read(line));
            response.put("id", request.get("id"));
            response.put("result", commands.invoke(request));
        } catch (EngineException e) {
            response.put("error", newError(e.getCode(), e.getMessage()));
        } catch (Throwable e) {
            // Name the type as well: many exceptions of Swing have no message.
            response.put("error", newError("internal", e.toString()));
        }

        try {
            write(writer, response);
        } catch (IOException e) {
            // The driver closed the connection while the work ran; the read loop ends the channel.
        }
    }

    // The driver translates the code, and the message is for people.
    private static Map<String, Object> newError(String code, String message) {
        Map<String, Object> error = new LinkedHashMap<>();
        error.put("code", code);
        error.put("message", message);

        return error;
    }

    /** Workers share the writer, so a line is written as a whole. */
    private static void write(Writer writer, Map<String, Object> message) throws IOException {
        String line = Json.write(message) + "\n";

        synchronized (writer) {
            writer.write(line);
            writer.flush();
        }
    }
}
