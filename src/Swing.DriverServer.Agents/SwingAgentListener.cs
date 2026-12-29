using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Swing.DriverServer.Agents;

/// <summary>
/// Waits for the agent of one application.
/// </summary>
/// <remarks>
/// The agent opens the connection, so the application never listens on a port. The port accepts local connections
/// only, lives until the agent connected, and hands out the connection only for the token in the connection file.
/// The file lies in the temporary folder of the user, so the token never appears on a command line, which every
/// user of the machine can read.
/// </remarks>
internal sealed class SwingAgentListener : IDisposable
{
    #region *** Constants    ***
    // The time a connection gets to prove itself, so a stray client cannot block the agent.
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(5);
    #endregion

    #region *** Fields       ***
    // Listens on a free local port that the system picks.
    private readonly TcpListener _listener = new(IPAddress.Loopback, port: 0);

    // Proves that a connection comes from the application this instance waits for. Never logged.
    private readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(count: 32));
    #endregion

    #region *** Constructors ***
    /// <summary>
    /// Initializes a new instance that listens, and writes the connection file for the agent.
    /// </summary>
    public SwingAgentListener()
    {
        // Listen first, so the port in the file is open when the agent reads it.
        _listener.Start();
        var port = ((IPEndPoint)_listener.LocalEndpoint).Port;

        // The agent deletes the file after reading it; Dispose removes it when no agent came.
        var fileName = $"g4-swing-driver-{Guid.NewGuid():N}.properties";
        ConnectionFile = Path.Combine(Path.GetTempPath(), fileName);
        var options = new FileStreamOptions
        {
            Access = FileAccess.Write,
            Mode = FileMode.CreateNew
        };

        // Linux shares the temporary folder between all users, so only the owner may read the token.
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        // Give the agent the port and the secret that proves it belongs to this driver.
        using var writer = new StreamWriter(ConnectionFile, options);
        writer.Write($"port={port}\ntoken={_token}\n");
    }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the file that tells the agent where to connect. It works once.
    /// </summary>
    public string ConnectionFile { get; }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Waits for the agent. Connections without the right token are closed and do not end the wait.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The connected agent, which the caller owns.</returns>
    public async Task<SwingAgent> ConnectAgentAsync(CancellationToken cancellationToken)
    {
        // Keep listening until the right agent comes, because any program of this computer can connect.
        while (true)
        {
            var client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            var agent = await ReadHandshakeAsync(
                client,
                _token,
                cancellationToken
            ).ConfigureAwait(false);

            // The first caller that knows the secret is the agent; everybody else was already turned away.
            if (agent is not null)
            {
                return agent;
            }

            client.Dispose();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // Close the port and remove a file that no agent read, so an unused token does not stay on disk.
        _listener.Dispose();
        File.Delete(ConnectionFile);
    }

    // Reads the first line and returns the agent, or null when the client is not the expected one.
    private static async Task<SwingAgent> ReadHandshakeAsync(
        TcpClient client,
        string token,
        CancellationToken cancellationToken
    )
    {
        // Limit the wait for the first line, so a silent stranger cannot block the real agent.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(HandshakeTimeout);

        // Close the connection on every way out that does not return an agent.
        try
        {
            client.NoDelay = true;
            var reader = new StreamReader(client.GetStream(), Encoding.UTF8);

            // Read the greeting, which carries the secret and the facts about the JVM.
            var line = await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            using var document = JsonDocument.Parse(line ?? string.Empty);
            var hello = document.RootElement;

            // Compare in constant time, as for every secret.
            var actual = Encoding.UTF8.GetBytes(hello.GetProperty("token").GetString() ?? string.Empty);
            var expected = Encoding.UTF8.GetBytes(token);
            var isTrusted = CryptographicOperations.FixedTimeEquals(actual, expected);

            // Only the right secret turns the connection into an agent.
            return isTrusted
                ? new SwingAgent(client, reader, hello)
                : null;
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Whatever a stranger sends, or does not send, only costs it the connection.
            return null;
        }
    }
    #endregion
}
