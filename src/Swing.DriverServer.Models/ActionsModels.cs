/*
 * RESOURCES
 * https://www.w3.org/TR/webdriver/#actions
 */
using System.Text.Json;

namespace Swing.DriverServer.Models;

/// <summary>
/// Holds the input sources of one actions request.
/// </summary>
public class ActionsModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the sources, which act at the same time.
    /// </summary>
    public ActionSourceModel[] Actions { get; set; }
    #endregion
}

/// <summary>
/// Holds the actions of one input source.
/// </summary>
public class ActionSourceModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the actions in their order.
    /// </summary>
    public ActionModel[] Actions { get; set; }

    /// <summary>
    /// Gets or sets the name the client gave the source.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the settings of a pointer. Null means a mouse.
    /// </summary>
    public ActionParametersModel Parameters { get; set; }

    /// <summary>
    /// Gets or sets the kind: <c>key</c>, <c>pointer</c>, <c>wheel</c> or <c>none</c>.
    /// </summary>
    public string Type { get; set; }
    #endregion
}

/// <summary>
/// Holds the settings of a pointer.
/// </summary>
public class ActionParametersModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the kind of the pointer. Null means <c>mouse</c>, the only one Swing knows.
    /// </summary>
    public string PointerType { get; set; }
    #endregion
}

/// <summary>
/// Describes one action. Which members count depends on <see cref="Type"/>.
/// </summary>
public class ActionModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the button: 0 left, 1 middle, 2 right.
    /// </summary>
    public int Button { get; set; }

    /// <summary>
    /// Gets or sets the horizontal distance of a wheel in pixels.
    /// </summary>
    public int DeltaX { get; set; }

    /// <summary>
    /// Gets or sets the vertical distance of a wheel in pixels.
    /// </summary>
    public int DeltaY { get; set; }

    /// <summary>
    /// Gets or sets the time in milliseconds.
    /// </summary>
    public int? Duration { get; set; }

    /// <summary>
    /// Gets or sets the start of a movement: <c>viewport</c>, <c>pointer</c> or an element. Null means the viewport.
    /// </summary>
    public JsonElement? Origin { get; set; }

    /// <summary>
    /// Gets or sets the kind of the action, such as <c>pointerDown</c>.
    /// </summary>
    public string Type { get; set; }

    /// <summary>
    /// Gets or sets the key.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets the horizontal position.
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// Gets or sets the vertical position.
    /// </summary>
    public double Y { get; set; }
    #endregion
}
