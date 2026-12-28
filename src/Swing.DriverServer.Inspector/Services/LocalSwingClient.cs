using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Inspects an application on this computer with the driver code inside the inspector, so no server is needed.
/// </summary>
/// <param name="sessions">The sessions of the inspector. Owned by the application.</param>
/// <param name="session">The open session of the application.</param>
/// <param name="name">The name for the source selector.</param>
public sealed class LocalSwingClient(
    SessionsRepository sessions,
    SwingSession session,
    string name
) : ISwingClient
{
    #region *** Fields       ***
    // Finds and operates the controls.
    private readonly ElementsRepository _elements = new(sessions);

    // Knows the open windows and the current one.
    private readonly WindowsRepository _windows = new(sessions);
    #endregion

    #region *** Properties   ***
    /// <inheritdoc />
    public string DisplayName { get; } = name;

    /// <inheritdoc />
    public SourceFeatures Features { get; } = new()
    {
        HasDesktopOverlay = true
    };

    /// <inheritdoc />
    public bool IsOwner => true;

    /// <inheritdoc />
    public int ProcessId => session.Application.Agent.ProcessId;

    // Combines both, because a control command can need the current window.
    private ControlsRepository Controls => new(sessions, _windows);
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public Task ClearElementAsync(string element)
    {
        return _elements.ClearElementAsync(session.Id, element, CancellationToken.None);
    }

    /// <summary>
    /// Leaves the application. It keeps running, because the inspector only attached to it.
    /// </summary>
    /// <returns>A task that ends when the agent is disconnected.</returns>
    public async ValueTask DisposeAsync()
    {
        if (sessions.Sessions.Contains(session.Id))
        {
            await sessions.RemoveSessionAsync(session.Id).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<string> FindElementAtAsync(SwingPointModel point)
    {
        try
        {
            var node = await Controls
                .GetElementAtAsync(session.Id, point, CancellationToken.None)
                .ConfigureAwait(false);

            return node.Reference;
        }
        catch (SwingDriverException e) when (e.Error == WebDriverErrorCodes.NoSuchElement)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> FindElementsAsync(LocatorModel locator)
    {
        var nodes = await _elements
            .FindElementsAsync(session.Id, parent: null, locator, CancellationToken.None)
            .ConfigureAwait(false);

        return [.. nodes.Select(i => i.Reference)];
    }

    /// <inheritdoc />
    public async Task<string> FindItemAsync(string element, string text)
    {
        var item = new SwingItemModel
        {
            Text = text
        };
        var node = await Controls
            .FindItemAsync(session.Id, element, item, CancellationToken.None)
            .ConfigureAwait(false);

        return node.Reference;
    }

    /// <inheritdoc />
    public async Task<string> GetAttributeAsync(string element, string name)
    {
        var node = await _elements
            .GetElementAsync(session.Id, element, CancellationToken.None)
            .ConfigureAwait(false);

        return SwingNodeAttributes.GetAttribute(node, name);
    }

    /// <inheritdoc />
    public Task<XDocument> GetDocumentAsync()
    {
        return _elements.GetDocumentAsync(session.Id, element: null, CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task<string> GetWindowAsync()
    {
        var window = await _windows
            .GetWindowAsync(session.Id, CancellationToken.None)
            .ConfigureAwait(false);

        return window.Reference;
    }

    /// <inheritdoc />
    public Task InvokeClickAsync(string element)
    {
        return _elements.InvokeClickAsync(session.Id, element, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task InvokeCommandAsync(string element, string command)
    {
        return command == ActionCatalog.Expand
            ? Controls.SetExpandedAsync(session.Id, element, model: null, CancellationToken.None)
            : Controls.InvokeMethodAsync(session.Id, element, command, CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task<string> InvokeMemberAsync(string element, MemberInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(argument: invocation);

        // Convert the values as a request would, because the driver reads them as JSON.
        var values = invocation.Arguments
            .Select(i => JsonSerializer.SerializeToElement(i))
            .ToArray();

        if (invocation.Kind == MemberInvocation.Method)
        {
            var call = new SwingCallModel
            {
                Arguments = values,
                Member = invocation.Name
            };
            var result = await Controls
                .InvokeMemberAsync(session.Id, element, call, CancellationToken.None)
                .ConfigureAwait(false);

            return ConvertToText(result);
        }

        var property = new SwingPropertyModel
        {
            Name = invocation.Name,
            Value = invocation.Kind == MemberInvocation.SetProperty
                ? values.FirstOrDefault()
                : null
        };
        var value = await Controls
            .InvokePropertyAsync(session.Id, element, property, CancellationToken.None)
            .ConfigureAwait(false);

        return ConvertToText(value);
    }

    /// <inheritdoc />
    public Task InvokeMenuAsync(string[] path)
    {
        var model = new SwingPathModel
        {
            Path = path
        };

        return Controls.InvokeMenuAsync(session.Id, element: null, model, CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task<byte[]> NewScreenshotAsync()
    {
        var window = await GetWindowAsync().ConfigureAwait(false);
        var image = await _elements
            .NewScreenshotAsync(session.Id, window, CancellationToken.None)
            .ConfigureAwait(false);

        return Convert.FromBase64String(image);
    }

    /// <inheritdoc />
    public Task SendTextAsync(string element, string text)
    {
        var model = new ElementValueModel
        {
            Text = text
        };

        return _elements.SendTextAsync(session.Id, element, model, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task SetMaximizedAsync()
    {
        return _windows.SetMaximizedAsync(session.Id, CancellationToken.None);
    }

    /// <inheritdoc />
    public Task SwitchWindowAsync(string window)
    {
        var model = new WindowHandleModel
        {
            Handle = window
        };

        return _windows.SwitchWindowAsync(session.Id, model, CancellationToken.None);
    }

    // Shows a result the same way a driver session does.
    private static string ConvertToText(object value)
    {
        return value is null or JsonElement { ValueKind: JsonValueKind.Null }
            ? "(null)"
            : Convert.ToString(value, CultureInfo.InvariantCulture);
    }
    #endregion
}
