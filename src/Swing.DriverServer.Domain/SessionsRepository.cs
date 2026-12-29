using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Creates, finds and ends sessions. Disposing it ends all of them, so a server that stops leaves no application
/// behind that it started.
/// </summary>
/// <param name="host">Starts applications and attaches to them.</param>
/// <param name="settings">The time limits.</param>
public sealed class SessionsRepository(
    ISwingApplicationHost host,
    SwingDriverSettings settings
) : IAsyncDisposable
{
    #region *** Constants    ***
    // Refuses unknown members, because a misspelled option would otherwise be ignored without a word.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    // The pause between two looks for the first window.
    private static readonly TimeSpan WindowPollInterval = TimeSpan.FromMilliseconds(100);
    #endregion

    #region *** Fields       ***
    // The open sessions by identifier.
    private readonly ConcurrentDictionary<string, SwingSession> _sessions = new();
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the identifiers of the open sessions.
    /// </summary>
    public IReadOnlyCollection<string> Sessions => [.. _sessions.Keys];
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var id in Sessions)
        {
            await RemoveSessionAsync(id).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Returns an open session.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The session.</returns>
    /// <exception cref="SwingDriverException">No such session is open.</exception>
    public SwingSession GetSession(string id)
    {
        if (id is not null && _sessions.TryGetValue(id, out var session))
        {
            return session;
        }

        var message = $"The session '{id}' does not exist or has ended.";
        throw new SwingDriverException(
            WebDriverErrorCodes.InvalidSessionId,
            errorKind: null,
            message
        );
    }

    /// <summary>
    /// Starts or finds the application of the capabilities and opens a session for it.
    /// </summary>
    /// <param name="model">The capabilities of the client.</param>
    /// <param name="cancellationToken">Stops the wait and ends an application that was started.</param>
    /// <returns>The session, whose current window is the first one that opened.</returns>
    /// <exception cref="SwingDriverException">The options are not valid, or the application does not connect.</exception>
    public async Task<SwingSession> NewSessionAsync(
        NewSessionModel model,
        CancellationToken cancellationToken
    )
    {
        // Check the options before anything starts.
        var options = GetOptions(model);
        AssertOptions(options);

        var watch = Stopwatch.StartNew();
        var timeout = TimeSpan.FromMilliseconds(options.StartTimeout ?? settings.StartTimeoutMilliseconds);
        var application = options.Attach is null
            ? await host.StartApplicationAsync(
                options,
                timeout,
                cancellationToken
            ).ConfigureAwait(false)
            : await host.ConnectApplicationAsync(
                options.Attach,
                timeout,
                cancellationToken
            ).ConfigureAwait(false);
        var commandTimeout = TimeSpan.FromMilliseconds(settings.CommandTimeoutMilliseconds);
        var session = new SwingSession(application, options, commandTimeout);

        try
        {
            // Wait for a window, so the first locator of a client does not search an application without one.
            var remaining = timeout - watch.Elapsed;
            session.WindowReference = await WaitWindowAsync(
                session,
                remaining,
                cancellationToken
            ).ConfigureAwait(false);
        }
        catch
        {
            // The client gets no session it could end, so end the application here.
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _sessions[session.Id] = session;

        return session;
    }

    /// <summary>
    /// Ends a session, and its application when the driver started it.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <returns>A task that completes when the application is gone.</returns>
    /// <exception cref="SwingDriverException">No such session is open.</exception>
    public async Task RemoveSessionAsync(string id)
    {
        // Take the session out first, so two requests at the same time end it once.
        if (id is null || !_sessions.TryRemove(id, out var session))
        {
            session = GetSession(id);
        }

        await session.DisposeAsync().ConfigureAwait(false);
    }

    // Refuses options that name no application or two.
    private static void AssertOptions(SwingOptionsModel options)
    {
        var isLaunch = !string.IsNullOrWhiteSpace(options.App) || options.JavaArguments is { Length: > 0 };
        var isAttach = options.Attach is not null;

        if (isLaunch == isAttach)
        {
            var message = isLaunch
                ? "The swing:options capability starts an application or attaches to one, not both."
                : "The swing:options capability requires app or javaArguments to start an application, or attach.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        if (options.StartTimeout is <= 0)
        {
            const string message = "The startTimeout must be a positive number of milliseconds.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }
    }

    // Reads swing:options from the capabilities that always apply, or else from the first alternative.
    private static SwingOptionsModel GetOptions(NewSessionModel model)
    {
        var alwaysMatch = model?.Capabilities?.AlwaysMatch;
        var firstMatch = model?.Capabilities?.FirstMatch?.FirstOrDefault();
        var element = FindOptions(alwaysMatch) ?? FindOptions(firstMatch);

        if (element is null)
        {
            const string message = "The capabilities contain no swing:options.";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }

        try
        {
            return element.Value.Deserialize<SwingOptionsModel>(JsonOptions);
        }
        catch (JsonException e)
        {
            var message = $"The swing:options capability is not valid. {e.Message}";
            throw new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            );
        }
    }

    // Finds the capability in one group; a null value counts as not set.
    private static JsonElement? FindOptions(Dictionary<string, JsonElement> capabilities)
    {
        if (capabilities is null || !capabilities.TryGetValue(
            SwingOptionsModel.CapabilityName,
            out var element
        ))
        {
            return null;
        }

        return element.ValueKind == JsonValueKind.Null
            ? null
            : element;
    }

    // Asks for the windows until there is one, and returns the reference of the first.
    private static async Task<string> WaitWindowAsync(
        SwingSession session,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        var watch = Stopwatch.StartNew();

        while (true)
        {
            var windows = await session
                .InvokeAsync<SwingNodeModel[]>(
                    SwingAgentMethods.GetWindows,
                    parameters: null,
                    cancellationToken
                )
                .ConfigureAwait(false);

            if (windows.Length > 0)
            {
                return windows[0].Reference;
            }

            if (watch.Elapsed > timeout)
            {
                throw new SwingDriverException(
                    WebDriverErrorCodes.SessionNotCreated,
                    SwingErrorKinds.NoWindow,
                    message: "The application opened no window in time."
                );
            }

            await Task.Delay(WindowPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }
    #endregion
}
