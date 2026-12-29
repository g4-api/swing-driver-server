using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Extensions;
using Swing.DriverServer.Models;
using Swing.DriverServer.UnitTests.Support;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[TestCategory("SwingLive")]
public class SwingDriverLiveTests
{
    // The server of all tests, on a free port. Each test has its own session.
    private static WebApplication _application;

    // Calls the server.
    private static HttpClient _client;

    /// <summary>
    /// Gets or sets the context that carries the cancellation of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    [ClassInitialize]
    public static async Task Initialize(TestContext context)
    {
        // Configure the runtime for 32-bit applications the way a user does.
        var settings = JavaTestEnvironment.NewSettings();
        string[] arguments =
        [
            $"--SwingAgent:AgentDirectory={settings.AgentDirectory}",
            $"--SwingAgent:AttachRuntimeX86={settings.AttachRuntimeX86}"
        ];
        _application = SwingDriverHost.NewApplication(arguments, url: "http://127.0.0.1:0");

        // Start on a free port, so the tests never meet a driver that already runs.
        await _application.StartAsync(context.CancellationToken);
        _client = new HttpClient { BaseAddress = new Uri(_application.Urls.Single()) };
    }

    [ClassCleanup]
    public static async Task Cleanup()
    {
        // Stop the server, which ends every session a failed test left open.
        _client?.Dispose();
        await _application.DisposeAsync();
    }

