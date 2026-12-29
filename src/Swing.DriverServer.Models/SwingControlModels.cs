using System.Collections.Generic;
using System.Text.Json;

namespace Swing.DriverServer.Models;

/// <summary>
/// Calls a method of a control.
/// </summary>
public class SwingCallModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the arguments: whole numbers and flags. Null and empty mean none.
    /// </summary>
    public JsonElement[] Arguments { get; set; }

    /// <summary>
    /// Gets or sets the name of the method, such as <c>selectAll</c>.
    /// </summary>
    public string Member { get; set; }
    #endregion
}

/// <summary>
/// Names a cell of a table by its row and column, or a row when there is no column.
/// </summary>
public class SwingCellModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the column: its header as a text or its position as a number. Null names the whole row.
    /// </summary>
    public JsonElement? Column { get; set; }

    /// <summary>
    /// Gets or sets the position of the row in the order the user sees. Null searches with <see cref="Where"/>.
    /// </summary>
    public int? Row { get; set; }

    /// <summary>
    /// Gets or sets the texts of the row by the header of their column. Used when <see cref="Row"/> is null.
    /// </summary>
    public Dictionary<string, string> Where { get; set; }
    #endregion
}

/// <summary>
/// Names the files for a file chooser.
/// </summary>
public class SwingFilesModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the full paths on the machine of the application.
    /// </summary>
    public string[] Paths { get; set; }
    #endregion
}

/// <summary>
/// Names an entry of a list or a combo box, or a tab.
/// </summary>
public class SwingItemModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the position from 0. Used when <see cref="Text"/> is null.
    /// </summary>
    public int? Index { get; set; }

    /// <summary>
    /// Gets or sets the exact text. The first match wins.
    /// </summary>
    public string Text { get; set; }
    #endregion
}

/// <summary>
/// Names a place on the screen.
/// </summary>
public class SwingPointModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the handle of the window in front at this place, or null to prefer the current window.
    /// </summary>
    /// <remarks>
    /// Java does not tell which of two overlapping windows is in front. A client that knows it names the window here.
    /// </remarks>
    public string Window { get; set; }

    /// <summary>
    /// Gets or sets the horizontal position in the coordinates that element rectangles use.
    /// </summary>
    public int X { get; set; }

    /// <summary>
    /// Gets or sets the vertical position in the coordinates that element rectangles use.
    /// </summary>
    public int Y { get; set; }
    #endregion
}

/// <summary>
/// Reads or writes a property of a control.
/// </summary>
public class SwingPropertyModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the name of the property, such as <c>value</c>.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the new value: a whole number or a flag. Null reads the property.
    /// </summary>
    public JsonElement? Value { get; set; }
    #endregion
}

/// <summary>
/// Limits the wait for something the application loads late.
/// </summary>
public class SwingWaitModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the time in milliseconds. Null waits 3 seconds.
    /// </summary>
    public int? Timeout { get; set; }
    #endregion
}

/// <summary>
/// Names a node of a tree or an item of a menu by the texts that lead to it.
/// </summary>
public class SwingPathModel : SwingWaitModel
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the exact texts from the top.
    /// </summary>
    public string[] Path { get; set; }
    #endregion
}
