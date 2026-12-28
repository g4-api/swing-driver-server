namespace Swing.DriverServer.Domain;

/// <summary>
/// Lists the methods of the agent. The names are the contract with <c>Commands.java</c>.
/// </summary>
public static class SwingAgentMethods
{
    #region *** Constants    ***
    /// <summary>
    /// Brings the window of a control to the front. Takes <c>ref</c>.
    /// </summary>
    public const string Activate = "activate";

    /// <summary>
    /// Lets a control paint itself and returns a PNG image in Base64. Takes <c>ref</c>.
    /// </summary>
    public const string Capture = "capture";

    /// <summary>
    /// Removes the text of a control. Takes <c>ref</c>.
    /// </summary>
    public const string Clear = "clear";

    /// <summary>
    /// Clicks the middle of a control. Takes <c>ref</c>.
    /// </summary>
    public const string Click = "click";

    /// <summary>
    /// Reads one control without its children. Takes <c>ref</c>.
    /// </summary>
    public const string GetElement = "element";

    /// <summary>
    /// Loads Jemmy and returns its version.
    /// </summary>
    public const string GetJemmyVersion = "jemmy";

    /// <summary>
    /// Reads all windows with their controls, or one control and its children when <c>ref</c> is given.
    /// </summary>
    public const string GetTree = "tree";

    /// <summary>
    /// Reads the open windows without their controls. Empty until the application opened its first window.
    /// </summary>
    public const string GetWindows = "windows";

    /// <summary>
    /// Maximizes the window of a control. Takes <c>ref</c>.
    /// </summary>
    public const string Maximize = "maximize";

    /// <summary>
    /// Answers without touching the application.
    /// </summary>
    public const string Ping = "ping";

    /// <summary>
    /// Types behind the text of a control. Takes <c>ref</c> and <c>text</c>.
    /// </summary>
    public const string Type = "type";
    #endregion
}
