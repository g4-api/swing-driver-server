using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Agents;
using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests.Support;

/// <summary>
/// Records an application over a connection of its own, next to the driver session that plays the user.
/// </summary>
internal sealed class StepRecorder : IAsyncDisposable
{
    #region *** Constants    ***
    // Keeps the quotes and signs of a value readable in the expected text.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // The time the application gets for one request.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    #endregion

    #region *** Fields       ***
    // The connection of the recorder. Closing it leaves the application open.
    private readonly ISwingApplication _application;

    // The steps in the order they arrived.
    private readonly ConcurrentQueue<SwingStepModel> _steps = new();
    #endregion

    #region *** Constructors ***
    // Keeps the connection that StartAsync opened.
    private StepRecorder(ISwingApplication application)
    {
        _application = application;
        _application.Agent.StepRecorded += (_, e) => _steps.Enqueue(e.Step);
    }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Attaches to a running application and starts to record.
    /// </summary>
    /// <param name="processId">The process.</param>
    /// <returns>The recorder.</returns>
    public static async Task<StepRecorder> StartAsync(int processId)
    {
        // Attach a second time, so every test also proves that the driver and the recorder can share an application.
        var host = new SwingApplicationHost(JavaTestEnvironment.NewSettings());
        var options = new SwingAttachOptionsModel { ProcessId = processId };
        var application = await host.ConnectApplicationAsync(
            options,
            Timeout,
            CancellationToken.None
        );
        var recorder = new StepRecorder(application);
        await recorder.SetRecordingAsync(isEnabled: true);

        return recorder;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return _application.DisposeAsync();
    }

    /// <summary>
    /// Stops the recording and returns every step.
    /// </summary>
    /// <returns>The steps.</returns>
    public async Task<SwingStepModel[]> StopAsync()
    {
        await SetRecordingAsync(isEnabled: false);

        // The steps travel on their own thread, so one can arrive just after the answer.
        await Task.Delay(millisecondsDelay: 300);

        return [.. _steps];
    }

    /// <summary>
    /// Writes a step on one line, for the comparison in a test.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>The action, the first locator and the value.</returns>
    public static string ConvertToText(SwingStepModel step)
    {
        var value = step.Value.Count == 0
            ? string.Empty
            : $" {JsonSerializer.Serialize(step.Value, JsonOptions)}";

        return $"{step.Name} {step.Locators.First()}{value}";
    }

    // Starts or stops the recording in the application.
    private Task SetRecordingAsync(bool isEnabled)
    {
        return _application.Agent.InvokeAsync<object>(
            SwingAgentMethods.Record,
            new { enabled = isEnabled },
            Timeout,
            CancellationToken.None
        );
    }
    #endregion
}