    [TestMethod(DisplayName = "Verify that typing, clearing and clicking reach the application, a modal dialog does " +
        "not block, and windows, pictures and the document work.")]
    #region *** Data Set ***
    [DataRow("8-x64")]
    [DataRow("8-x86")]
    [DataRow("11-x64")]
    [DataRow("17-x64")]
    [DataRow("21-x64")]
    [DataRow("25-x64")]
    #endregion
    public async Task SessionTest(string version)
    {
        // Arrange: launch the application through the prefix that Selenium grids use.
        var title = FixtureProcess.NewTitle();
        string[] arguments = [title];
        var options = new
        {
            app = JavaTestEnvironment.FixturePath,
            arguments,
            javaArguments = JavaTestEnvironment.MemoryArguments,
            javaPath = JavaTestEnvironment.GetJavaPath(version)
        };
        var capabilities = NewCapabilities(options);

        // Act: create the session.
        var created = await SendAsync(HttpMethod.Post, "/wd/hub/session", capabilities);
        var session = $"/session/{created.GetProperty("sessionId").GetString()}";
        var facts = created.GetProperty("capabilities").GetProperty("swing:application");
        Assert.IsTrue(facts.GetProperty("owned").GetBoolean());

        // Act: replace the text, with a backspace among the keys, and save.
        var order = await FindAsync(session, "id", "order");
        await SendAsync(HttpMethod.Post, $"{order}/clear");
        await SendAsync(HttpMethod.Post, $"{order}/value", new { text = "Ab1x\uE003 \u05D0" });
        await SendAsync(
            HttpMethod.Post,
            $"{await FindAsync(session, "xpath", "//JButton[@text='Save']")}/click"
        );

        // Assert: the application saw every key and the click.
        var status = await FindAsync(session, "css selector", "#status");
        Assert.AreEqual("Ab1 \u05D0", await ReadAsync($"{order}/text"));
        Assert.AreEqual("Saved Ab1 \u05D0 after 7 keys", await ReadAsync($"{status}/text"));
        Assert.AreEqual("Order", await ReadAsync($"{order}/attribute/label"));

        // Assert: a password takes text and never returns it.
        var password = await FindAsync(session, "id", "password");
        await SendAsync(HttpMethod.Post, $"{password}/value", new { text = "secret" });
        Assert.AreEqual(string.Empty, await ReadAsync($"{password}/text"));
        Assert.DoesNotContain("secret", await ReadAsync($"{session}/source"));

        // Assert: a disabled control refuses the click.
        var disabled = await FindAsync(session, "xpath", "//JButton[@text='Disabled']");
        await AssertErrorAsync(
            HttpStatusCode.BadRequest,
            WebDriverErrorCodes.ElementNotInteractable,
            $"{disabled}/click"
        );

        // Act: open a modal dialog. The application does not return from this click until the dialog closes.
        var watch = Stopwatch.StartNew();
        var open = await FindAsync(session, "xpath", "//JButton[@text='Open']");
        await SendAsync(HttpMethod.Post, $"{open}/click");

        // Assert: the request returned, and the window behind the dialog says why it takes no input.
        Assert.IsLessThan(TimeSpan.FromSeconds(10), watch.Elapsed);
        Assert.AreEqual(
            2,
            (await SendAsync(HttpMethod.Get, $"{session}/window/handles")).GetArrayLength()
        );
        await AssertErrorAsync(
            HttpStatusCode.BadRequest,
            WebDriverErrorCodes.ElementNotInteractable,
            $"{open}/click"
        );

        // Act: switch by the title, take a picture of the dialog and close it.
        await SendAsync(HttpMethod.Post, $"{session}/window", new { handle = "Question" });
        Assert.AreEqual("Question", await ReadAsync($"{session}/title"));

        // Act: repeat until both agree, because a window manager can add its border after the dialog opened.
        byte[] image;
        JsonElement rectangle;
        var limit = Stopwatch.StartNew();

        do
        {
            image = Convert.FromBase64String(await ReadAsync($"{session}/screenshot"));
            rectangle = await SendAsync(HttpMethod.Get, $"{session}/window/rect");
        }
        while (rectangle.GetProperty("width").GetInt32() != ReadNumber(image, offset: 16)
            && limit.Elapsed < TimeSpan.FromSeconds(5));

        // Act: close the dialog.
        await SendAsync(
            HttpMethod.Post,
            $"{await FindAsync(session, "xpath", "//JDialog//JButton[@text='Close']")}/click"
        );

        // Assert: the picture has the size of the dialog, which PNG stores at fixed places in its header.
        Assert.AreEqual(rectangle.GetProperty("width").GetInt32(), ReadNumber(image, offset: 16));
        Assert.AreEqual(rectangle.GetProperty("height").GetInt32(), ReadNumber(image, offset: 20));

        // Assert: the closed dialog is gone, and the application went on.
        await AssertErrorAsync(
            HttpStatusCode.NotFound,
            WebDriverErrorCodes.NoSuchWindow,
            $"{session}/title",
            HttpMethod.Get
        );
        await SendAsync(HttpMethod.Post, $"{session}/window", new { handle = title });
        Assert.AreEqual("Closed", await ReadAsync($"{status}/text"));

        // Act: remember the process, which has to end with the session.
        var processId = facts.GetProperty("processId").GetInt32();

        // Act: end the session.
        await SendAsync(HttpMethod.Delete, session);

        // Assert: the application and the session are gone.
        Assert.ThrowsExactly<ArgumentException>(() => Process.GetProcessById(processId));
        await AssertErrorAsync(
            HttpStatusCode.NotFound,
            WebDriverErrorCodes.InvalidSessionId,
            $"{status}/click"
        );
    }

    [TestMethod(DisplayName = "Verify that a session attaches, and that ending it leaves the application open.")]
    #region *** Data Set ***
    [DataRow("8-x86")]
    [DataRow("25-x64")]
    #endregion
    public async Task SessionAttachTest(string version)
    {
        // Arrange: open the application as a user does.
        using var fixture = await FixtureProcess.StartAsync(JavaTestEnvironment.GetJavaPath(version));
        var capabilities = NewCapabilities(new { attach = fixture.NewAttachOptions() });

        // Act: attach, click a button and end the session.
        var created = await SendAsync(HttpMethod.Post, "/session", capabilities);
        var session = $"/session/{created.GetProperty("sessionId").GetString()}";
        await SendAsync(
            HttpMethod.Post,
            $"{await FindAsync(session, "xpath", "//JButton[@text='Save']")}/click"
        );
        await SendAsync(HttpMethod.Delete, session);

        // Assert: the application still runs, and Jemmy wrote nothing to its console.
        Assert.IsFalse(fixture.HasExited);
        string[] actual = [.. fixture.Lines.Where(i => !i.StartsWith("WARNING:"))];
        Assert.AreSequenceEqual(["fixture started"], actual);
    }

