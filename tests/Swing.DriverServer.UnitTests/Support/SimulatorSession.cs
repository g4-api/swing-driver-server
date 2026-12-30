using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests.Support;

/// <summary>
/// Runs one screen of the simulator through the routes of the driver, as a client does.
/// </summary>
internal sealed class SimulatorSession : IAsyncDisposable
{
    #region *** Constants    ***
    // The member that marks an object as an element for every W3C client.
    private const string ElementKey = "element-6066-11e4-a52e-4f735466cecf";
    #endregion

    #region *** Fields       ***
    // Calls the server. Owned by the test class.
    private readonly HttpClient _client;

    // The route of the session.
    private readonly string _route;
    #endregion

    #region *** Constructors ***
    // Keeps the session that StartAsync created.
    private SimulatorSession(HttpClient client, string route, int processId)
    {
        _client = client;
        ProcessId = processId;
        _route = route;
    }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the process of the simulator.
    /// </summary>
    public int ProcessId { get; }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Starts the simulator.
    /// </summary>
    /// <param name="client">Calls the server.</param>
    /// <param name="version">The Java version, such as <c>8-x64</c>.</param>
    /// <param name="screen">The first screen.</param>
    /// <param name="look">The look and feel.</param>
    /// <param name="isRealInput">Whether actions use the real mouse. The window is then on the screen.</param>
    /// <returns>The session.</returns>
    public static async Task<SimulatorSession> StartAsync(
        HttpClient client,
        string version,
        string screen,
        string look,
        bool isRealInput
    )
    {
        // End the simulator by itself, so a test that is killed leaves nothing behind.
        List<string> arguments =
        [
            "--screen",
            screen,
            "--look",
            look,
            "--exit-after",
            "60"
        ];

        // Keep the window away from the person at this computer, unless the test needs the real mouse.
        if (!isRealInput)
        {
            arguments.Add("--offscreen");
        }

        var options = new SwingOptionsModel
        {
            App = JavaTestEnvironment.SimulatorPath,
            Arguments = [.. arguments],
            JavaArguments = JavaTestEnvironment.MemoryArguments,
            JavaPath = JavaTestEnvironment.GetJavaPath(version),
            RealInput = isRealInput
        };
        var alwaysMatch = new Dictionary<string, object>
        {
            [SwingOptionsModel.CapabilityName] = options
        };

        // Create the session through the public route, as a client does.
        var created = await SendAsync(
            client,
            HttpMethod.Post,
            "/session",
            new { capabilities = new { alwaysMatch } }
        );

        return new SimulatorSession(
            client,
            $"/session/{created.GetProperty("sessionId").GetString()}",
            created.GetProperty("capabilities").GetProperty("swing:application").GetProperty("processId").GetInt32()
        );
    }

    /// <summary>
    /// Starts the simulator with the G4 look, away from the screen.
    /// </summary>
    /// <param name="client">Calls the server.</param>
    /// <param name="version">The Java version, such as <c>8-x64</c>.</param>
    /// <param name="screen">The first screen.</param>
    /// <returns>The session.</returns>
    public static Task<SimulatorSession> StartAsync(
        HttpClient client,
        string version,
        string screen
    )
    {
        return StartAsync(client, version, screen, look: "g4", isRealInput: false);
    }

    /// <summary>
    /// Clicks the first control an XPath expression finds.
    /// </summary>
    /// <param name="xpath">The expression.</param>
    /// <returns>A task that completes with the click.</returns>
    public async Task InvokeClickAsync(string xpath)
    {
        await SendRequestAsync($"/element/{await FindAsync(xpath)}/click");
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        // Ending the session also ends the simulator, because the driver started it.
        using var response = await _client.DeleteAsync(_route);
    }

    /// <summary>
    /// Finds the first control.
    /// </summary>
    /// <param name="xpath">The expression.</param>
    /// <returns>The reference.</returns>
    public Task<string> FindAsync(string xpath)
    {
        var locator = new LocatorModel
        {
            Using = "xpath",
            Value = xpath
        };

        return GetElementAsync("/element", locator);
    }

    /// <summary>
    /// Reads one attribute.
    /// </summary>
    /// <param name="element">The reference.</param>
    /// <param name="name">The name.</param>
    /// <returns>The value.</returns>
    public async Task<string> GetAttributeAsync(string element, string name)
    {
        return (await GetAsync($"/element/{element}/attribute/{name}")).GetString();
    }

    /// <summary>
    /// Reads a route of the session.
    /// </summary>
    /// <param name="path">The route below the session.</param>
    /// <returns>The value.</returns>
    public Task<JsonElement> GetAsync(string path)
    {
        return SendAsync(_client, HttpMethod.Get, _route + path, body: null);
    }

    /// <summary>
    /// Reads the line that shows what the simulator noticed.
    /// </summary>
    /// <returns>The text.</returns>
    public async Task<string> GetStatusAsync()
    {
        return await GetTextAsync(await FindAsync("//JLabel[@name='status']"));
    }

    /// <summary>
    /// Reads the text of a control.
    /// </summary>
    /// <param name="element">The reference.</param>
    /// <returns>The text.</returns>
    public async Task<string> GetTextAsync(string element)
    {
        return (await GetAsync($"/element/{element}/text")).GetString();
    }

    /// <summary>
    /// Reads the position of a slider or a similar control.
    /// </summary>
    /// <param name="xpath">The expression.</param>
    /// <returns>The position.</returns>
    public async Task<string> GetValueAsync(string xpath)
    {
        return await GetAttributeAsync(await FindAsync(xpath), "value");
    }

    /// <summary>
    /// Clicks a control once with the left button, with the events that a person causes.
    /// </summary>
    /// <param name="xpath">The expression.</param>
    /// <returns>A task that completes with the click.</returns>
    public Task InvokeMouseAsync(string xpath)
    {
        return InvokeMouseAsync(xpath, button: 0, count: 1);
    }

