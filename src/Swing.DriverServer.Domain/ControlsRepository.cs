using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Operates what only Swing has: cells, nodes, menus, internal frames, file choosers and members of controls.
/// </summary>
/// <param name="sessions">The open sessions.</param>
/// <param name="windows">Gives the current window of a session.</param>
public class ControlsRepository(SessionsRepository sessions, WindowsRepository windows)
{
    #region *** Constants    ***
    // The time in milliseconds the application gets to load something late when the client names none.
    private const int DefaultWait = 3000;
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Finds a cell or a row of a table, also when it is scrolled away.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The table.</param>
    /// <param name="model">The row and the column.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The cell or the row.</returns>
    public Task<SwingNodeModel> FindCellAsync(
        string session,
        string element,
        SwingCellModel model,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["row"] = model.Row,
            ["where"] = model.Where,
            ["column"] = model.Column
        };

        return InvokeAsync<SwingNodeModel>(
            session,
            SwingAgentMethods.FindCell,
            parameters,
            cancellationToken
        );
    }

    /// <summary>
    /// Finds an entry of a list or a combo box, or a tab.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The list, combo box or tabbed pane.</param>
    /// <param name="model">The text or the position.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The entry.</returns>
    public Task<SwingNodeModel> FindItemAsync(
        string session,
        string element,
        SwingItemModel model,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["text"] = model.Text,
            ["index"] = model.Index
        };

        return InvokeAsync<SwingNodeModel>(
            session,
            SwingAgentMethods.FindItem,
            parameters,
            cancellationToken
        );
    }

    /// <summary>
    /// Finds a node of a tree and opens the folders above it.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The tree.</param>
    /// <param name="model">The path, and the time for nodes that load late.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The node.</returns>
    public Task<SwingNodeModel> FindNodeAsync(
        string session,
        string element,
        SwingPathModel model,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["path"] = GetPath(model),
            ["wait"] = GetWait(session, model)
        };

        return InvokeAsync<SwingNodeModel>(
            session,
            SwingAgentMethods.FindNode,
            parameters,
            cancellationToken
        );
    }

    /// <summary>
    /// Finds the control or the item at a place of the screen.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="model">The place.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The control.</returns>
    /// <exception cref="SwingDriverException">The application has nothing at this place.</exception>
    public async Task<SwingNodeModel> GetElementAtAsync(
        string session,
        SwingPointModel model,
        CancellationToken cancellationToken
    )
    {
        // Prefer the current window, because Java does not tell which of two windows is in front.
        var window = model.Window;

        // Search the current window when the request names none, as every other route does.
        if (string.IsNullOrEmpty(window))
        {
            var current = await windows.GetWindowAsync(
                session,
                cancellationToken
            ).ConfigureAwait(false);
            window = current.Reference;
        }

        var parameters = new Dictionary<string, object>
        {
            ["ref"] = window,
            ["x"] = model.X,
            ["y"] = model.Y
        };

        // The agent answers with the topmost control, or with nothing outside every control.
        var node = await InvokeAsync<SwingNodeModel>(
            session,
            SwingAgentMethods.GetElementAt,
            parameters,
            cancellationToken
        ).ConfigureAwait(false);

        // Report an empty place as a missing element, which clients already handle.
        return node ?? throw new SwingDriverException(
            WebDriverErrorCodes.NoSuchElement,
            errorKind: null,
            message: $"The application has no control at {model.X}, {model.Y}."
        );
    }

    /// <summary>
    /// Finds the control or the item under the mouse, on the computer of the application.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The control.</returns>
    /// <exception cref="SwingDriverException">The mouse is not over a window of the application.</exception>
    public async Task<SwingNodeModel> GetElementAtPointerAsync(
        string session,
        CancellationToken cancellationToken
    )
    {
        // Only Java knows the pointer in its own coordinates, also on a scaled screen.
        var node = await InvokeAsync<SwingNodeModel>(
            session,
            SwingAgentMethods.GetElementAtPointer,
            parameters: null,
            cancellationToken
        ).ConfigureAwait(false);

        // Report a pointer outside the application as a missing element, which clients already handle.
        return node ?? throw new SwingDriverException(
            WebDriverErrorCodes.NoSuchElement,
            errorKind: null,
            message: "The mouse is not over a window of the application."
        );
    }

    /// <summary>
    /// Returns the screens of the computer of the application in the coordinates of Java.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The place and size of every screen, the main one first.</returns>
    public async Task<IReadOnlyList<RectangleModel>> GetScreensAsync(
        string session,
        CancellationToken cancellationToken
    )
    {
        return await InvokeAsync<RectangleModel[]>(
            session,
            SwingAgentMethods.GetScreens,
            parameters: null,
            cancellationToken
        ).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens the context menu of a control and chooses an item, in one step.
    /// </summary>
    /// <remarks>
    /// Swing closes a context menu when another window comes to the front, so two separate requests can fail.
    /// </remarks>
    /// <param name="session">The session.</param>
    /// <param name="element">The control or item that has the menu.</param>
    /// <param name="model">The path, and the time for entries that load late.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled the choice or opened a dialog.</returns>
    public Task InvokeContextMenuAsync(
        string session,
        string element,
        SwingPathModel model,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["path"] = GetPath(model),
            ["wait"] = GetWait(session, model)
        };

        return InvokeAsync<object>(
            session,
            SwingAgentMethods.ChooseContextMenu,
            parameters,
            cancellationToken
        );
    }

    /// <summary>
    /// Calls an allowed method of a control.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The control.</param>
    /// <param name="model">The method and its arguments.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The result: a number, a flag, a text or null.</returns>
    public Task<object> InvokeMemberAsync(
        string session,
        string element,
        SwingCallModel model,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["member"] = model.Member,
            ["arguments"] = model.Arguments
        };

        return InvokeAsync<object>(
            session,
            SwingAgentMethods.InvokeMember,
            parameters,
            cancellationToken
        );
    }

    /// <summary>
    /// Chooses an item of a menu.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">
    /// The menu bar, menu, internal frame or window that has the menu, or null for the current window.
    /// </param>
    /// <param name="model">The path, and the time for entries that load late.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled the choice or opened a dialog.</returns>
    public async Task InvokeMenuAsync(
        string session,
        string element,
        SwingPathModel model,
        CancellationToken cancellationToken
    )
    {
        // Search the current window unless the request starts at a menu or a frame.
        var window = element is null
            ? await windows.GetWindowAsync(session, cancellationToken).ConfigureAwait(false)
            : null;
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element ?? window.Reference,
            ["path"] = GetPath(model),
            ["wait"] = GetWait(session, model)
        };

        // Choose the whole way in one request, because an open menu closes when the focus moves.
        await InvokeAsync<object>(
            session,
            SwingAgentMethods.ChooseMenu,
            parameters,
            cancellationToken
        ).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a method of the agent that needs nothing but the control.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The control.</param>
    /// <param name="method">One of <see cref="SwingAgentMethods"/>.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled the change.</returns>
    public Task InvokeMethodAsync(
        string session,
        string element,
        string method,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element
        };

        return InvokeAsync<object>(session, method, parameters, cancellationToken);
    }

    /// <summary>
    /// Reads an allowed property of a control, or writes it when the request has a value.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The control.</param>
    /// <param name="model">The property and its new value.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The value, or null after writing.</returns>
    public Task<object> InvokePropertyAsync(
        string session,
        string element,
        SwingPropertyModel model,
        CancellationToken cancellationToken
    )
    {
        var method = model.Value is null
            ? SwingAgentMethods.GetProperty
            : SwingAgentMethods.SetProperty;
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["member"] = model.Name,
            ["value"] = model.Value
        };

        return InvokeAsync<object>(session, method, parameters, cancellationToken);
    }

    /// <summary>
    /// Releases the keys and buttons that earlier actions left pressed.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when everything is released.</returns>
    public Task RemoveActionsAsync(string session, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, object>
        {
            ["real"] = sessions.GetSession(session).Options.RealInput
        };

        return InvokeAsync<object>(
            session,
            SwingAgentMethods.ReleaseInput,
            parameters,
            cancellationToken
        );
    }

    /// <summary>
    /// Plays keys, pointer and wheel.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="model">The actions.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled every action.</returns>
    public async Task SendActionsAsync(
        string session,
        ActionsModel model,
        CancellationToken cancellationToken
    )
    {
        // Check everything first, so a mistake at the end does not leave half of the actions behind.
        var ticks = InputActionsFactory.NewSteps(model);

        // Read the window and the mode once, so all steps of one request use the same.
        var window = await windows.GetWindowAsync(session, cancellationToken).ConfigureAwait(false);
        var isReal = sessions.GetSession(session).Options.RealInput;
        var steps = new List<Dictionary<string, object>>();

        // Collect the steps up to the next pause, because one message keeps them close together in time.
        foreach (var (tickSteps, pause) in ticks)
        {
            steps.AddRange(tickSteps);

            // Without a pause, the next tick can join the same message.
            if (pause == TimeSpan.Zero)
            {
                continue;
            }

            // Wait here and not in the application, so a long pause does not count as a slow answer.
            await SendStepsAsync(
                session,
                window.Reference,
                steps,
                isReal,
                cancellationToken
            ).ConfigureAwait(false);
            steps.Clear();

            // Rest here and not in the agent, so the application stays free meanwhile.
            await Task.Delay(pause, cancellationToken).ConfigureAwait(false);
        }

        // Send what is left after the last pause.
        await SendStepsAsync(
            session,
            window.Reference,
            steps,
            isReal,
            cancellationToken
        ).ConfigureAwait(false);
    }

    /// <summary>
    /// Opens a folder of a tree and waits for its content.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The node.</param>
    /// <param name="model">The time for nodes that load late. Can be null.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the folder is open.</returns>
    public Task SetExpandedAsync(
        string session,
        string element,
        SwingWaitModel model,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["wait"] = GetWait(session, model)
        };

        return InvokeAsync<object>(
            session,
            SwingAgentMethods.Expand,
            parameters,
            cancellationToken
        );
    }

    /// <summary>
    /// Chooses files in a file chooser and confirms it.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="element">The file chooser.</param>
    /// <param name="model">The files.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>A task that completes when the application handled the choice.</returns>
    public Task SetFilesAsync(
        string session,
        string element,
        SwingFilesModel model,
        CancellationToken cancellationToken
    )
    {
        var parameters = new Dictionary<string, object>
        {
            ["ref"] = element,
            ["paths"] = model.Paths
        };

        return InvokeAsync<object>(
            session,
            SwingAgentMethods.ChooseFiles,
            parameters,
            cancellationToken
        );
    }

    // Requires a path without gaps.
    private static string[] GetPath(SwingPathModel model)
    {
        // Accept only a complete path, because a missing name matches nothing.
        var isComplete = model.Path is { Length: > 0 }
            && Array.IndexOf(model.Path, value: null) < 0;

        if (isComplete)
        {
            return model.Path;
        }

        const string message = "The request requires a 'path' with at least one text.";
        throw new SwingDriverException(
            WebDriverErrorCodes.InvalidArgument,
            errorKind: null,
            message
        );
    }

    // Requires a wait that ends before the request itself does, or else the client only sees a timeout.
    private int GetWait(string session, SwingWaitModel model)
    {
        var wait = model?.Timeout ?? DefaultWait;
        var limit = sessions.GetSession(session).CommandTimeout;

        // Accept only a wait that ends before the command does, so the caller gets the real reason.
        var isInTime = wait >= 0 && wait < limit.TotalMilliseconds;

        if (isInTime)
        {
            return wait;
        }

        var message = $"The timeout must be at least 0 and less than {limit.TotalMilliseconds} milliseconds.";
        throw new SwingDriverException(
            WebDriverErrorCodes.InvalidArgument,
            errorKind: null,
            message
        );
    }

    // Calls the agent of a session, which has to be open.
    private Task<T> InvokeAsync<T>(
        string session,
        string method,
        object parameters,
        CancellationToken cancellationToken
    )
    {
        return sessions.GetSession(session).InvokeAsync<T>(method, parameters, cancellationToken);
    }

    // Sends the steps between two pauses, if there are any.
    private Task SendStepsAsync(
        string session,
        string window,
        List<Dictionary<string, object>> steps,
        bool isReal,
        CancellationToken cancellationToken
    )
    {
        // Two pauses in a row leave nothing to send.
        if (steps.Count == 0)
        {
            return Task.CompletedTask;
        }

        var parameters = new Dictionary<string, object>
        {
            ["ref"] = window,
            ["steps"] = steps,
            ["real"] = isReal
        };

        return InvokeAsync<object>(
            session,
            SwingAgentMethods.PlayInput,
            parameters,
            cancellationToken
        );
    }
    #endregion
}
