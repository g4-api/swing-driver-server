using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;

using Swing.DriverServer.Domain;

namespace Swing.DriverServer.Agents;

/// <summary>
/// Holds a connected application and, when the driver started it, its processes.
/// </summary>
/// <param name="agent">The agent. This instance disposes it.</param>
/// <param name="process">The process the driver started, or null for an application that was already running.</param>
internal sealed class SwingApplication(ISwingAgent agent, Process process) : ISwingApplication
{
    #region *** Constants    ***
    // The time a killed process gets to disappear before the session is reported as deleted.
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(5);
    #endregion

    #region *** Properties   ***
    /// <inheritdoc />
    public ISwingAgent Agent { get; } = agent;

    /// <inheritdoc />
    public bool IsOwned => process is not null;
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Remember whether the JVM still ran: afterwards its process identifier can belong to another program.
        var isRunning = Agent.IsConnected;
        Agent.Dispose();

        // An application that was already running belongs to the user.
        if (process is null)
        {
            return;
        }

        // A launcher can end after it started the JVM, so end the JVM of the agent as well as the started process.
        if (isRunning && Agent.ProcessId != process.Id)
        {
            using var machine = GetProcess(Agent.ProcessId);
            await StopProcessAsync(machine).ConfigureAwait(false);
        }

        await StopProcessAsync(process).ConfigureAwait(false);
        process.Dispose();
    }

    /// <summary>
    /// Ends a process and everything it started. A process that is already gone is fine.
    /// </summary>
    /// <param name="process">The process, or null.</param>
    /// <returns>A task that completes when the process is gone or did not end in time.</returns>
    public static async Task StopProcessAsync(Process process)
    {
        if (process is null)
        {
            return;
        }

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException)
        {
            // A part of the tree ended on its own meanwhile. The wait below still covers the process itself.
        }

        try
        {
            await process.WaitForExitAsync().WaitAsync(ExitTimeout).ConfigureAwait(false);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or TimeoutException)
        {
            // The system still cleans up, or does not let us watch the process. Neither may fail the end of a session.
        }
    }

    // Opens a process by identifier, or returns null when it is gone.
    private static Process GetProcess(int processId)
    {
        try
        {
            return Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
    #endregion
}