    [TestMethod(DisplayName = "Verify that a wrong request names its error.")]
    #region *** Data Set ***
    [DataRow("a.jar", "Orders", WebDriverErrorCodes.InvalidArgument)]
    [DataRow(null, null, WebDriverErrorCodes.InvalidArgument)]
    [DataRow(null, "no such class", WebDriverErrorCodes.SessionNotCreated)]
    #endregion
    public async Task NewSessionInvalidTest(string app, string mainClass, string expected)
    {
        // Arrange: name an application to start, one to attach to, both or none.
        var attach = mainClass is null
            ? null
            : new SwingAttachOptionsModel { MainClass = mainClass };
        var options = new Dictionary<string, object>
        {
            ["app"] = app,
            ["attach"] = attach
        };

        // Act: create a session with the options of this row.
        using var response = await _client.PostAsJsonAsync(
            "/session",
            NewCapabilities(options),
            TestContext.CancellationToken
        );
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.CancellationToken);

        // Assert: the error is in the body, where W3C clients look for it.
        Assert.AreEqual(expected, body.GetProperty("value").GetProperty("error").GetString());
    }

    [TestMethod(DisplayName = "Verify that a misspelled option is refused and named instead of ignored.")]
    public async Task NewSessionUnknownOptionTest()
    {
        // Arrange: misspell the application.
        var capabilities = NewCapabilities(new Dictionary<string, string> { ["ap"] = "a.jar" });

        // Act: create the session.
        using var response = await _client.PostAsJsonAsync(
            "/session",
            capabilities,
            TestContext.CancellationToken
        );
        var text = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);

        // Assert: the client sees which option is wrong.
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("'ap'", text);
    }

    [TestMethod(DisplayName = "Verify that the status and the API document are served.")]
    public async Task StatusTest()
    {
        // Act: read both.
        var status = await SendAsync(HttpMethod.Get, "/wd/hub/status");
        var document = await _client.GetStringAsync(
            "/swagger/v4/swagger.json",
            TestContext.CancellationToken
        );

        // Assert: the driver is ready and documents its own route.
        Assert.IsTrue(status.GetProperty("ready").GetBoolean());
        Assert.Contains("/swing/applications", document);
    }

    // Creates the body of a new session.
    private static object NewCapabilities(object options)
    {
        var alwaysMatch = new Dictionary<string, object>
        {
            [SwingOptionsModel.CapabilityName] = options
        };

        return new { capabilities = new { alwaysMatch } };
    }

    // Reads a number of a PNG header, which stores the high byte first.
    private static int ReadNumber(byte[] image, int offset)
    {
        return System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(offset));
    }

    // Sends a request that has to fail, and checks how.
    private async Task AssertErrorAsync(
        HttpStatusCode statusCode,
        string error,
        string path,
        HttpMethod method = null
    )
    {
        // Read the answer without checking the status, because the caller expects a failure.
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path);
        using var response = await _client.SendAsync(request, TestContext.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.CancellationToken);

        Assert.AreEqual(error, body.GetProperty("value").GetProperty("error").GetString());
        Assert.AreEqual(statusCode, response.StatusCode);
    }

    // Finds one element and returns its route.
    private async Task<string> FindAsync(string session, string strategy, string value)
    {
        var body = new LocatorModel
        {
            Using = strategy,
            Value = value
        };
        var element = await SendAsync(HttpMethod.Post, $"{session}/element", body);

        return $"{session}/element/{element.EnumerateObject().Single().Value.GetString()}";
    }

    // Reads a text.
    private async Task<string> ReadAsync(string path)
    {
        return (await SendAsync(HttpMethod.Get, path)).GetString();
    }

    // Sends a request that has to succeed and returns its value. The text of a failure ends up in the test report.
    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null
            ? null
            : JsonContent.Create(body);

        // Send the request and keep its text, which explains a failure.
        using var response = await _client.SendAsync(request, TestContext.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.CancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"{method} {path}: {text}");

        // Copy the value, because the document is released with this method.
        using var document = JsonDocument.Parse(text);

        return document.RootElement.GetProperty("value").Clone();
    }
}
