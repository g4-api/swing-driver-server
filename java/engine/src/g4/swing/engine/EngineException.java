package g4.swing.engine;

/**
 * A failure the driver can report to its client, with one of the error codes of the protocol.
 */
final class EngineException extends RuntimeException {
    /** The control left the screen or was garbage collected. */
    static final String STALE = "staleElement";

    /** The control exists but takes no input now. */
    static final String NOT_INTERACTABLE = "notInteractable";

    /** The request has a missing or malformed member. */
    static final String INVALID = "invalidArgument";

    /** The item, menu or node a request names does not exist. */
    static final String NOT_FOUND = "noSuchElement";

    /** The control or the engine does not offer what the request asks for. */
    static final String UNSUPPORTED = "unsupportedOperation";

    /** The event dispatch thread did not finish the work in time. */
    static final String TIMEOUT = "timeout";

    /** The method of the request does not exist. */
    static final String UNKNOWN_METHOD = "unknownMethod";

    private static final long serialVersionUID = 1L;

    private final String code;

    EngineException(String code, String message) {
        super(message);
        this.code = code;
    }

    String getCode() {
        return code;
    }
}
