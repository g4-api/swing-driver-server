using System;
using System.Threading;
using System.Threading.Tasks;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Talks to the agent inside one application.
/// </summary>
public interface ISwingAgent : IDisposable
{
    #region *** Events       ***
    /// <summary>
    /// Occurs for every recorded step, in the order the user did them. Raised on the thread that reads the
    /// connection, so a handler must return quickly and must not wait for an answer of this agent.
    /// </summary>
    event EventHandler<SwingStepEventArgs> StepRecorded;
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the architecture of the JVM, such as <c>amd64</c> or <c>x86</c>.
    /// </summary>
    string Architecture { get; }

    /// <summary>
    /// Gets a value indicating whether the application still answers. Once false, it stays false.
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// Gets the Java version of the application.
    /// </summary>
    string JavaVersion { get; }

    /// <summary>
    /// Gets the identifier of the process the agent runs in.
    /// </summary>
    int ProcessId { get; }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Calls a method of the agent and waits for its result.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="method">The method, one of <see cref="SwingAgentMethods"/>.</param>
    /// <param name="parameters">The parameters as an object with one property each, or null.</param>
    /// <param name="timeout">The time the application gets for the work.</param>
    /// <param name="cancellationToken">Stops the wait. The application can still finish the work.</param>
    /// <returns>The result.</returns>
    /// <exception cref="SwingDriverException">The work failed, took too long, or the application ended.</exception>
    Task<T> InvokeAsync<T>(
        string method,
        object parameters,
        TimeSpan timeout,
        CancellationToken cancellationToken
    );
    #endregion
}
