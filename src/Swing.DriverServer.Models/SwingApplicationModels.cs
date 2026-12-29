using System.Collections.Generic;

namespace Swing.DriverServer.Models;

/// <summary>
/// Describes one running application with Swing or AWT windows that a session can attach to.
/// </summary>
public class SwingApplicationModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets a value indicating whether the JVM is a 32-bit process, which needs a 32-bit attach helper.
    /// </summary>
    public bool Is32Bit { get; set; }

    /// <summary>
    /// Gets or sets the main class or the jar the JVM was started with.
    /// </summary>
    /// <remarks>
    /// Null when the JVM does not publish it, for example when it belongs to another user.
    /// </remarks>
    public string MainClass { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the process.
    /// </summary>
    public int ProcessId { get; set; }

    /// <summary>
    /// Gets or sets the titles of the visible windows. Empty on Linux and Mac.
    /// </summary>
    public IReadOnlyList<string> WindowTitles { get; set; } = [];
    #endregion
}

/// <summary>
/// Selects the running application a session attaches to. Every member that is set must match.
/// </summary>
public class SwingAttachOptionsModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the main class, or the path or file name of the jar. Null matches every application.
    /// </summary>
    public string MainClass { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the process. Null matches every application.
    /// </summary>
    public int? ProcessId { get; set; }

    /// <summary>
    /// Gets or sets the exact title of one window, in any casing, on Windows only. Null matches every application.
    /// </summary>
    public string WindowTitle { get; set; }
    #endregion
}

/// <summary>
/// Describes the application a session starts. The driver ends it with the session.
/// </summary>
public class SwingLaunchOptionsModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the jar, or the program that starts the application.
    /// </summary>
    /// <remarks>
    /// Null when <see cref="JavaArguments"/> name the main class.
    /// </remarks>
    public string App { get; set; }

    /// <summary>
    /// Gets or sets the arguments of the application.
    /// </summary>
    public string[] Arguments { get; set; } = [];

    /// <summary>
    /// Gets or sets the arguments of the JVM, such as the class path and the main class.
    /// </summary>
    /// <remarks>
    /// Used for a jar or a main class only. A program that starts its own JVM reads its own settings.
    /// </remarks>
    public string[] JavaArguments { get; set; } = [];

    /// <summary>
    /// Gets or sets the Java program that runs a jar or a main class. Null uses <c>java</c> from the search path.
    /// </summary>
    public string JavaPath { get; set; }

    /// <summary>
    /// Gets or sets the folder the application starts in. Null uses the folder of the application.
    /// </summary>
    public string WorkingDirectory { get; set; }
    #endregion
}
