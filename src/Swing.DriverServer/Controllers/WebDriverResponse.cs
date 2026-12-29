using System.Collections.Generic;

using Microsoft.AspNetCore.Mvc;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Controllers;

/// <summary>
/// Creates the successful responses of the W3C protocol, which carry their result in <c>value</c>.
/// </summary>
internal static class WebDriverResponse
{
    #region *** Constants    ***
    // The member that marks an object as an element for every W3C client.
    private const string ElementKey = "element-6066-11e4-a52e-4f735466cecf";
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Wraps a result.
    /// </summary>
    /// <param name="value">The result, or null when the command has none.</param>
    /// <returns>The response.</returns>
    public static IActionResult New(object value)
    {
        return new JsonResult(new Dictionary<string, object>
        {
            ["value"] = value
        });
    }

    /// <summary>
    /// Creates the reference to an element.
    /// </summary>
    /// <param name="node">The control.</param>
    /// <returns>The reference object.</returns>
    public static Dictionary<string, string> NewElement(SwingNodeModel node)
    {
        return new Dictionary<string, string>
        {
            [ElementKey] = node.Reference
        };
    }

    /// <summary>
    /// Creates the rectangle of a control.
    /// </summary>
    /// <param name="node">The control.</param>
    /// <returns>The rectangle.</returns>
    public static RectangleModel NewRectangle(SwingNodeModel node)
    {
        return new RectangleModel
        {
            Height = node.Height,
            Width = node.Width,
            X = node.X,
            Y = node.Y
        };
    }
    #endregion
}
