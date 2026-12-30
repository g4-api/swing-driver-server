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
    /// Opens the context menu of a control and chooses an item. Takes <c>ref</c>, <c>path</c> and <c>wait</c>.
    /// </summary>
    public const string ChooseContextMenu = "contextMenu";

    /// <summary>
    /// Chooses files in a file chooser. Takes <c>ref</c> and <c>paths</c>.
    /// </summary>
    public const string ChooseFiles = "files";

    /// <summary>
    /// Chooses an item of a menu. Takes <c>ref</c>, <c>path</c> and <c>wait</c>.
    /// </summary>
    public const string ChooseMenu = "menu";

    /// <summary>
    /// Removes the text of a control. Takes <c>ref</c>.
    /// </summary>
    public const string Clear = "clear";

    /// <summary>
    /// Clicks the middle of a control. Takes <c>ref</c>.
    /// </summary>
    public const string Click = "click";

    /// <summary>
    /// Closes an internal frame or the window of a control. Takes <c>ref</c>.
    /// </summary>
    public const string Close = "close";

    /// <summary>
    /// Closes a node of a tree. Takes <c>ref</c>.
    /// </summary>
    public const string Collapse = "collapse";

    /// <summary>
    /// Describes a control the way a recorded step does: with its locators and the controls around it. Takes <c>x</c>
    /// and <c>y</c>, or <c>focused</c>, or nothing for the control under the mouse. Returns nothing beside all windows.
    /// </summary>
    public const string Describe = "describe";

    /// <summary>
    /// Opens a node of a tree. Takes <c>ref</c> and <c>wait</c>.
    /// </summary>
    public const string Expand = "expand";

    /// <summary>
    /// Finds a cell or a row. Takes <c>ref</c>, <c>row</c> or <c>where</c>, and <c>column</c>.
    /// </summary>
    public const string FindCell = "cell";

    /// <summary>
    /// Finds an entry or a tab. Takes <c>ref</c>, and <c>text</c> or <c>index</c>.
    /// </summary>
    public const string FindItem = "item";

    /// <summary>
    /// Finds a node of a tree. Takes <c>ref</c>, <c>path</c> and <c>wait</c>.
    /// </summary>
    public const string FindNode = "node";

    /// <summary>
    /// Reads one control without its children. Takes <c>ref</c>.
    /// </summary>
    public const string GetElement = "element";

    /// <summary>
    /// Finds the control at a place of the screen. Takes <c>x</c>, <c>y</c> and the preferred window as <c>ref</c>.
    /// </summary>
    public const string GetElementAt = "at";

    /// <summary>
    /// Finds the control under the mouse, or nothing when no window of the application is there.
    /// </summary>
    public const string GetElementAtPointer = "pointer";

    /// <summary>
    /// Loads Jemmy and returns its version.
    /// </summary>
    public const string GetJemmyVersion = "jemmy";

    /// <summary>
    /// Reads an allowed property. Takes <c>ref</c> and <c>member</c>.
    /// </summary>
    public const string GetProperty = "get";

    /// <summary>
    /// Reads the place and size of every screen, the main one first.
    /// </summary>
    public const string GetScreens = "screens";

    /// <summary>
    /// Reads all windows with their controls, or one control and its children when <c>ref</c> is given.
    /// </summary>
    public const string GetTree = "tree";

    /// <summary>
    /// Reads the open windows without their controls. Empty until the application opened its first window.
    /// </summary>
    public const string GetWindows = "windows";

    /// <summary>
    /// Calls an allowed method. Takes <c>ref</c>, <c>member</c> and <c>arguments</c>.
    /// </summary>
    public const string InvokeMember = "call";

    /// <summary>
    /// Maximizes an internal frame or the window of a control. Takes <c>ref</c>.
    /// </summary>
    public const string Maximize = "maximize";

    /// <summary>
    /// Answers without touching the application.
    /// </summary>
    public const string Ping = "ping";

    /// <summary>
    /// Plays keys, pointer and wheel. Takes the current window as <c>ref</c>, <c>steps</c> and <c>real</c>.
    /// </summary>
    public const string PlayInput = "actions";

    /// <summary>
    /// Starts or stops the recording of what the user does. Takes <c>enabled</c>. The steps arrive as
    /// <see cref="ISwingAgent.StepRecorded"/>, and every step until now arrives before this call returns. Starting
    /// again while a recording runs only delivers what still waits.
    /// </summary>
    public const string Record = "record";

    /// <summary>
    /// Releases the keys and buttons that are still pressed. Takes <c>real</c>.
    /// </summary>
    public const string ReleaseInput = "release";

    /// <summary>
    /// Gives an internal frame or a window the normal size. Takes <c>ref</c>.
    /// </summary>
    public const string Restore = "restore";

    /// <summary>
    /// Writes an allowed property. Takes <c>ref</c>, <c>member</c> and <c>value</c>.
    /// </summary>
    public const string SetProperty = "set";

    /// <summary>
    /// Types behind the text of a control. Takes <c>ref</c> and <c>text</c>.
    /// </summary>
    public const string Type = "type";
    #endregion
}
