using System;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Holds one WebDriver session: its application and the window that the window routes act on.
/// </summary>
/// <param name="application">The application. The session disposes it.</param>
/// <param name="options">The options the session was created with.</param>
/// <param name="commandTimeout">The time the application gets for one request.</param>
public sealed class SwingSession(
    ISwingApplication application,
    SwingOptionsModel options,
    TimeSpan commandTimeout
) : IAsyncDisposable
{
    #region *** Properties   ***
    /// <summary>
    /// Gets the application.
    /// </summary>
    public ISwingApplication Application { get; } = application;

    /// <summary>
    /// Gets the time the application gets for one request.
    /// </summary>
    public TimeSpan CommandTimeout { get; } = commandTimeout;

    /// <summary>
    /// Gets the identifier the client uses.
    /// </summary>
    public string Id { get; } = $"{Guid.NewGuid()}";

    /// <summary>
    /// Gets the options the session was created with.
    /// </summary>
    public SwingOptionsModel Options { get; } = options;

    /// <summary>
    /// Gets or sets the reference of the current window. The window can be closed meanwhile.
    /// </summary>
    public string WindowReference { get; set; }
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Application.DisposeAsync();
    }

    /// <summary>
    /// Calls the agent with the time limit of the session.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="method">One of <see cref="SwingAgentMethods"/>.</param>
    /// <param name="parameters">The parameters, or null.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The result.</returns>
    public Task<T> InvokeAsync<T>(
        string method,
        object parameters,
        CancellationToken cancellationToken
    )
    {
        return Application.Agent.InvokeAsync<T>(
            method,
            parameters,
            CommandTimeout,
            cancellationToken
        );
    }
    #endregion
}
