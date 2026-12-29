using System;
using System.Collections.Generic;
using System.IO;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Agents;

/// <summary>
/// Tells the driver where the Java parts are.
/// </summary>
public class SwingAgentSettings
{
    #region *** Constants    ***
    // The jar the JVM loads. It finds the engine and Jemmy in its own folder.
    private const string AgentFileName = "swing-agent.jar";

    // The program of the helper process that attaches.
    private const string AttachFileName = "swing-attach.jar";
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the folder with the jars of the agent. Defaults to <c>agent</c> next to the driver.
    /// </summary>
    public string AgentDirectory { get; set; } = Path.Combine(AppContext.BaseDirectory, "agent");

    /// <summary>
    /// Gets or sets the 32-bit Java folder that attaches to 32-bit applications on Windows.
    /// </summary>
    /// <remarks>
    /// Null uses <c>attach-x86</c> in the folder of the agent. A runtime with <c>jdk.attach</c> or a JDK 8 works.
    /// </remarks>
    public string AttachRuntimeX86 { get; set; }

    /// <summary>
    /// Gets or sets the Java folder that attaches to applications of the system's own architecture and lists the
    /// running JVMs.
    /// </summary>
    /// <remarks>
    /// Null uses <c>attach</c> in the folder of the agent, which the build creates.
    /// </remarks>
    public string AttachRuntime { get; set; }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Returns the jar of the agent.
    /// </summary>
    /// <returns>The full path.</returns>
    /// <exception cref="SwingDriverException">The jar does not exist.</exception>
    public string GetAgentPath()
    {
        return GetRequiredFile(AgentDirectory, AgentFileName);
    }

    /// <summary>
    /// Returns the command that runs the attach helper.
    /// </summary>
    /// <param name="is32Bit">Whether the target is a 32-bit process.</param>
    /// <returns>The Java program and its first arguments.</returns>
    /// <exception cref="SwingDriverException">No runtime of this bitness is available.</exception>
    public (string JavaPath, IReadOnlyList<string> Arguments) GetAttachCommand(bool is32Bit)
    {
        // Prefer the configured runtime and fall back to the one next to the agent.
        var configured = is32Bit
            ? AttachRuntimeX86
            : AttachRuntime;
        var folderName = is32Bit
            ? "attach-x86"
            : "attach";
        var runtimePath = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(AgentDirectory, folderName)
            : configured;
        var programName = OperatingSystem.IsWindows()
            ? "java.exe"
            : "java";
        var javaPath = Path.GetFullPath(Path.Combine(runtimePath, "bin", programName));

        // Say which bitness is missing, because the other one can work on the same machine.
        if (!File.Exists(javaPath))
        {
            var bitness = is32Bit
                ? "32-bit"
                : "64-bit";
            var message = $"No {bitness} Java runtime for attaching was found at '{javaPath}'.";
            throw new SwingDriverException(
                WebDriverErrorCodes.SessionNotCreated,
                SwingErrorKinds.AttachRuntimeMissing,
                message
            );
        }

        // A JDK 8 keeps the attach interface in tools.jar; later versions have it in a module.
        var classPath = GetRequiredFile(AgentDirectory, AttachFileName);
        var toolsPath = Path.Combine(runtimePath, "lib", "tools.jar");

        // Java 8 keeps the attach classes in a file of their own, and newer versions have them built in.
        if (File.Exists(toolsPath))
        {
            classPath = $"{classPath}{Path.PathSeparator}{Path.GetFullPath(toolsPath)}";
        }

        // Java reserves a part of the whole memory by default, which a program this small never needs.
        string[] arguments =
        [
            "-Xms8m",
            "-Xmx64m",
            "-cp",
            classPath,
            "g4.swing.attach.AttachMain"
        ];

        return (javaPath, arguments);
    }

    // Resolves a file of the installation; a missing one is a setup problem that no retry fixes.
    private static string GetRequiredFile(string directory, string fileName)
    {
        var path = Path.GetFullPath(Path.Combine(directory, fileName));

        // Name the script that creates the file, because only a build from source can miss it.
        if (!File.Exists(path))
        {
            var message = $"The file '{path}' is missing. Build the agent with scripts/Build-SwingAgent.ps1.";
            throw new SwingDriverException(
                WebDriverErrorCodes.SessionNotCreated,
                SwingErrorKinds.InstallationIncomplete,
                message
            );
        }

        return path;
    }
    #endregion
}
