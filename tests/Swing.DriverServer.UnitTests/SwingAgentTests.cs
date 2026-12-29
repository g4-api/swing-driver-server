using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[TestCategory("SwingAgent")]
[TestCategory("UnitTest")]
public class SwingAgentTests
{
    // Long enough for a loaded machine; no test waits for it when it passes.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the context that carries the cancellation of the run.
    /// </summary>
    public TestContext TestContext { get; set; }

    [TestMethod(DisplayName = "Verify that a connection with a wrong token is closed and the agent still connects.")]
    public async Task ConnectAgentWrongTokenTest()
    {
        // Arrange: listen as for a new session and read what the agent would read.
        using var listener = new SwingAgentListener();
        var (port, token) = ReadConnectionFile(listener.ConnectionFile);
        var connection = listener.ConnectAgentAsync(TestContext.CancellationToken);

        // Act: connect as a stranger first, then as the agent.
        using var stranger = await ConnectAsync(port, "wrong");
        using var application = await ConnectAsync(port, token);
        using var agent = await connection.WaitAsync(Timeout, TestContext.CancellationToken);

        // Assert: the stranger sees the end of its connection, and the agent is the real one.
        Assert.IsNull(await new StreamReader(stranger.GetStream()).ReadLineAsync(TestContext.CancellationToken));
        Assert.AreEqual(4711, agent.ProcessId);
        Assert.AreEqual("1.8.0", agent.JavaVersion);
    }

    [TestMethod(DisplayName = "Verify that the connection file is removed when no agent read it.")]
    public void DisposeListenerTest()
    {
        // Arrange: create the file with the token.
        var listener = new SwingAgentListener();
        Assert.IsTrue(File.Exists(listener.ConnectionFile));

        // Act: end the wait without an agent.
        listener.Dispose();

        // Assert: the token does not stay on disk.
        Assert.IsFalse(File.Exists(listener.ConnectionFile));
    }

    [TestMethod(DisplayName = "Verify that open requests fail at once when the application ends.")]
    public async Task InvokeApplicationClosedTest()
    {
        // Arrange: send a request that nobody answers.
        var (application, agent) = await NewConnectionAsync();
        using var ownedAgent = agent;
        var request = agent.InvokeAsync<string>(
            "ping",
            parameters: null,
            Timeout,
            TestContext.CancellationToken
        );
        _ = await new StreamReader(application.GetStream()).ReadLineAsync(TestContext.CancellationToken);

        // Act: end the application.
        application.Dispose();

        // Assert: the open request and every later one name the reason.
        var first = await Assert.ThrowsExactlyAsync<SwingDriverException>(() => request);
        var second = await Assert.ThrowsExactlyAsync<SwingDriverException>(
            () => agent.InvokeAsync<string>(
                "ping",
                parameters: null,
                Timeout,
                TestContext.CancellationToken
            )
        );
        Assert.AreEqual(SwingErrorKinds.ApplicationClosed, first.ErrorKind);
        Assert.AreEqual(SwingErrorKinds.ApplicationClosed, second.ErrorKind);
        Assert.IsFalse(agent.IsConnected);
    }

    [TestMethod(DisplayName = "Verify that every error of the agent becomes the matching W3C error.")]
    #region *** Data Set ***
    [DataRow("staleElement", WebDriverErrorCodes.StaleElementReference, null)]
    [DataRow("invalidArgument", WebDriverErrorCodes.InvalidArgument, null)]
    [DataRow("timeout", WebDriverErrorCodes.Timeout, SwingErrorKinds.ApplicationBusy)]
    [DataRow("internal", WebDriverErrorCodes.UnknownError, null)]
    #endregion
    public async Task InvokeErrorTest(string code, string error, string errorKind)
    {
        // Arrange: send a request.
        var (application, agent) = await NewConnectionAsync();
        using var ownedApplication = application;
        using var ownedAgent = agent;
        var request = agent.InvokeAsync<string>(
            "ping",
            parameters: null,
            Timeout,
            TestContext.CancellationToken
        );

        // Act: answer it with the error of this row.
        await WriteAsync(application, NewErrorResponse(code));

        // Assert: the code is translated and the message is kept.
        var exception = await Assert.ThrowsExactlyAsync<SwingDriverException>(() => request);
        Assert.AreEqual(error, exception.Error);
        Assert.AreEqual(errorKind, exception.ErrorKind);
        Assert.AreEqual("The cause.", exception.Message);
    }

    [TestMethod(DisplayName = "Verify that responses in another order reach their requests.")]
    public async Task InvokeOverlappingTest()
    {
        // Arrange: open two requests at the same time.
        var (application, agent) = await NewConnectionAsync();
        using var ownedApplication = application;
        using var ownedAgent = agent;
        var first = agent.InvokeAsync<string>(
            "one",
            parameters: null,
            Timeout,
            TestContext.CancellationToken
        );
        var second = agent.InvokeAsync<string>(
            "two",
            parameters: null,
            Timeout,
            TestContext.CancellationToken
        );

        // Act: answer the second one first, after a response that nobody waits for.
        await WriteAsync(application, NewResponse(id: 99, "late"));
        await WriteAsync(application, NewResponse(id: 2, "second"));
        await WriteAsync(application, NewResponse(id: 1, "first"));

        // Assert: each request gets its own result.
        Assert.AreEqual("first", await first);
        Assert.AreEqual("second", await second);
    }

    // Connects to the listener and sends the first message of an agent with the given token.
    private static async Task<TcpClient> ConnectAsync(int port, string token)
    {
        var client = new TcpClient();

        // Connect as the agent does and greet with the secret.
        await client.ConnectAsync(IPAddress.Loopback, port);
        await WriteAsync(
            client,
            message: new
            {
                token,
                processId = 4711,
                javaVersion = "1.8.0",
                architecture = "amd64"
            }
        );

        return client;
    }

    // Creates both ends of a connection that passed the handshake; the first is the side of the application.
    private static async Task<(TcpClient Application, SwingAgent Agent)> NewConnectionAsync()
    {
        using var listener = new SwingAgentListener();
        var (port, token) = ReadConnectionFile(listener.ConnectionFile);
        var connection = listener.ConnectAgentAsync(CancellationToken.None);

        // Connect a stand-in for the application, so the test controls every answer.
        var application = await ConnectAsync(port, token);

        return (application, await connection.WaitAsync(Timeout));
    }

    // Creates a failed response to the first request.
    private static object NewErrorResponse(string code)
    {
        const string message = "The cause.";

        return new
        {
            id = 1,
            error = new
            {
                code,
                message
            }
        };
    }

    // Creates a successful response to one request.
    private static object NewResponse(long id, string result)
    {
        return new
        {
            id,
            result
        };
    }

    // Reads the port and the token the way the agent does.
    private static (int Port, string Token) ReadConnectionFile(string path)
    {
        var lines = File.ReadAllLines(path);

        return (int.Parse(lines[0]["port=".Length..]), lines[1]["token=".Length..]);
    }

    // Sends one message as a line.
    private static async Task WriteAsync(TcpClient client, object message)
    {
        var bytes = Encoding.UTF8.GetBytes($"{JsonSerializer.Serialize(message)}\n");
        await client.GetStream().WriteAsync(bytes);
    }
}
