using System;
using System.IO;
using System.Runtime.InteropServices;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Agents;

namespace Swing.DriverServer.UnitTests.Support;

/// <summary>
/// Finds the Java parts of the build and the JDKs of the live tests.
/// </summary>
/// <remarks>
/// The live tests are opt-in: <c>SWING_DRIVER_JDKS</c> names a folder with one JDK each in <c>8-x64</c>,
/// <c>8-x86</c>, <c>11-x64</c>, <c>17-x64</c>, <c>21-x64</c> and <c>25-x64</c>. A missing one is inconclusive. On an
/// ARM computer the folders end with <c>-arm64</c>, and no test needs the 32-bit one outside Windows.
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
    /// Gets the options that limit the memory of a test application.
    /// </summary>
    /// <remarks>
    /// Java reserves 1/64 of the machine's memory at the start by default, so the applications of parallel tests can
    /// use up the memory and end before they run.
    /// </remarks>
    public static string[] MemoryArguments =>
    [
        "-Xms16m",
        "-Xmx256m"
    ];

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

        // Skip instead of failing, because a computer without the JDKs can still run the other tests.
        if (string.IsNullOrWhiteSpace(root))
        {
            Assert.Inconclusive($"Set {JavaVariable} to run the live tests.");
        }

        // The rows of the tests name the Intel folders; an ARM computer has the same versions under its own name.
        var isArm = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        var folderName = isArm
            ? version.Replace("-x64", "-arm64")
            : version;
        var programName = OperatingSystem.IsWindows()
            ? "java.exe"
            : "java";
        var path = Path.Combine(root, folderName, "bin", programName);

        // Skip also when this version is not installed or the Java parts were not built.
        var isMissing = !File.Exists(path) || !File.Exists(FixturePath);

        if (isMissing)
        {
            Assert.Inconclusive($"'{path}' or '{FixturePath}' is missing.");
        }

        return path;
    }

    /// <summary>
    /// Creates settings for the built agent.
    /// </summary>
    /// <remarks>
    /// The 32-bit JDK 8 attaches to 32-bit applications when the build has no 32-bit runtime of its own.
    /// </remarks>
    /// <returns>The settings.</returns>
    public static SwingAgentSettings NewSettings()
    {
        // Prefer the runtime that ships with the driver, so the tests cover it whenever it was built.
        var hasRuntimeX86 = Directory.Exists(Path.Combine(AgentDirectory, "attach-x86"));
        var runtimePathX86 = Path.Combine(
            Environment.GetEnvironmentVariable(JavaVariable) ?? string.Empty,
            "8-x86"
        );

        return new SwingAgentSettings
        {
            AgentDirectory = AgentDirectory,
            AttachRuntimeX86 = hasRuntimeX86
                ? null
                : runtimePathX86
        };
    }

    // Walks up from the test output to the root of the repository, which holds the build script.
    private static string GetArtifactsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        // Walk up from the test program, so the tests work from every build folder.
        while (!TestRoot(directory))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? AppContext.BaseDirectory, "artifacts");

        // Ends the walk at the folder with the scripts, or above the drive when there is none.
        static bool TestRoot(DirectoryInfo directory)
        {
            return directory is null
                || Directory.Exists(Path.Combine(directory.FullName, "scripts"));
        }
    }
    #endregion
}
