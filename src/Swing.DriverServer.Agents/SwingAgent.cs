using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Agents;

/// <summary>
/// Exchanges JSON lines with the agent of one application.
/// </summary>
/// <remarks>
/// Requests can overlap; the identifier of a response finds its request. The connection ends with the application,
/// and every open request then fails at once instead of waiting for its timeout.
/// </remarks>
internal sealed class SwingAgent : ISwingAgent
{
    #region *** Constants    ***
    // The extra time for the way back, so the agent reports a timeout itself and the driver only covers a dead agent.
    private static readonly TimeSpan AnswerMargin = TimeSpan.FromSeconds(2);

    // Matches the camel case names of the agent and leaves out members that are not set.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
    #endregion

    #region *** Fields       ***
    // Owned by this instance; closing it ends the read loop and the channel in the application.
    private readonly TcpClient _client;

    // Ends the read loop when the instance is disposed.
    private readonly CancellationTokenSource _closing = new();

    // Holds the requests that wait for a response, by identifier.
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending = new();

    // Shared with the handshake, because it can already have buffered the first response.
    private readonly StreamReader _reader;

    // Lets one request write at a time, so lines never mix.
    private readonly SemaphoreSlim _writeLock = new(initialCount: 1, maxCount: 1);

    // Turns true once when the connection ends, for whatever reason.
    private volatile bool _isClosed;

    // The identifier of the last request.
    private long _lastId;
    #endregion

    #region *** Constructors ***
    /// <summary>
    /// Initializes a new instance over a connection that passed the handshake, and starts reading responses.
    /// </summary>
    /// <param name="client">The connection. This instance closes it.</param>
    /// <param name="reader">The reader the handshake used.</param>
    /// <param name="hello">The first message of the agent.</param>
    public SwingAgent(TcpClient client, StreamReader reader, JsonElement hello)
    {
        _client = client;
        _reader = reader;
        Architecture = hello.GetProperty("architecture").GetString();
        JavaVersion = hello.GetProperty("javaVersion").GetString();
        ProcessId = hello.GetProperty("processId").GetInt32();

        // The loop reports its own end through the pending requests, so nothing awaits it.
        _ = ReadResponsesAsync();
    }
    #endregion

    #region *** Events       ***
    /// <inheritdoc />
    public event EventHandler<SwingStepEventArgs> StepRecorded;
    #endregion

    #region *** Properties   ***
    /// <inheritdoc />
    public string Architecture { get; }

    /// <inheritdoc />
    public bool IsConnected => !_isClosed;

    /// <inheritdoc />
    public string JavaVersion { get; }

    /// <inheritdoc />
    public int ProcessId { get; }
    #endregion

    #region *** Methods      ***
    /// <inheritdoc />
    public void Dispose()
    {
        // Mark the end first, so a request that starts now fails instead of waiting. The semaphore and the token
        // source hold no handle here, and a request that is just ending can still use them.
        _isClosed = true;
        _closing.Cancel();
        _client.Dispose();
    }

