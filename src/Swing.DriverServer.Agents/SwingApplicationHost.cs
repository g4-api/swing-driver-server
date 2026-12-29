using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Agents;

/// <summary>
/// Starts applications with the agent, and loads the agent into applications that already run.
/// </summary>
/// <param name="settings">The location of the Java parts.</param>
public class SwingApplicationHost(SwingAgentSettings settings) : ISwingApplicationHost
{
    #region *** Constants    ***
    // Every JVM reads its options from this variable, also one that a program starts on its own.
    private const string JavaOptionsVariable = "JAVA_TOOL_OPTIONS";

    // The time the agent still gets after the helper or the launcher ended.
    private static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(5);

    // The time the helper gets to list the running JVMs.
    private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(10);

    // The start of the class name that AWT gives its windows: SunAwtFrame, SunAwtDialog and SunAwtWindow.
    private const string WindowClassPrefix = "SunAwt";
    #endregion

    #region *** Fields       ***
    // Read on every call, so a changed setting needs no new instance.
    private readonly SwingAgentSettings _settings = settings;
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public async Task<ISwingApplication> ConnectApplicationAsync(
        SwingAttachOptionsModel options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(argument: options);

        // Only Windows tells the titles without an agent in the application, so refuse instead of finding nothing.
        var isTitleUnsupported = !OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(options.WindowTitle);

        if (isTitleUnsupported)
        {
            const string message = "Attaching by windowTitle works on Windows only. Use processId or mainClass.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        // Choose before anything is loaded, so an unclear selection changes no application.
        var applications = await GetApplicationsAsync(cancellationToken).ConfigureAwait(false);
        var application = SwingApplicationSelector.SelectApplication(applications, options);

        // Start the helper of the same bitness as the JVM.
        using var listener = new SwingAgentListener();
        var startInfo = NewAttachStartInfo(
            application.Is32Bit,
            "attach",
            $"{application.ProcessId}",
            _settings.GetAgentPath(),
            listener.ConnectionFile
        );

        // Read the output while the helper runs, because a full pipe stops it.
        using var helper = Process.Start(startInfo);
        var output = ReadOutputAsync(helper);

        try
        {
            // The helper can fail although the agent was loaded, so only the connection counts.
            var agent = await ConnectAgentAsync(
                listener,
                helper,
                timeout,
                cancellationToken
            ).ConfigureAwait(false);

            // The application was running before, so the session must not own its process.
            return new SwingApplication(agent, process: null);
        }
        catch (TimeoutException)
        {
            // The reason of the JVM is the only hint the user gets, so pass it on.
            await SwingApplication.StopProcessAsync(helper).ConfigureAwait(false);
            var (_, error) = await output.ConfigureAwait(false);
            var message = $"The JVM of process {application.ProcessId} did not load the agent. {error.Trim()}";
            throw new SwingDriverException(
                WebDriverErrorCodes.SessionNotCreated,
                SwingErrorKinds.AttachRefused,
                message.TrimEnd()
            );
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SwingApplicationModel>> GetApplicationsAsync(CancellationToken cancellationToken)
    {
        // Other systems do not show from outside which JVM has a window, so every Java program counts there.
        if (!OperatingSystem.IsWindows())
        {
            // The JVMs report themselves, which works the same way on every system.
            var programs = await GetMainClassesAsync(cancellationToken).ConfigureAwait(false);

            return [.. programs
                .OrderBy(i => i.Key)
                .Select(i => new SwingApplicationModel
                {
                    MainClass = i.Value,
                    ProcessId = i.Key
                })];
        }

        // The windows decide which process counts; a JVM without a window has nothing to automate.
        var applications = GetWindowApplications();

        // Skip the slow question to the JVMs when no Swing window is open.
        if (applications.Count == 0)
        {
            return [];
        }

        // Add the names, which only the helper knows.
        var mainClasses = await GetMainClassesAsync(cancellationToken).ConfigureAwait(false);

        // Add the main classes, which tell two windows with the same title apart.
        foreach (var application in applications)
        {
            application.MainClass = mainClasses.GetValueOrDefault(application.ProcessId);
        }

        return applications;
    }

    /// <inheritdoc />
    public async Task<ISwingApplication> StartApplicationAsync(
        SwingLaunchOptionsModel options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(argument: options);

        // Listen before the start, so a fast application finds the driver ready.
        using var listener = new SwingAgentListener();
        var process = StartProcess(NewStartInfo(
            options,
            _settings.GetAgentPath(),
            listener.ConnectionFile
        ));

        // From here on the process is ours, so it has to end when anything fails.
        try
        {
            var agent = await ConnectAgentAsync(
                listener,
                process,
                timeout,
                cancellationToken
            ).ConfigureAwait(false);

            return new SwingApplication(agent, process);
        }
        catch (Exception e)
        {
            // Leave nothing behind when the session does not come to life, also when the caller gave up.
            await SwingApplication.StopProcessAsync(process).ConfigureAwait(false);
            process.Dispose();

            // A timeout gets an explanation below, and every other error already has one.
            if (e is not TimeoutException)
            {
                throw;
            }

            const string message = "The application did not load the agent. It ended early, or it starts no JVM.";
            throw new SwingDriverException(
                WebDriverErrorCodes.SessionNotCreated,
                SwingErrorKinds.AgentNotConnected,
                message
            );
        }
    }

    /// <summary>
    /// Builds the command that starts an application with the agent.
    /// </summary>
    /// <param name="options">The application.</param>
    /// <param name="agentPath">The jar of the agent.</param>
    /// <param name="connectionFile">The file that tells the agent where to connect.</param>
    /// <returns>The command. Nothing is started.</returns>
    /// <exception cref="SwingDriverException">The options name no application.</exception>
    internal static ProcessStartInfo NewStartInfo(
        SwingLaunchOptionsModel options,
        string agentPath,
        string connectionFile
    )
    {
        // JSON can carry an explicit null for a list, which means the same as an empty one.
        var javaArguments = options.JavaArguments ?? [];
        var hasApplication = !string.IsNullOrWhiteSpace(options.App);

        // Refuse options that start nothing, because Java prints only its help for them.
        var isEmpty = !hasApplication && javaArguments.Length == 0;

        if (isEmpty)
        {
            const string message = "Set app, or name a main class in javaArguments.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        var isJar = hasApplication && options.App.EndsWith(
            ".jar",
            StringComparison.OrdinalIgnoreCase
        );
        var agentOption = $"-javaagent:{agentPath}={connectionFile}";
        var startInfo = new ProcessStartInfo
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = GetWorkingDirectory(options)
        };

        var isJavaCommand = isJar || !hasApplication;

        if (isJavaCommand)
        {
            // We write the command line of the JVM, so the agent is an ordinary option of it.
            startInfo.FileName = string.IsNullOrWhiteSpace(options.JavaPath)
                ? "java"
                : options.JavaPath;
            startInfo.ArgumentList.Add(agentOption);
            AddArguments(startInfo, javaArguments);

            // Java takes the jar as the last of its own options, and the arguments of the application follow it.
            if (isJar)
            {
                startInfo.ArgumentList.Add("-jar");
                startInfo.ArgumentList.Add(options.App);
            }
        }
        else
        {
            // The program starts the JVM itself. Keep the options of the user and add ours, quoted for spaces.
            var existing = Environment.GetEnvironmentVariable(JavaOptionsVariable);
            startInfo.FileName = options.App;
            startInfo.Environment[JavaOptionsVariable] = $"{existing} \"{agentOption}\"".TrimStart();
        }

        AddArguments(startInfo, options.Arguments ?? []);

        return startInfo;
    }

    // Adds each argument on its own, so spaces and quotes need no care.
    private static void AddArguments(ProcessStartInfo startInfo, IEnumerable<string> arguments)
    {
        // Add one by one, so the system quotes every argument on its own.
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
    }

    // Waits for the agent. When the process that brings it ends first, the wait is cut to a short grace period: a
    // launcher ends normally after it started the JVM, and a failed one never will. Throws TimeoutException.
    private static async Task<SwingAgent> ConnectAgentAsync(
        SwingAgentListener listener,
        Process process,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        // Race the connection against the end of the process, so a crash does not cost the whole timeout.
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(timeout);
        var connection = listener.ConnectAgentAsync(waiting.Token);
        var exit = process.WaitForExitAsync(waiting.Token);

        // A starter can end although its JVM still loads, so wait a little longer before giving up.
        try
        {
            var first = await Task.WhenAny(connection, exit).ConfigureAwait(false);

            var isStarterGone = first == exit && !waiting.IsCancellationRequested && GracePeriod < timeout;

            if (isStarterGone)
            {
                waiting.CancelAfter(GracePeriod);
            }

            // Wait for the agent itself, whichever of the two came first.
            return await connection.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The agent did not connect in time.");
        }
    }

    // Asks the helper for the main class of every JVM. A failure only costs the names, not the list.
    private async Task<Dictionary<int, string>> GetMainClassesAsync(CancellationToken cancellationToken)
    {
        var mainClasses = new Dictionary<int, string>();

        // Ask the helper, because only Java can read the names of other JVMs.
        using var helper = Process.Start(NewAttachStartInfo(is32Bit: false, "list"));
        var output = ReadOutputAsync(helper);

        // Limit the wait, because one JVM that hangs also stops the helper.
        try
        {
            await output.WaitAsync(ListTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // End the helper in every case, so a hanging one does not stay behind.
            await SwingApplication.StopProcessAsync(helper).ConfigureAwait(false);

            return mainClasses;
        }

        // Each line has the process and, in Base64, the main class or jar followed by the arguments.
        var (text, _) = await output.ConfigureAwait(false);

        // Each line has the process and the encoded command of one JVM.
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Trim().Split('\t');

            // The command is encoded, because it can contain tabs and line breaks.
            if (parts.Length == 2 && int.TryParse(parts[0], out var processId))
            {
                var command = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
                mainClasses[processId] = GetMainClass(command);
            }
        }

        return mainClasses;
    }

    // Cuts the arguments off. The path of a jar can contain spaces, so look for its end first.
    private static string GetMainClass(string command)
    {
        var jarEnd = command.IndexOf(".jar", StringComparison.OrdinalIgnoreCase);
        var spaceIndex = command.IndexOf(' ', startIndex: Math.Max(jarEnd, 0));

        // The first word is the class or the jar, and the arguments follow it.
        return spaceIndex < 0
            ? command
            : command[..spaceIndex];
    }

    // Finds the processes that show a window of AWT, with everything Windows knows about them.
    [SupportedOSPlatform("windows")]
    private static List<SwingApplicationModel> GetWindowApplications()
    {
        return [.. NativeMethods
            .GetVisibleWindows()
            .Where(i => i.ClassName.StartsWith(WindowClassPrefix, StringComparison.Ordinal))
            .GroupBy(i => i.ProcessId)
            .OrderBy(i => i.Key)
            .Select(i => new SwingApplicationModel
            {
                Is32Bit = Test32BitProcess(i.Key),
                ProcessId = i.Key,
                WindowTitles = [.. i.Select(window => window.Title).Where(title => title.Length > 0)]
            })];
    }

    // The folder of the application is what a double click uses, and many applications rely on it.
    private static string GetWorkingDirectory(SwingLaunchOptionsModel options)
    {
        // The choice of the user always wins.
        if (!string.IsNullOrWhiteSpace(options.WorkingDirectory))
        {
            return options.WorkingDirectory;
        }

        // Start in the folder of the application, where most of them look for their files.
        return string.IsNullOrWhiteSpace(options.App)
            ? string.Empty
            : Path.GetDirectoryName(options.App);
    }

    // Prepares a run of the attach helper with its output redirected.
    private ProcessStartInfo NewAttachStartInfo(bool is32Bit, params string[] arguments)
    {
        var (javaPath, helperArguments) = _settings.GetAttachCommand(is32Bit);
        var startInfo = new ProcessStartInfo(javaPath)
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        AddArguments(startInfo, helperArguments);
        AddArguments(startInfo, arguments);

        // Options for the applications of the user, such as another agent, must not reach the helper.
        startInfo.Environment.Remove(JavaOptionsVariable);

        return startInfo;
    }

    // Reads both streams at the same time, because a full pipe stops the process.
    private static async Task<(string Output, string Error)> ReadOutputAsync(Process process)
    {
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        return (await output.ConfigureAwait(false), await error.ConfigureAwait(false));
    }

    // Starts the application, or explains which program the system cannot start.
    private static Process StartProcess(ProcessStartInfo startInfo)
    {
        // Turn a missing or broken program into an error that names the option to check.
        try
        {
            return Process.Start(startInfo);
        }
        catch (Win32Exception e)
        {
            var message = $"'{startInfo.FileName}' cannot be started: {e.Message}";
            throw new SwingDriverException(
                WebDriverErrorCodes.SessionNotCreated,
                SwingErrorKinds.ApplicationNotStarted,
                message
            );
        }
    }

    // Tells the bitness of a process on Windows. One that cannot be opened is treated as 64-bit; attaching then explains why.
    [SupportedOSPlatform("windows")]
    private static bool Test32BitProcess(int processId)
    {
        // The process can end or belong to another user; both count as an ordinary 64-bit one.
        try
        {
            using var process = Process.GetProcessById(processId);

            return NativeMethods.TestWow64Process(process.Handle, out var isWow64) && isWow64;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }
    #endregion
}
