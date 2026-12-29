namespace Swing.DriverServer.Models;

/// <summary>
/// Lists the causes a client finds in <c>data.swingErrorKind</c> next to the W3C error code.
/// </summary>
public static class SwingErrorKinds
{
    #region *** Constants    ***
    /// <summary>
    /// The agent did not connect in time, or the application ended before it connected.
    /// </summary>
    public const string AgentNotConnected = "agentNotConnected";

    /// <summary>
    /// Several applications match the selection.
    /// </summary>
    public const string AmbiguousApplication = "ambiguousApplication";

    /// <summary>
    /// The application ended, or closed the connection, while the session was open.
    /// </summary>
    public const string ApplicationClosed = "applicationClosed";

    /// <summary>
    /// The application cannot be started.
    /// </summary>
    public const string ApplicationNotStarted = "applicationNotStarted";

    /// <summary>
    /// The event dispatch thread of the application did not finish the work in time.
    /// </summary>
    public const string ApplicationBusy = "applicationBusy";

    /// <summary>
    /// The JVM refused to load the agent.
    /// </summary>
    public const string AttachRefused = "attachRefused";

    /// <summary>
    /// No Java runtime is available that can attach to a JVM of this bitness.
    /// </summary>
    public const string AttachRuntimeMissing = "attachRuntimeMissing";

    /// <summary>
    /// The member of the error data that carries the kind.
    /// </summary>
    public const string DataKey = "swingErrorKind";

    /// <summary>
    /// The files of the agent are not where the driver expects them.
    /// </summary>
    public const string InstallationIncomplete = "installationIncomplete";

    /// <summary>
    /// No open application matches the selection.
    /// </summary>
    public const string NoMatchingApplication = "noMatchingApplication";

    /// <summary>
    /// The application connected but opened no window in time.
    /// </summary>
    public const string NoWindow = "noWindow";
    #endregion
}
