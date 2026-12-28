using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Inspects an application through a driver server, which can run on another computer.
/// </summary>
/// <remarks>
/// The client starts without a session. <see cref="NewSessionAsync"/> creates one and owns it;
/// <see cref="ConnectSessionAsync"/> joins one that belongs to somebody else, which is never ended here.
/// </remarks>
public sealed class SwingDriverClient : ISwingClient
{
    #region *** Constants    ***
    /// <summary>
    /// The address of a driver with the default port on this computer.
    /// </summary>
    public const string DefaultDriverUrl = "http://localhost:5557/wd/hub";

    // The member that marks an object as an element for every W3C client.
    private const string ElementKey = "element-6066-11e4-a52e-4f735466cecf";

    // The part of the capabilities that describes the running application.
    private const string ApplicationKey = "swing:application";

    // Uses the same names as the driver and leaves out what is not set.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    // The time a request gets. Starting an application is the slowest one.
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(90);
    #endregion

    #region *** Fields       ***
    // Sends the requests. The base address ends with a slash, so the routes are added to it.
    private readonly HttpClient _client;

    // Set when the session is ended, so it is not ended twice.
    private int _isEnded;
    #endregion

    #region *** Constructors ***
    /// <summary>
    /// Initializes a new instance for the address of a driver.
    /// </summary>
    /// <param name="driverUrl">The address, with or without <c>/wd/hub</c>.</param>
    public SwingDriverClient(string driverUrl)
    {
        _client = new HttpClient
        {
            BaseAddress = ConvertToBaseAddress(driverUrl),
            Timeout = RequestTimeout
        };
    }
    #endregion

    #region *** Properties   ***
    /// <inheritdoc />
    public string DisplayName => $"Session {SessionId?[..Math.Min(8, SessionId.Length)]} @ {_client.BaseAddress.Authority}";

    /// <inheritdoc />
    public SourceFeatures Features => new()
    {
        // The coordinates and the process mean something here only when the driver runs on this desktop.
        HasDesktopOverlay = _client.BaseAddress.IsLoopback && ProcessId != 0,
        HasScreenCanvas = true
    };

    /// <inheritdoc />
    public bool IsOwner { get; private set; }

    /// <inheritdoc />
    public int ProcessId { get; private set; }

    /// <summary>
    /// Gets the session, or null before there is one.
    /// </summary>
    public string SessionId { get; private set; }
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public Task ClearElementAsync(string element)
    {
        return SendElementAsync(element, "clear", body: null);
    }

