using System.Collections.Generic;
using System.Text.Json;

namespace Swing.DriverServer.Models;

/// <summary>
/// Carries the capabilities of a new session as W3C clients send them.
/// </summary>
public class NewSessionModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the requested capabilities.
    /// </summary>
    public CapabilitiesModel Capabilities { get; set; }
    #endregion
}

/// <summary>
/// Holds the two capability groups of the W3C protocol.
/// </summary>
public class CapabilitiesModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the capabilities that always apply. Null when the client sends none.
    /// </summary>
    public Dictionary<string, JsonElement> AlwaysMatch { get; set; }

    /// <summary>
    /// Gets or sets the alternatives. The driver uses the first one. Null when the client sends none.
    /// </summary>
    public Dictionary<string, JsonElement>[] FirstMatch { get; set; }
    #endregion
}

/// <summary>
/// Holds the <c>swing:options</c> capability: either the application to start or the one to attach to.
/// </summary>
public class SwingOptionsModel : SwingLaunchOptionsModel
{
    #region *** Constants    ***
    /// <summary>
    /// The name of the capability.
    /// </summary>
    public const string CapabilityName = "swing:options";
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the running application to attach to. Null starts an application instead.
    /// </summary>
    public SwingAttachOptionsModel Attach { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the actions route moves the real mouse and presses the real keys.
    /// </summary>
    /// <remarks>
    /// The default sends events to the application only, so the person at the computer can go on working.
    /// </remarks>
    public bool RealInput { get; set; }

    /// <summary>
    /// Gets or sets the time in milliseconds until the first window is open. Null uses the setting of the server.
    /// </summary>
    public int? StartTimeout { get; set; }
    #endregion
}

/// <summary>
/// Holds a locator as W3C clients send it.
/// </summary>
public class LocatorModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the strategy, such as <c>xpath</c>.
    /// </summary>
    public string Using { get; set; }

    /// <summary>
    /// Gets or sets the expression of the strategy.
    /// </summary>
    public string Value { get; set; }
    #endregion
}

/// <summary>
/// Holds the text a client types into an element.
/// </summary>
public class ElementValueModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the text. Characters from U+E000 on are special keys.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the text in the form of older clients, one item per key. Used when <see cref="Text"/> is null.
    /// </summary>
    public string[] Value { get; set; }
    #endregion
}

/// <summary>
/// Names the window a client switches to.
/// </summary>
public class WindowHandleModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the handle, or the exact title of the window.
    /// </summary>
    public string Handle { get; set; }

    /// <summary>
    /// Gets or sets the handle in the form of older clients. Used when <see cref="Handle"/> is null.
    /// </summary>
    public string Name { get; set; }
    #endregion
}

/// <summary>
/// Describes the place and size of a window or a control in the coordinates of Java.
/// </summary>
public class RectangleModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the height.
    /// </summary>
    public int Height { get; set; }

    /// <summary>
    /// Gets or sets the width.
    /// </summary>
    public int Width { get; set; }

    /// <summary>
    /// Gets or sets the horizontal position on the screen.
    /// </summary>
    public int X { get; set; }

    /// <summary>
    /// Gets or sets the vertical position on the screen.
    /// </summary>
    public int Y { get; set; }
    #endregion
}
