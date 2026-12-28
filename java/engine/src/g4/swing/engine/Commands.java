package g4.swing.engine;

import java.util.LinkedHashMap;
import java.util.Map;

/**
 * The methods the driver can call.
 */
final class Commands {
    /** The time a request gets on the event dispatch thread when the driver names none. */
    private static final long DEFAULT_TIMEOUT = 10000;

    private final ComponentRegistry registry;
    private final ComponentActions actions;

    Commands(ComponentRegistry registry) {
        this.registry = registry;
        actions = new ComponentActions(registry);
    }

    Object invoke(Map<String, Object> request) throws Exception {
        String method = String.valueOf(request.get("method"));
        Map<String, Object> parameters = request.get("params") == null
            ? new LinkedHashMap<>()
            : Json.asObject(request.get("params"));
        long timeout = request.get("timeout") instanceof Number
            ? ((Number) request.get("timeout")).longValue()
            : DEFAULT_TIMEOUT;
        ComponentReader reader = new ComponentReader(registry);

        switch (method) {
            case "ping":
                return "pong";
            case "jemmy":
                return JemmySetup.getVersion();
            case "windows":
                // Asking for windows starts the toolkit. During a launch that is too early: the application may
                // still set the look and feel or the scaling that the toolkit reads once.
                return EventThread.isStarted() ? EventThread.call(reader::readWindows, timeout) : new Object[0];
            case "tree":
                return EventThread.call(() -> reader.readTree(getText(parameters, "ref", false)), timeout);
            case "element":
                return EventThread.call(() -> reader.readElement(getText(parameters, "ref", true)), timeout);
            case "click":
                actions.click(getText(parameters, "ref", true), timeout);
                return null;
            case "clear":
                actions.clear(getText(parameters, "ref", true), timeout);
                return null;
            case "type":
                actions.type(getText(parameters, "ref", true), getText(parameters, "text", true), timeout);
                return null;
            case "activate":
                actions.activate(getText(parameters, "ref", true), timeout);
                return null;
            case "maximize":
                actions.maximize(getText(parameters, "ref", true), timeout);
                return null;
            case "capture":
                return actions.capture(getText(parameters, "ref", true), timeout);
            default:
                throw new EngineException(EngineException.UNKNOWN_METHOD, "The agent has no method '" + method + "'.");
        }
    }

    private static String getText(Map<String, Object> parameters, String name, boolean isRequired) {
        Object value = parameters.get(name);

        if (value == null && !isRequired) {
            return null;
        }

        if (!(value instanceof String)) {
            throw new EngineException(EngineException.INVALID, "The parameter '" + name + "' must be a text.");
        }

        return (String) value;
    }
}