    /// <summary>
    /// Joins an open session. It is not ended when the inspector leaves.
    /// </summary>
    /// <param name="session">The session identifier.</param>
    /// <returns>A task that ends when the session answered.</returns>
    public async Task ConnectSessionAsync(string session)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(argument: session);
        var value = await SendAsync(
            HttpMethod.Get,
            $"session/{Uri.EscapeDataString(session)}",
            body: null
        ).ConfigureAwait(false);
        SetSession(value, isOwner: false);
    }

    /// <summary>
    /// Ends the session when the inspector created it, and closes the connection.
    /// </summary>
    /// <returns>A task that ends when the driver answered.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isEnded, 1) != 0)
        {
            return;
        }

        try
        {
            if (IsOwner)
            {
                await SendSessionAsync(
                    HttpMethod.Delete,
                    string.Empty,
                    body: null
                ).ConfigureAwait(false);
            }
        }
        finally
        {
            _client.Dispose();
        }
    }

    /// <inheritdoc />
    public async Task<string> FindElementAtAsync(SwingPointModel point)
    {
        try
        {
            return GetReference(await SendSessionAsync(
                HttpMethod.Post,
                "/swing/element/at",
                point
            ).ConfigureAwait(false));
        }
        catch (SwingDriverException e) when (e.Error == WebDriverErrorCodes.NoSuchElement)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> FindElementsAsync(LocatorModel locator)
    {
        var value = await SendSessionAsync(
            HttpMethod.Post,
            "/elements",
            locator
        ).ConfigureAwait(false);

        return [.. value.EnumerateArray().Select(GetReference)];
    }

    /// <inheritdoc />
    public async Task<string> FindItemAsync(string element, string text)
    {
        var item = new SwingItemModel
        {
            Text = text
        };

        return GetReference(await SendSwingAsync(element, "item", item).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<string> GetAttributeAsync(string element, string name)
    {
        var value = await SendSessionAsync(
            HttpMethod.Get,
            $"/element/{element}/attribute/{Uri.EscapeDataString(name)}",
            body: null
        ).ConfigureAwait(false);

        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    /// <inheritdoc />
    public async Task<XDocument> GetDocumentAsync()
    {
        var value = await SendSessionAsync(
            HttpMethod.Get,
            "/source",
            body: null
        ).ConfigureAwait(false);

        return XDocument.Parse(value.GetString());
    }

    /// <summary>
    /// Lists the open sessions of the driver.
    /// </summary>
    /// <returns>The session identifiers.</returns>
    public async Task<IReadOnlyList<string>> GetSessionsAsync()
    {
        var value = await SendAsync(HttpMethod.Get, "status", body: null).ConfigureAwait(false);

        return value.TryGetProperty("sessions", out var sessions)
            ? [.. sessions.EnumerateArray().Select(i => i.GetString())]
            : [];
    }

    /// <inheritdoc />
    public async Task<string> GetWindowAsync()
    {
        var value = await SendSessionAsync(
            HttpMethod.Get,
            "/window",
            body: null
        ).ConfigureAwait(false);

        return value.GetString();
    }

    /// <inheritdoc />
    public Task InvokeClickAsync(string element)
    {
        return SendElementAsync(element, "click", body: null);
    }

    /// <inheritdoc />
    public Task InvokeCommandAsync(string element, string command)
    {
        return SendSwingAsync(element, command, body: null);
    }

    /// <inheritdoc />
    public async Task<string> InvokeMemberAsync(string element, MemberInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(argument: invocation);
        var isMethod = invocation.Kind == MemberInvocation.Method;

        // Only a write has a value. Without one the driver reads the property.
        var newValue = invocation.Kind == MemberInvocation.SetProperty
            ? invocation.Arguments.FirstOrDefault()
            : null;
        object body = isMethod
            ? new
            {
                member = invocation.Name,
                arguments = invocation.Arguments
            }
            : new
            {
                name = invocation.Name,
                value = newValue
            };
        var command = isMethod
            ? "call"
            : "property";
        var value = await SendSwingAsync(element, command, body).ConfigureAwait(false);

        return value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            ? "(null)"
            : $"{value}";
    }

    /// <inheritdoc />
    public Task InvokeMenuAsync(string[] path)
    {
        var model = new SwingPathModel
        {
            Path = path
        };

        return SendSessionAsync(HttpMethod.Post, "/swing/menu", model);
    }

    /// <inheritdoc />
    public async Task<byte[]> NewScreenshotAsync()
    {
        var value = await SendSessionAsync(
            HttpMethod.Get,
            "/screenshot",
            body: null
        ).ConfigureAwait(false);

        return Convert.FromBase64String(value.GetString());
    }

    /// <summary>
    /// Creates a session, which the inspector ends when it leaves.
    /// </summary>
    /// <param name="capabilities">The capabilities that always apply.</param>
    /// <returns>A task that ends when the application is ready.</returns>
    public async Task NewSessionAsync(JsonObject capabilities)
    {
        ArgumentNullException.ThrowIfNull(argument: capabilities);
        var body = new JsonObject
        {
            ["capabilities"] = new JsonObject
            {
                ["alwaysMatch"] = capabilities.DeepClone()
            }
        };
        var value = await SendAsync(HttpMethod.Post, "session", body).ConfigureAwait(false);
        SetSession(value, isOwner: true);
    }

    /// <inheritdoc />
    public Task SendTextAsync(string element, string text)
    {
        var model = new ElementValueModel
        {
            Text = text
        };

        return SendElementAsync(element, "value", model);
    }

    /// <inheritdoc />
    public Task SetMaximizedAsync()
    {
        return SendSessionAsync(HttpMethod.Post, "/window/maximize", body: null);
    }

    /// <inheritdoc />
    public Task SwitchWindowAsync(string window)
    {
        var model = new WindowHandleModel
        {
            Handle = window
        };

        return SendSessionAsync(HttpMethod.Post, "/window", model);
    }

    // Requires an HTTP address and ends it with a slash, or else the last part would be replaced by a route.
    private static Uri ConvertToBaseAddress(string driverUrl)
    {
        var isValid = Uri.TryCreate(
            driverUrl?.Trim(),
            UriKind.Absolute,
            out var address
        )
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);

        if (!isValid)
        {
            var message = $"'{driverUrl}' is not an HTTP address, such as {DefaultDriverUrl}.";
            throw new ArgumentException(message, nameof(driverUrl));
        }

        return new Uri($"{address.AbsoluteUri.TrimEnd('/')}/");
    }

    // Reads the reference out of a W3C element.
    private static string GetReference(JsonElement element)
    {
        return element.GetProperty(ElementKey).GetString();
    }

    // Turns an error of the driver back into the exception that the driver code throws.
    private static SwingDriverException NewException(int status, JsonElement value)
    {
        var error = ReadText(value, "error") ?? WebDriverErrorCodes.UnknownError;
        var message = ReadText(
            value,
            "message"
        ) ?? $"The driver answered with HTTP status {status}.";
        var hasData = value.ValueKind == JsonValueKind.Object && value.TryGetProperty(
            "data",
            out _
        );
        var errorKind = hasData
            ? ReadText(value.GetProperty("data"), SwingErrorKinds.DataKey)
            : null;

        return new SwingDriverException(error, errorKind, message);

        // Reads a text member; another program behind the address can answer with any shape.
        static string ReadText(JsonElement element, string name)
        {
            var isObject = element.ValueKind == JsonValueKind.Object;

            if (!isObject || !element.TryGetProperty(name, out var member))
            {
                return null;
            }

            return member.ValueKind == JsonValueKind.String
                ? member.GetString()
                : null;
        }
    }

    // Sends a request and returns its value.
    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null
            ? null
            : JsonContent.Create(
                body,
                body.GetType(),
                mediaType: null,
                JsonOptions
            );

        try
        {
            using var response = await _client.SendAsync(request).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var document = JsonDocument.Parse(text);
            var value = document.RootElement.TryGetProperty("value", out var member)
                ? member.Clone()
                : default;

            return response.IsSuccessStatusCode
                ? value
                : throw NewException((int)response.StatusCode, value);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Name the address, so a wrong port or a stopped driver is easy to see.
            var message = $"The driver at {_client.BaseAddress} did not answer. {e.GetBaseException().Message}";
            throw new SwingDriverException(message, e);
        }
    }

    // Sends a standard command to a control.
    private Task<JsonElement> SendElementAsync(string element, string command, object body)
    {
        return SendSessionAsync(HttpMethod.Post, $"/element/{element}/{command}", body);
    }

    // Sends a command within the session.
    private Task<JsonElement> SendSessionAsync(HttpMethod method, string path, object body)
    {
        return SendAsync(method, $"session/{SessionId}{path}", body);
    }

    // Sends a Swing command to a control.
    private Task<JsonElement> SendSwingAsync(string element, string command, object body)
    {
        return SendSessionAsync(HttpMethod.Post, $"/swing/element/{element}/{command}", body);
    }

    // Keeps the session and the process, which both answers of the driver describe the same way.
    private void SetSession(JsonElement value, bool isOwner)
    {
        SessionId = value.GetProperty("sessionId").GetString();
        IsOwner = isOwner;
        var hasProcess = value.GetProperty("capabilities").TryGetProperty(
            ApplicationKey,
            out var application
        ) && application.TryGetProperty("processId", out _);
        ProcessId = hasProcess
            ? application.GetProperty("processId").GetInt32()
            : 0;
    }
    #endregion
}
