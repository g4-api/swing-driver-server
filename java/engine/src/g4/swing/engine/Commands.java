package g4.swing.engine;

import java.awt.Component;
import java.awt.Point;
import java.awt.Window;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.function.Consumer;

/**
 * The methods the driver can call.
 */
final class Commands {
    /** The time a request gets on the event dispatch thread when the driver names none. */
    private static final long DEFAULT_TIMEOUT = 10000;

    private final ComponentRegistry registry;
    private final ComponentActions actions;
    private final InputActions input;
    private final ItemActions items;
    private final MenuActions menus;

    private final Recorder recorder;

    /**
     * Creates the methods of one connection.
     *
     * @param registry the references of the controls
     * @param receiver takes the recorded steps. It must not wait
     */
    Commands(ComponentRegistry registry, Consumer<Map<String, Object>> receiver) {
        this.registry = registry;
        actions = new ComponentActions(registry);
        input = new InputActions(registry);
        items = new ItemActions(registry);
        menus = new MenuActions(registry);
        recorder = new Recorder(new ComponentReader(registry), receiver);
    }

    /** Ends what belongs to the connection. Called when the driver is gone, so nobody waits for it. */
    void close() {
        // Without this check a connection that only asked for a ping starts the toolkit.
        if (EventThread.isStarted()) {
            EventThread.post(recorder::stop);
        }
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
            case "close":
                actions.close(getText(parameters, "ref", true), timeout);

                return null;
            case "restore":
                actions.restore(getText(parameters, "ref", true), timeout);

                return null;
            case "at":
                return EventThread.call(() -> reader.readElementAt(
                    new Point(getNumber(parameters, "x"), getNumber(parameters, "y")),
                    getText(parameters, "ref", false)), timeout);
            case "pointer":
                return EventThread.call(reader::readElementAtPointer, timeout);
            case "screens":
                return EventThread.call(reader::readScreens, timeout);
            case "cell":
                return findCell(parameters, timeout);
            case "item":
                Object key = parameters.get("text") == null ? parameters.get("index") : parameters.get("text");

                if (key == null) {
                    throw new EngineException(EngineException.INVALID, "The text or the index is missing.");
                }

                return items.findItem(getText(parameters, "ref", true), key, timeout);
            case "node":
                return items.findNode(getText(parameters, "ref", true), getTexts(parameters, "path"),
                    getNumber(parameters, "wait"), timeout);
            case "expand":
                items.setExpanded(getText(parameters, "ref", true), true, getNumber(parameters, "wait"), timeout);

                return null;
            case "collapse":
                items.setExpanded(getText(parameters, "ref", true), false, 0, timeout);

                return null;
            case "files":
                items.chooseFiles(getText(parameters, "ref", true), getTexts(parameters, "paths"), timeout);

                return null;
            case "contextMenu":
                menus.chooseContext(getText(parameters, "ref", true), getTexts(parameters, "path"), input,
                    getNumber(parameters, "wait"), timeout);

                return null;
            case "menu":
                menus.choose(getText(parameters, "ref", true), getTexts(parameters, "path"),
                    getNumber(parameters, "wait"), timeout);

                return null;
            case "describe":
                boolean isFocused = Boolean.TRUE.equals(parameters.get("focused"));
                Point point = parameters.get("x") == null
                    ? null
                    : new Point(getNumber(parameters, "x"), getNumber(parameters, "y"));

                // While a window is getting the focus Java names no control for a moment. A place needs no wait.
                return Wait.until(() -> EventThread.call(() -> reader.describe(point, isFocused), timeout),
                    isFocused ? Wait.FOCUS_WAIT : 0);
            case "record":
                boolean isRecording = Boolean.TRUE.equals(parameters.get("enabled"));

                return EventThread.call(() -> {
                    if (isRecording) {
                        recorder.start();
                    } else {
                        recorder.stop();
                    }

                    return null;
                }, timeout);
            case "call":
                // A window has no method that closes it the way its button does, so this one is ours.
                if ("close".equals(parameters.get("member")) && getList(parameters, "arguments").isEmpty()
                    && registry.resolve(getText(parameters, "ref", true)) instanceof Window) {
                    actions.close(getText(parameters, "ref", true), timeout);

                    return null;
                }

                return invokeMember(getText(parameters, "ref", true), component -> Members.call(component,
                    getText(parameters, "member", true), getList(parameters, "arguments")), timeout);
            case "get":
                return invokeMember(getText(parameters, "ref", true),
                    component -> Members.get(component, getText(parameters, "member", true)), timeout);
            case "set":
                return invokeMember(getText(parameters, "ref", true), component -> {
                    Members.set(component, getText(parameters, "member", true), parameters.get("value"));

                    return null;
                }, timeout);
            case "actions":
                input.perform(getList(parameters, "steps"), getText(parameters, "ref", true),
                    Boolean.TRUE.equals(parameters.get("real")), timeout);

                return null;
            case "release":
                input.release(Boolean.TRUE.equals(parameters.get("real")), timeout);

                return null;
            case "capture":
                return actions.capture(getText(parameters, "ref", true), timeout);
            default:
                throw new EngineException(EngineException.UNKNOWN_METHOD, "The agent has no method '" + method + "'.");
        }
    }

    // Finds a cell by its row number or by the texts of its row.
    private Object findCell(Map<String, Object> parameters, long timeout) throws Exception {
        Long row = parameters.get("row") == null ? null : Long.valueOf(getNumber(parameters, "row"));
        Map<String, Object> where = parameters.get("where") == null
            ? new LinkedHashMap<>()
            : Json.asObject(parameters.get("where"));

        // Without this check an empty condition matches the first row.
        if (row == null && where.isEmpty()) {
            throw new EngineException(EngineException.INVALID, "The row or a condition is missing.");
        }

        return items.findCell(getText(parameters, "ref", true), row, where, parameters.get("column"), timeout);
    }

    // Reads, writes or calls one of the allowed members on the event thread.
    private Object invokeMember(String reference, MemberCall call, long timeout) throws Exception {
        Component component = registry.resolve(reference);

        // The members belong to the control. An item has no members of its own.
        if (reference.indexOf(Items.SEPARATOR) >= 0) {
            throw new EngineException(EngineException.UNSUPPORTED, "An item has no members. Use its control.");
        }

        return EventThread.call(() -> call.run(component), timeout);
    }

    // A missing list counts as empty, and any other type is a mistake of the caller.
    @SuppressWarnings("unchecked")
    private static List<Object> getList(Map<String, Object> parameters, String name) {
        Object value = parameters.get(name);

        if (value != null && !(value instanceof List)) {
            throw new EngineException(EngineException.INVALID, "The parameter '" + name + "' must be a list.");
        }

        return value == null ? new ArrayList<>() : (List<Object>) value;
    }

    // Numbers in the list count as text, because labels can look like numbers.
    private static List<String> getTexts(Map<String, Object> parameters, String name) {
        List<String> texts = new ArrayList<>();
        getList(parameters, name).forEach(i -> texts.add(String.valueOf(i)));

        return texts;
    }

    // Refuses a missing or fractional number, because rows and columns are whole.
    private static int getNumber(Map<String, Object> parameters, String name) {
        Object value = parameters.get(name);

        if (!(value instanceof Long)) {
            throw new EngineException(EngineException.INVALID, "The parameter '" + name + "' must be a whole number.");
        }

        return Math.toIntExact((Long) value);
    }

    private interface MemberCall {
        Object run(Component component) throws Exception;
    }

    // Returns null for a missing text only when the caller allows it.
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
