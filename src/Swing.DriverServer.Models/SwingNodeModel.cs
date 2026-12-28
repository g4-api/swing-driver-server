using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Swing.DriverServer.Models;

/// <summary>
/// Describes one window or control as the agent reads it. Members that a control does not have are null.
/// </summary>
public class SwingNodeModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the visible controls inside this one. Null when there are none or when they were not read.
    /// </summary>
    public IReadOnlyList<SwingNodeModel> Children { get; set; }

    /// <summary>
    /// Gets or sets the class of the application behind the control.
    /// </summary>
    public string ClassName { get; set; }

    /// <summary>
    /// Gets or sets the header of the column of a cell. Null for everything else.
    /// </summary>
    public string Column { get; set; }

    /// <summary>
    /// Gets or sets the number of columns of a table. Null for other controls.
    /// </summary>
    public int? ColumnCount { get; set; }

    /// <summary>
    /// Gets or sets whether the user can edit the text. Null for controls without editable text.
    /// </summary>
    public bool? Editable { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the control accepts input.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets whether a node of a tree is open. Null for everything else.
    /// </summary>
    public bool? Expanded { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the control has the keyboard focus.
    /// </summary>
    public bool Focused { get; set; }

    /// <summary>
    /// Gets or sets the height in the coordinates of Java, which are not scaled pixels.
    /// </summary>
    public int Height { get; set; }

    /// <summary>
    /// Gets or sets the path from the window to the control, such as <c>/JFrame[0]/JRootPane[0]</c>.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the position of a row, cell, node, entry or tab inside its parent. Null for controls.
    /// </summary>
    public int? Index { get; set; }

    /// <summary>
    /// Gets or sets the number of entries or tabs. Null for controls without them.
    /// </summary>
    public int? ItemCount { get; set; }

    /// <summary>
    /// Gets or sets the text of the label that belongs to the control.
    /// </summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets whether a node of a tree can have no children. Null for everything else.
    /// </summary>
    public bool? Leaf { get; set; }

    /// <summary>
    /// Gets or sets whether a dialog blocks its application. Null for everything but dialogs.
    /// </summary>
    public bool? Modal { get; set; }

    /// <summary>
    /// Gets or sets the name that the developer gave the control.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the control has too many items to list, so only the visible ones are children.
    /// </summary>
    public bool? Partial { get; set; }

    /// <summary>
    /// Gets or sets the reference that identifies the control for its lifetime.
    /// </summary>
    [JsonPropertyName("ref")]
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets the number of rows of a table, or of open nodes of a tree. Null for other controls.
    /// </summary>
    public int? RowCount { get; set; }

    /// <summary>
    /// Gets or sets whether a button or an item is selected. Null for other controls.
    /// </summary>
    public bool? Selected { get; set; }

    /// <summary>
    /// Gets or sets the text, cut after 4096 characters. Null for passwords, which are never read.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the tooltip.
    /// </summary>
    public string Tooltip { get; set; }

    /// <summary>
    /// Gets or sets the Swing or AWT class, such as <c>JButton</c>, also for a class derived from it.
    /// </summary>
    public string Type { get; set; }

    /// <summary>
    /// Gets or sets the position of a slider, spinner, scroll bar or progress bar. Null for other controls.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets the width in the coordinates of Java, which are not scaled pixels.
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
