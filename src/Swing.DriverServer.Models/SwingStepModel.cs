using System.Collections.Generic;
using System.Text.Json;

namespace Swing.DriverServer.Models;

/// <summary>
/// Describes one thing the user did, as a step that a flow can repeat.
/// </summary>
/// <remarks>
/// The agent describes the control before the application reacts, so the step is right also when the click closed the
/// window.
/// </remarks>
public sealed class SwingStepModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the locators of the control, the most stable one first. Each found only this control.
    /// </summary>
    public string[] Locators { get; set; }

    /// <summary>
    /// Gets or sets the G4 action that repeats the step, such as <c>InvokeClick</c>.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the control with the controls around it, from the window down. The last one is the control.
    /// </summary>
    public SwingNodeModel[] Nodes { get; set; }

    /// <summary>
    /// Gets or sets the time at which the user started, in milliseconds since 1970.
    /// </summary>
    public long Time { get; set; }

    /// <summary>
    /// Gets or sets the kind of input: <c>Mouse</c>, <c>Keyboard</c> or <c>Form</c>.
    /// </summary>
    public string Type { get; set; }

    /// <summary>
    /// Gets or sets what the action needs, such as <c>text</c> or <c>path</c>. The members depend on the action. The
    /// text of a password field is always <c>***</c>.
    /// </summary>
    public Dictionary<string, JsonElement> Value { get; set; }
    #endregion
}