    /// <inheritdoc />
    public async Task<T> InvokeAsync<T>(
        string method,
        object parameters,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        // Register the request before it is sent, because the response can arrive before the send returns.
        var id = Interlocked.Increment(ref _lastId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = completion;

        // Forget the request in every case, so an answer that comes too late finds nobody.
        try
        {
            // Checked after the registration: the read loop fails every request that was registered before its end.
            if (_isClosed)
            {
                throw NewClosedException();
            }

            // The agent watches the timeout itself, so a busy application is reported as busy.
            var request = new
            {
                id,
                method,
                @params = parameters,
                timeout = (long)timeout.TotalMilliseconds
            };
            var json = JsonSerializer.Serialize(request, JsonOptions);

            // Send first and wait after it. The agent gets a little longer than its own limit, so its error wins over
            // ours.
            await WriteAsync(json, cancellationToken).ConfigureAwait(false);

            var result = await completion
                .Task
                .WaitAsync(timeout + AnswerMargin, cancellationToken)
                .ConfigureAwait(false);

            // Hand out the answer in the shape the caller asked for.
            return result.Deserialize<T>(JsonOptions);
        }
        catch (TimeoutException)
        {
            // The agent itself did not answer, for example because the JVM is suspended by a debugger.
            var message = $"The agent did not answer '{method}' in time.";
            throw new SwingDriverException(
                WebDriverErrorCodes.Timeout,
                SwingErrorKinds.ApplicationBusy,
                message
            );
        }
        finally
        {
            // A response that comes too late finds no request and is dropped.
            _pending.TryRemove(id, out _);
        }
    }

    // Reports a request that cannot be answered any more because the application is gone.
    private static SwingDriverException NewClosedException()
    {
        return new SwingDriverException(
            WebDriverErrorCodes.NoSuchWindow,
            SwingErrorKinds.ApplicationClosed,
            message: "The application ended or closed the connection."
        );
    }

    // Translates an error of the agent into the W3C code a client knows.
    private static SwingDriverException NewException(JsonElement error)
    {
        var message = error.GetProperty("message").GetString();

        // Translate the code of the agent into the error that WebDriver clients know.
        return error.GetProperty("code").GetString() switch
        {
            "staleElement" => new SwingDriverException(
                WebDriverErrorCodes.StaleElementReference,
                errorKind: null,
                message
            ),
            "invalidArgument" => new SwingDriverException(
                WebDriverErrorCodes.InvalidArgument,
                errorKind: null,
                message
            ),
            "notInteractable" => new SwingDriverException(
                WebDriverErrorCodes.ElementNotInteractable,
                errorKind: null,
                message
            ),
            "noSuchElement" => new SwingDriverException(
                WebDriverErrorCodes.NoSuchElement,
                errorKind: null,
                message
            ),
            "unsupportedOperation" => new SwingDriverException(
                WebDriverErrorCodes.UnsupportedOperation,
                errorKind: null,
                message
            ),
            "timeout" => new SwingDriverException(
                WebDriverErrorCodes.Timeout,
                SwingErrorKinds.ApplicationBusy,
                message
            ),
            _ => new SwingDriverException(message)
        };
    }

    // Reads until the connection ends and hands every response to its request.
    private async Task ReadResponsesAsync()
    {
        // Read until the application closes the connection or the driver disposes this agent.
        try
        {
            while (await _reader.ReadLineAsync(_closing.Token).ConfigureAwait(false) is { } line)
            {
                // Each line is one complete answer, so it can be passed on at once.
                using var document = JsonDocument.Parse(line);
                SetResponse(document.RootElement);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or ObjectDisposedException or OperationCanceledException)
        {
            // All of these mean the same to the requests: no more responses arrive.
        }
        finally
        {
            // Fail what still waits, after marking the end, so no request slips in between.
            _isClosed = true;

            foreach (var completion in _pending.Values)
            {
                completion.TrySetException(NewClosedException());
            }

            _client.Dispose();
        }
    }

    // Completes the request of one response; a response without a waiting request came too late.
    private void SetResponse(JsonElement response)
    {
        var hasId = response.TryGetProperty("id", out var idElement)
            && idElement.ValueKind == JsonValueKind.Number;

        // A recorded step is no answer, so it goes to whoever listens.
        if (!hasId && response.TryGetProperty("event", out var step))
        {
            var model = step.Deserialize<SwingStepModel>(JsonOptions);
            StepRecorded?.Invoke(this, new SwingStepEventArgs(model));

            return;
        }

        // Ignore answers that nobody waits for, such as one that came after its timeout.
        if (!hasId || !_pending.TryGetValue(idElement.GetInt64(), out var completion))
        {
            return;
        }

        // A failure belongs to the caller of the request and not to the read loop.
        if (response.TryGetProperty("error", out var error))
        {
            completion.TrySetException(NewException(error));

            return;
        }

        // Copy the result, because its document is released after this call.
        completion.TrySetResult(response.GetProperty("result").Clone());
    }

    // Writes one line. A failed write means the application is gone, which the caller reports as such.
    private async Task WriteAsync(string json, CancellationToken cancellationToken)
    {
        // Let one request write at a time, so two lines never mix.
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        // Give the lock back also after a failure, so the next request can report it too.
        try
        {
            // Send the line whole; stopping in the middle breaks the ones after it.
            var bytes = Encoding.UTF8.GetBytes($"{json}\n");
            await _client.GetStream().WriteAsync(
                bytes,
                CancellationToken.None
            ).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            throw NewClosedException();
        }
        finally
        {
            _writeLock.Release();
        }
    }
    #endregion
}
