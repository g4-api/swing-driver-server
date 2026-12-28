using System;
using System.IO;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Agents;

namespace Swing.DriverServer.UnitTests.Support;

/// <summary>
/// Finds the Java parts of the build and the JDKs of the live tests.
/// </summary>
/// <remarks>
/// The live tests are opt-in: <c>SWING_DRIVER_JDKS</c> names a folder with one JDK each in <c>8-x64</c>,
/// <c>8-x86</c>, <c>11-x64</c>, <c>17-x64</c>, <c>21-x64</c> and <c>25-x64</c>. A missing one is inconclusive.
/// </remarks>
internal static class JavaTestEnvironment
{
    #region *** Constants    ***
    // The variable that switches the live tests on.
    private const string JavaVariable = "SWING_DRIVER_JDKS";
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the folder with the built agent.
    /// </summary>
    public static string AgentDirectory => Path.Combine(GetArtifactsDirectory(), "agent");

    /// <summary>
    /// Gets the jar of the test application.
    /// </summary>
    public static string FixturePath => Path.Combine(
        GetArtifactsDirectory(),
        "fixture",
        "swing-fixture.jar"
    );

    /// <summary>
    /// Gets the jar of the simulator.
    /// </summary>
    public static string SimulatorPath => Path.Combine(
        GetArtifactsDirectory(),
        "simulator",
        "swing-simulator.jar"
    );
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Returns the Java program of one version, or ends the test as inconclusive.
    /// </summary>
    /// <param name="version">The version and architecture, such as <c>8-x64</c>.</param>
    /// <returns>The full path.</returns>
    public static string GetJavaPath(string version)
    {
        var root = Environment.GetEnvironmentVariable(JavaVariable);

        if (string.IsNullOrWhiteSpace(root))
        {
            Assert.Inconclusive($"Set {JavaVariable} to run the live tests.");
        }

        var path = Path.Combine(root, version, "bin", "java.exe");

        if (!File.Exists(path) || !File.Exists(FixturePath))
        {
            Assert.Inconclusive($"'{path}' or '{FixturePath}' is missing.");
        }

        return path;
    }

    /// <summary>
    /// Creates settings for the built agent. The JDK 8 attaches to 32-bit applications.
    /// </summary>
    /// <returns>The settings.</returns>
    public static SwingAgentSettings NewSettings()
    {
        return new SwingAgentSettings
        {
            AgentDirectory = AgentDirectory,
            AttachRuntimeX86 = Path.Combine(
                Environment.GetEnvironmentVariable(JavaVariable) ?? string.Empty,
                "8-x86"
            )
        };
    }

    // Walks up from the test output to the root of the repository, which holds the build script.
    private static string GetArtifactsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(
            directory.FullName,
            "scripts"
        )))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? AppContext.BaseDirectory, "artifacts");
    }
    #endregion
}
