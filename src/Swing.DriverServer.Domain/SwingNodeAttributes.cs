using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Domain;

/// <summary>
/// Names the attributes of a control in one place, so the document and the attribute route always agree.
/// </summary>
public static class SwingNodeAttributes
{
    #region *** Methods      ***
    /// <summary>
    /// Returns one attribute.
    /// </summary>
    /// <param name="node">The control.</param>
    /// <param name="name">The name in any casing.</param>
    /// <returns>The value, or null when the control does not have the attribute.</returns>
    public static string GetAttribute(SwingNodeModel node, string name)
    {
        return GetAttributes(node)
            .Where(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(i => i.Value)
            .FirstOrDefault();
    }

    /// <summary>
    /// Returns every attribute the control has.
    /// </summary>
    /// <param name="node">The control.</param>
    /// <returns>The names and values. A flag is <c>true</c> or <c>false</c>.</returns>
    public static IEnumerable<(string Name, string Value)> GetAttributes(SwingNodeModel node)
    {
        ArgumentNullException.ThrowIfNull(argument: node);

        (string Name, string Value)[] attributes =
        [
            ("id", node.Id),
            ("type", node.Type),
            ("className", node.ClassName),
            ("name", node.Name),
            ("text", node.Text),
            ("label", node.Label),
            ("tooltip", node.Tooltip),
            ("enabled", ConvertToText(node.Enabled)),
            ("focused", ConvertToText(node.Focused)),
            ("selected", ConvertToText(node.Selected)),
            ("editable", ConvertToText(node.Editable)),
            ("modal", ConvertToText(node.Modal)),
            ("value", node.Value),
            ("index", ConvertToText(node.Index)),
            ("column", node.Column),
            ("expanded", ConvertToText(node.Expanded)),
            ("leaf", ConvertToText(node.Leaf)),
            ("rowCount", ConvertToText(node.RowCount)),
            ("columnCount", ConvertToText(node.ColumnCount)),
            ("itemCount", ConvertToText(node.ItemCount)),
            ("partial", ConvertToText(node.Partial)),
            ("x", ConvertToText(node.X)),
            ("y", ConvertToText(node.Y)),
            ("width", ConvertToText(node.Width)),
            ("height", ConvertToText(node.Height))
        ];

        // Leave out what the control does not have, so its attribute does not exist.
        return attributes.Where(i => i.Value is not null);
    }

    // Writes a flag the way XPath expressions compare it.
    private static string ConvertToText(bool? value)
    {
        return value switch
        {
            true => "true",
            false => "false",
            null => null
        };
    }

    // Writes a number the same way on every machine.
    private static string ConvertToText(int? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture);
    }
    #endregion
}
