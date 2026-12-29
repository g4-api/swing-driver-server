using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Lists the Swing applications on this computer and opens the one the user chose.
/// </summary>
/// <remarks>
/// Listing loads nothing into an application. The agent is loaded by <see cref="ConnectAsync"/> only, and it stays in
/// the application until that ends, because Java cannot unload it.
/// </remarks>
/// <param name="host">Finds the applications and attaches to them.</param>
public sealed class LocalApplications(ISwingApplicationHost host) : IAsyncDisposable
{
    #region *** Fields       ***
    // Holds the sessions of the inspector itself, with shorter limits than a server because a person waits.
    private readonly SessionsRepository _sessions = new(
        host,
        new SwingDriverSettings
        {
            CommandTimeoutMilliseconds = 15000,
            StartTimeoutMilliseconds = 30000
        }
    );
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Loads the agent into an application and opens a session with it.
    /// </summary>
    /// <param name="option">The application the user chose.</param>
    /// <returns>The client of the session.</returns>
    public async Task<ISwingClient> ConnectAsync(ApplicationOption option)
    {
        ArgumentNullException.ThrowIfNull(argument: option);

        var options = new SwingOptionsModel
        {
            Attach = new SwingAttachOptionsModel
            {
                ProcessId = option.Application.ProcessId
            }
        };
        var model = new NewSessionModel
        {
            Capabilities = new CapabilitiesModel
            {
                AlwaysMatch = new Dictionary<string, JsonElement>
                {
                    [SwingOptionsModel.CapabilityName] = JsonSerializer.SerializeToElement(options)
                }
            }
        };
        var session = await _sessions
            .NewSessionAsync(model, CancellationToken.None)
            .ConfigureAwait(false);

        return new LocalSwingClient(_sessions, session, option.Display);
    }

    /// <summary>
    /// Leaves every application. They keep running.
    /// </summary>
    /// <returns>A task that ends when the agents are disconnected.</returns>
    public ValueTask DisposeAsync()
    {
        return _sessions.DisposeAsync();
    }

    /// <summary>
    /// Lists the running Swing applications.
    /// </summary>
    /// <returns>The applications for a picker. Empty without Java.</returns>
    public async Task<IReadOnlyList<ApplicationOption>> GetApplicationsAsync()
    {
        var applications = await host
            .GetApplicationsAsync(CancellationToken.None)
            .ConfigureAwait(false);

        return [.. applications.Select(i => new ApplicationOption(i))];
    }

    /// <summary>
    /// Reads the agent settings next to the program.
    /// </summary>
    /// <param name="path">The settings file, which has the format of the driver server.</param>
    /// <returns>The settings, or the defaults when the file has none.</returns>
    public static SwingAgentSettings ReadSettings(string path)
    {
        if (!File.Exists(path))
        {
            return new SwingAgentSettings();
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));

        return document.RootElement.TryGetProperty("SwingAgent", out var section)
            ? section.Deserialize<SwingAgentSettings>()
            : new SwingAgentSettings();
    }
    #endregion
}
