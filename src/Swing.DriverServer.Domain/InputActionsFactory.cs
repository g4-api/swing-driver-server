using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Turns the sources of an actions request into the steps the agent plays.
/// </summary>
/// <remarks>
/// Every action is checked before the first step is sent, so a request with a mistake does nothing.
/// </remarks>
public static class InputActionsFactory
{
    #region *** Constants    ***
    // The member that marks an object as an element for every W3C client.
    private const string ElementKey = "element-6066-11e4-a52e-4f735466cecf";

    // The number of buttons that Swing and the protocol share.
    private const int ButtonCount = 3;

    // The first and the last special key of the protocol.
    private const char FirstSpecialKey = '\uE000';
    private const char LastSpecialKey = '\uF8FF';

    // The special keys Java has no use for: Cancel, Pause, the separators of the number block, Meta and others.
    private const string UnsupportedKeys = "\uE001\uE00B\uE018\uE019\uE024\uE025\uE026\uE027\uE028\uE029\uE03D\uE040"
        + "\uE053\uE054\uE055\uE056\uE057\uE058\uE059\uE05A\uE05B\uE05C\uE05D";
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Creates the steps of a request.
    /// </summary>
    /// <param name="model">The request.</param>
    /// <returns>
    /// One entry per tick, in which every source acts once: the steps, and the pause that follows them.
    /// </returns>
    /// <exception cref="SwingDriverException">An action is malformed or not supported.</exception>
    public static IReadOnlyList<(IReadOnlyList<Dictionary<string, object>> Steps, TimeSpan Pause)> NewSteps(
        ActionsModel model
    )
    {
        if (model?.Actions is null || model.Actions.Any(i => i?.Actions is null || i.Actions.Contains(null)))
        {
            throw NewInvalidException("The request has no list of actions.");
        }

        var ticks = new List<(IReadOnlyList<Dictionary<string, object>>, TimeSpan)>();
        var tickCount = model.Actions.Select(i => i.Actions.Length).DefaultIfEmpty(0).Max();

        for (var tick = 0; tick < tickCount; tick++)
        {
            // A source with fewer actions rests during the later ticks.
            var steps = new List<Dictionary<string, object>>();
            var pause = 0;

            foreach (var source in model.Actions.Where(i => tick < i.Actions.Length))
            {
                var action = source.Actions[tick];

                if (action.Type == "pause")
                {
                    pause = Math.Max(pause, GetDuration(action));
                    continue;
                }

                steps.Add(NewStep(source, action));
            }

            ticks.Add((steps, TimeSpan.FromMilliseconds(pause)));
        }

        return ticks;
    }

    // Reads the length of a pause, which can be missing.
    private static int GetDuration(ActionModel action)
    {
        return action.Duration is < 0
            ? throw NewInvalidException("The duration of a pause must not be negative.")
            : action.Duration ?? 0;
    }

    // Reads the one key of an action.
    private static string GetKey(ActionModel action)
    {
        if (action.Value is not { Length: 1 })
        {
            throw NewInvalidException($"The action '{action.Type}' needs exactly one key in 'value'.");
        }

        var key = action.Value[0];

        return key is >= FirstSpecialKey and <= LastSpecialKey && UnsupportedKeys.Contains(key)
            ? throw NewUnsupportedException($"The key U+{(int)key:X4} is not supported.")
            : action.Value;
    }

    // Reads the start of a movement as the agent expects it: a word or the reference of an element.
    private static string GetOrigin(ActionModel action)
    {
        const string viewport = "viewport";

        if (action.Origin is not { } origin || origin.ValueKind == JsonValueKind.Null)
        {
            return viewport;
        }

        if (origin.ValueKind == JsonValueKind.Object && origin.TryGetProperty(
            ElementKey,
            out var element
        ))
        {
            return element.GetString();
        }

        var text = origin.ValueKind == JsonValueKind.String
            ? origin.GetString()
            : null;

        return text is viewport or "pointer"
            ? text
            : throw NewInvalidException("The origin must be 'viewport', 'pointer' or an element.");
    }

    // Reports a request that is not well-formed.
    private static SwingDriverException NewInvalidException(string message)
    {
        return new SwingDriverException(
            WebDriverErrorCodes.InvalidArgument,
            errorKind: null,
            message
        );
    }

    // Creates the step of a button, which Java counts from 1.
    private static Dictionary<string, object> NewButtonStep(ActionModel action)
    {
        return action.Button is < 0 or >= ButtonCount
            ? throw NewUnsupportedException($"The button {action.Button} is not supported.")
            : new Dictionary<string, object>
            {
                ["type"] = action.Type,
                ["button"] = action.Button + 1
            };
    }

    // Creates the step of a movement or a wheel, which both have a place.
    private static Dictionary<string, object> NewPlaceStep(ActionModel action)
    {
        return new Dictionary<string, object>
        {
            ["type"] = action.Type,
            ["origin"] = GetOrigin(action),
            ["x"] = (int)Math.Round(action.X),
            ["y"] = (int)Math.Round(action.Y),
            ["deltaX"] = action.DeltaX,
            ["deltaY"] = action.DeltaY
        };
    }

    // Creates one step. The kind of the source decides which actions it can have.
    private static Dictionary<string, object> NewStep(ActionSourceModel source, ActionModel action)
    {
        if (source.Type == "pointer" && source.Parameters?.PointerType is not (null or "mouse"))
        {
            throw NewUnsupportedException($"The pointer '{source.Parameters.PointerType}' is not supported.");
        }

        return (source.Type, action.Type) switch
        {
            ("key", "keyDown" or "keyUp") => new Dictionary<string, object>
            {
                ["type"] = action.Type,
                ["key"] = GetKey(action)
            },
            ("pointer", "pointerDown" or "pointerUp") => NewButtonStep(action),
            ("pointer", "pointerMove") => NewPlaceStep(action),
            ("wheel", "scroll") => NewPlaceStep(action),
            _ => throw NewInvalidException($"The source '{source.Type}' has no action '{action.Type}'.")
        };
    }

    // Reports something Swing or the driver does not offer.
    private static SwingDriverException NewUnsupportedException(string message)
    {
        return new SwingDriverException(
            WebDriverErrorCodes.UnsupportedOperation,
            errorKind: null,
            message
        );
    }
    #endregion
}
