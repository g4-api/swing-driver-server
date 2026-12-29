using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests.Support;

/// <summary>
/// Runs the test application as an application that was already open, and gives it commands.
/// </summary>
internal sealed class FixtureProcess : IDisposable
{
    #region *** Constants    ***
    // The time the application gets to start or to finish a command.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    #endregion

    #region *** Fields       ***
    // Collects both output streams in the order the lines arrive.
    private readonly ConcurrentQueue<string> _lines = new();

    // Owned by this instance and ended by Dispose.
    private readonly Process _process;
    #endregion

    #region *** Constructors ***
    // Starts a process and collects what it writes.
    private FixtureProcess(ProcessStartInfo startInfo, string title)
    {
        Title = title;
        startInfo.CreateNoWindow = true;
        startInfo.RedirectStandardError = true;
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.UseShellExecute = false;
        _process = Process.Start(startInfo);
        _process.ErrorDataReceived += (_, e) => AddLine(e.Data);
        _process.OutputDataReceived += (_, e) => AddLine(e.Data);
        _process.BeginErrorReadLine();
        _process.BeginOutputReadLine();
    }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets a value indicating whether the application ended.
    /// </summary>
    public bool HasExited => _process.HasExited;

    /// <summary>
    /// Gets every line the application wrote so far.
    /// </summary>
    public string[] Lines => [.. _lines];

    /// <summary>
    /// Gets the identifier of the process.
    /// </summary>
    public int ProcessId => _process.Id;

    /// <summary>
    /// Gets the title of the window, which is unique.
    /// </summary>
    public string Title { get; }
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public void Dispose()
    {
        // End the application whatever the test left behind.
        _process.Kill(entireProcessTree: true);
        _process.Dispose();
    }

    /// <summary>
    /// Starts the application and waits until its window is open.
    /// </summary>
    /// <param name="javaPath">The Java program.</param>
    /// <returns>The running application.</returns>
    public static async Task<FixtureProcess> StartAsync(string javaPath)
    {
        var title = NewTitle();
        var startInfo = new ProcessStartInfo(javaPath);

        // Keep the heap small, because several JVMs run at the same time.
        foreach (var argument in JavaTestEnvironment.MemoryArguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.ArgumentList.Add("-jar");
        startInfo.ArgumentList.Add(JavaTestEnvironment.FixturePath);
        startInfo.ArgumentList.Add(title);

        return await StartAsync(startInfo, title);
    }

    /// <summary>
    /// Starts the application with a prepared command and waits until its window is open.
    /// </summary>
    /// <param name="startInfo">The command.</param>
    /// <param name="title">The title the command gives the window.</param>
    /// <returns>The running application.</returns>
    public static async Task<FixtureProcess> StartAsync(ProcessStartInfo startInfo, string title)
    {
        var fixture = new FixtureProcess(startInfo, title);

        // Wait for the first line, so no test talks to an application without a window.
        await fixture.WaitForLineAsync("fixture started");

        return fixture;
    }

    /// <summary>
    /// Creates the options that attach to this application: by title on Windows, and by process elsewhere.
    /// </summary>
    /// <returns>The options.</returns>
    public SwingAttachOptionsModel NewAttachOptions()
    {
        return OperatingSystem.IsWindows()
            ? new SwingAttachOptionsModel { WindowTitle = Title }
            : new SwingAttachOptionsModel { ProcessId = ProcessId };
    }

    /// <summary>
    /// Creates a title no other test uses, so a test never attaches to a foreign application.
    /// </summary>
    /// <returns>The title.</returns>
    public static string NewTitle()
    {
        return $"Fixture {Guid.NewGuid():N}";
    }

    /// <summary>
    /// Sends a command and waits for its answer.
    /// </summary>
    /// <param name="command">The command of the test application.</param>
    /// <param name="answer">The line that ends the command.</param>
    /// <returns>A task that completes with the answer.</returns>
    public async Task SendAsync(string command, string answer)
    {
        // Send the command and wait for its answer, so the test goes on only after the application did it.
        await _process.StandardInput.WriteLineAsync(command);
        await _process.StandardInput.FlushAsync();
        await WaitForLineAsync(answer);
    }

    // Keeps a line; the end of a stream arrives as null.
    private void AddLine(string line)
    {
        // The last event has no line and only says that the output ended.
        if (line is not null)
        {
            _lines.Enqueue(line);
        }
    }

    // Polls the collected output until the line arrives.
    private async Task WaitForLineAsync(string line)
    {
        var watch = Stopwatch.StartNew();

        // Look again until the line is there, because the output arrives on another thread.
        while (!_lines.Contains(line))
        {
            // Fail with the whole output, because it holds the only reason.
            if (watch.Elapsed > Timeout)
            {
                var message = $"No line '{line}' arrived. The output is: {string.Join(" | ", _lines)}";
                throw new TimeoutException(message);
            }

            await Task.Delay(millisecondsDelay: 20);
        }
    }
    #endregion
}
