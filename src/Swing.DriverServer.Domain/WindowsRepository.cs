using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Reads and switches the windows of a session.
/// </summary>
/// <param name="sessions">The open sessions.</param>
public class WindowsRepository(SessionsRepository sessions)
{
    #region *** Methods      ***
    /// <summary>
    /// Returns the current window of a session.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The window. Its reference is the handle.</returns>
    /// <exception cref="SwingDriverException">The window was closed.</exception>
    public async Task<SwingNodeModel> GetWindowAsync(
        string session,
        CancellationToken cancellationToken
    )
    {
        var reference = sessions.GetSession(session).WindowReference;

        // Look for the current window among the open ones, because the application can close it at any time.
        var windows = await GetWindowsAsync(session, cancellationToken).ConfigureAwait(false);

        return windows.FirstOrDefault(i => i.Reference == reference)
            ?? throw NewWindowException("The current window was closed. Switch to another one.");
    }

    /// <summary>
    /// Returns the open windows of a session.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The windows in the order the application created them.</returns>
    public async Task<IReadOnlyList<SwingNodeModel>> GetWindowsAsync(
        string session,
        CancellationToken cancellationToken
    )
    {
        return await sessions
            .GetSession(session)
            .InvokeAsync<SwingNodeModel[]>(
                SwingAgentMethods.GetWindows,
                parameters: null,
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Closes the current window the way its close button does.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The windows that are still open. The closed one is among them when the application kept it.</returns>
    public async Task<IReadOnlyList<SwingNodeModel>> RemoveWindowAsync(
        string session,
        CancellationToken cancellationToken
    )
    {
        // Find the window first, so a closed one gets its own error.
        var window = await GetWindowAsync(session, cancellationToken).ConfigureAwait(false);

        // Closing the last window can end the application, and then no list can be read.
        try
        {
            await InvokeAsync(
                session,
                SwingAgentMethods.Close,
                window.Reference,
                cancellationToken
            ).ConfigureAwait(false);

            return await GetWindowsAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (SwingDriverException e) when (e.ErrorKind == SwingErrorKinds.ApplicationClosed)
        {
            // Many applications end with their last window, so nothing is left to list.
            return [];
        }
    }

    /// <summary>
    /// Maximizes the current window.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The window afterwards.</returns>
    public async Task<SwingNodeModel> SetMaximizedAsync(
        string session,
        CancellationToken cancellationToken
    )
    {
        // Find the window first, so a closed one gets its own error.
        var window = await GetWindowAsync(session, cancellationToken).ConfigureAwait(false);
        await InvokeAsync(
            session,
            SwingAgentMethods.Maximize,
            window.Reference,
            cancellationToken
        ).ConfigureAwait(false);

        // Read it again, because the size changed.
        return await GetWindowAsync(session, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes a window the current one and brings it to the front.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="model">The handle or the exact title.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the window is the current one.</returns>
    /// <exception cref="SwingDriverException">The request names no window, or no open window matches.</exception>
    public async Task SwitchWindowAsync(
        string session,
        WindowHandleModel model,
        CancellationToken cancellationToken
    )
    {
        var target = model?.Handle ?? model?.Name;

        // Refuse an empty target, because it matches a window without a title.
        if (string.IsNullOrWhiteSpace(target))
        {
            const string message = "The request requires the handle or the title of a window.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        // A handle is unique and wins over a window that has it as its title.
        var windows = await GetWindowsAsync(session, cancellationToken).ConfigureAwait(false);
        var window = windows.FirstOrDefault(i => i.Reference == target)
            ?? windows.FirstOrDefault(i => string.Equals(i.Text, target, StringComparison.Ordinal))
            ?? throw NewWindowException($"No open window has the handle or the title '{target}'.");

        // Bring it to the front, as a user does who switches to it.
        await InvokeAsync(
            session,
            SwingAgentMethods.Activate,
            window.Reference,
            cancellationToken
        ).ConfigureAwait(false);
        sessions.GetSession(session).WindowReference = window.Reference;
    }

    // Reports a window that is not open.
    private static SwingDriverException NewWindowException(string message)
    {
        return new SwingDriverException(WebDriverErrorCodes.NoSuchWindow, errorKind: null, message);
    }

    // Calls a method that acts on one window and returns nothing.
    private Task<object> InvokeAsync(
        string session,
        string method,
        string reference,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, string>
        {
            ["ref"] = reference
        };

        return sessions.GetSession(session).InvokeAsync<object>(
            method,
            parameters,
            cancellationToken
        );
    }
    #endregion
}
