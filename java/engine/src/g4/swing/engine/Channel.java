package g4.swing.engine;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.io.OutputStreamWriter;
import java.io.Writer;
import java.lang.management.ManagementFactory;
import java.lang.management.RuntimeMXBean;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.net.InetAddress;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.LinkedBlockingQueue;

/**
 * The connection to one driver: one JSON object per line, in both directions.
 *
 * <p>The agent opens the connection, so the application never listens on a port. Every request runs on its own worker
 * thread; a request that waits for a busy application does not block the ones after it.</p>
 */
final class Channel {
    /** So many messages wait for the driver at most. A driver that does not read must not fill the memory. */
    private static final int MAXIMUM_MESSAGES = 10000;

    private final Commands commands;

    /**
     * The answers and the recorded steps that wait to be sent. One thread sends them, so the application never waits for
     * the driver, and a step always arrives before the answer to the request that ended it.
     */
    private final BlockingQueue<Map<String, Object>> messages = new LinkedBlockingQueue<>(MAXIMUM_MESSAGES);
    private final int port;
    private final String token;

    Channel(int port, String token, ComponentRegistry registry) {
        this.port = port;
        this.token = token;
        commands = new Commands(registry, i -> messages.offer(Collections.singletonMap("event", i)));
    }

    /** Serves requests until the driver closes the connection. */
    void run() throws IOException {
        ExecutorService workers = Executors.newCachedThreadPool(work -> {
            Thread thread = new Thread(work, "g4-swing-agent-worker");
            thread.setDaemon(true);

            return thread;
        });

        // Prepare the greeting before connecting, because the driver drops a caller that stays silent.
        Map<String, Object> hello = newHello();

        try (Socket socket = new Socket(InetAddress.getLoopbackAddress(), port)) {
            socket.setTcpNoDelay(true);
            BufferedReader reader = new BufferedReader(
                new InputStreamReader(socket.getInputStream(), StandardCharsets.UTF_8));
            Writer writer = new OutputStreamWriter(socket.getOutputStream(), StandardCharsets.UTF_8);

            // The token proves to the driver that this is the application it asked for.
            write(writer, hello);
            workers.execute(() -> sendMessages(writer));

            for (String line = reader.readLine(); line != null; line = reader.readLine()) {
                String request = line;
                workers.execute(() -> answer(request));
            }
        } finally {
            commands.close();
            workers.shutdownNow();
        }
    }

    // Sends the messages in their order. A message with an event has no id, so the driver takes it for no answer.
    private void sendMessages(Writer writer) {
        try {
            while (true) {
                write(writer, messages.take());
            }
        } catch (InterruptedException | IOException e) {
            // The connection ended.
        }
    }

    // The first message proves with the secret that this is the right application, and describes its JVM.
    private Map<String, Object> newHello() {
        Map<String, Object> hello = new LinkedHashMap<>();
        hello.put("token", token);
        hello.put("processId", getProcessId());
        hello.put("javaVersion", System.getProperty("java.version"));
        hello.put("architecture", System.getProperty("os.arch"));

        return hello;
    }

    // Reads the number of this process. The usual way, the name of the runtime, also looks up the network name of the
    // computer, and that takes many seconds on a Mac whose name the network does not know.
    private static Long getProcessId() {
        // Java 9 and later have a class for it, which code for Java 8 can only reach by name.
        try {
            Class<?> type = Class.forName("java.lang.ProcessHandle");

            return (Long) type.getMethod("pid").invoke(type.getMethod("current").invoke(null));
        } catch (ReflectiveOperationException e) {
            // This is Java 8, which has the number only inside the runtime bean.
        }

        RuntimeMXBean runtime = ManagementFactory.getRuntimeMXBean();

        try {
            Field field = runtime.getClass().getDeclaredField("jvm");
            field.setAccessible(true);
            Object machine = field.get(runtime);
            Method method = machine.getClass().getDeclaredMethod("getProcessId");
            method.setAccessible(true);

            return Long.valueOf(((Number) method.invoke(machine)).longValue());
        } catch (ReflectiveOperationException | RuntimeException e) {
            // A JVM of another maker can look different inside. The slow way works on all of them.
            return Long.valueOf(runtime.getName().split("@")[0]);
        }
    }

    // Answers one request. Every failure becomes an answer too, so the driver never waits in vain.
    private void answer(String line) {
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
            messages.put(response);
        } catch (InterruptedException e) {
            // The driver closed the connection while the work ran, so nobody waits for the answer.
        }
    }

    // The driver translates the code, and the message is for people.
    private static Map<String, Object> newError(String code, String message) {
        Map<String, Object> error = new LinkedHashMap<>();
        error.put("code", code);
        error.put("message", message);

        return error;
    }

    // Writes one message on one line.
    private static void write(Writer writer, Map<String, Object> message) throws IOException {
        writer.write(Json.write(message) + "\n");
        writer.flush();
    }
}