    /// <summary>
    /// Presses a mouse button on a control, with the events that a person causes.
    /// </summary>
    /// <param name="xpath">The expression.</param>
    /// <param name="button">The button: 0 for left and 2 for right.</param>
    /// <param name="count">The number of clicks.</param>
    /// <returns>A task that completes with the clicks.</returns>
    public async Task InvokeMouseAsync(string xpath, int button, int count)
    {
        var origin = NewOrigin(await FindAsync(xpath));
        var move = new
        {
            type = "pointerMove",
            origin,
            x = 0,
            y = 0
        };
        var press = new
        {
            type = "pointerDown",
            button
        };
        var release = new
        {
            type = "pointerUp",
            button
        };
        List<object> actions = [move];

        // Press again for every further click, because Java counts the presses.
        for (var i = 0; i < count; i++)
        {
            actions.Add(press);
            actions.Add(release);
        }

        await SendPointerAsync([.. actions]);
    }

    /// <summary>
    /// Types into the control that has the focus.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>A task that completes with the last key.</returns>
    public Task SendTextAsync(string text)
    {
        var actions = text.SelectMany(i => new object[]
        {
            new
            {
                type = "keyDown",
                value = i.ToString()
            },
            new
            {
                type = "keyUp",
                value = i.ToString()
            }
        });

        return SendKeyActionsAsync([.. actions]);
    }

    /// <summary>
    /// Presses the control key together with another one.
    /// </summary>
    /// <param name="key">The other key.</param>
    /// <returns>A task that completes with the keys.</returns>
    public Task SendShortcutAsync(string key)
    {
        return SendKeyActionsAsync(
            new
            {
                type = "keyDown",
                value = "\uE009"
            },
            new
            {
                type = "keyDown",
                value = key
            },
            new
            {
                type = "keyUp",
                value = key
            },
            new
            {
                type = "keyUp",
                value = "\uE009"
            }
        );
    }

    // Plays the actions of one keyboard.
    private Task<JsonElement> SendKeyActionsAsync(params object[] actions)
    {
        var source = new
        {
            type = "key",
            id = "keyboard",
            actions
        };

        return SendRequestAsync("/actions", new { actions = new[] { source } });
    }

    /// <summary>
    /// Creates the origin of a pointer movement.
    /// </summary>
    /// <param name="element">The reference.</param>
    /// <returns>The origin.</returns>
    public static Dictionary<string, string> NewOrigin(string element)
    {
        return new Dictionary<string, string>
        {
            [ElementKey] = element
        };
    }

    /// <summary>
    /// Sends a request that has to succeed.
    /// </summary>
    /// <param name="path">The route below the session.</param>
    /// <param name="body">The body.</param>
    /// <returns>The value.</returns>
    public Task<JsonElement> SendRequestAsync(string path, object body)
    {
        return SendAsync(_client, HttpMethod.Post, _route + path, body);
    }

    /// <summary>
    /// Sends a request without a body that has to succeed.
    /// </summary>
    /// <param name="path">The route below the session.</param>
    /// <returns>The value.</returns>
    public Task<JsonElement> SendRequestAsync(string path)
    {
        return SendRequestAsync(path, body: null);
    }

    /// <summary>
    /// Sends a request that has to find an element.
    /// </summary>
    /// <param name="path">The route below the session.</param>
    /// <param name="body">The body.</param>
    /// <returns>The reference.</returns>
    public async Task<string> GetElementAsync(string path, object body)
    {
        return (await SendRequestAsync(path, body)).GetProperty(ElementKey).GetString();
    }

    /// <summary>
    /// Sends a request that has to fail.
    /// </summary>
    /// <param name="path">The route below the session.</param>
    /// <param name="body">The body.</param>
    /// <returns>The W3C error code and the message.</returns>
    public async Task<SimulatorError> GetErrorAsync(string path, object body)
    {
        // Read the answer without checking the status, because the caller expects a failure.
        using var response = await _client.PostAsJsonAsync(_route + path, body);
        var document = await response.Content.ReadFromJsonAsync<JsonElement>();
        var value = document.GetProperty("value");

        // Give null instead of an error when the request succeeded, so the test can say so.
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(
            "error",
            out var error
        )
            ? new SimulatorError(error.GetString(), value.GetProperty("message").GetString())
            : throw new InvalidOperationException($"{path} did not fail.");
    }

    /// <summary>
    /// Plays the actions of one mouse.
    /// </summary>
    /// <param name="actions">The actions.</param>
    /// <returns>A task that completes with the actions.</returns>
    public Task SendPointerAsync(params object[] actions)
    {
        return SendRequestAsync(
            "/actions",
            new
            {
                actions = new[] { new
                {
                    type = "pointer",
                    id = "mouse",
                    actions
                } }
            }
        );
    }

    // Sends a request and returns its value. The text of a failure ends up in the test report.
    private static async Task<JsonElement> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        object body
    )
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null
            ? null
            : JsonContent.Create(body);

        // Send the request and keep its text, which explains a failure.
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        // Fail with the request and the answer, so the log shows the reason.
        if (!response.IsSuccessStatusCode)
        {
            var message = $"{method} {path}: {text}";
            throw new InvalidOperationException(message);
        }

        // Copy the value, because the document is released with this method.
        using var document = JsonDocument.Parse(text);

        return document.RootElement.GetProperty("value").Clone();
    }
    #endregion
}

/// <summary>
/// Holds a failure as the driver reports it.
/// </summary>
/// <param name="Error">The W3C error code.</param>
/// <param name="Message">The message for the client.</param>
internal sealed record SimulatorError(string Error, string Message);
