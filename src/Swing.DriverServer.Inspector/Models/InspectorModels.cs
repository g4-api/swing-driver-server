using System;
using System.Collections.Generic;

using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.Models;

/// <summary>
/// Describes one control for the tree and for the header of the details.
/// </summary>
public class ElementSummary
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the path of the control, which is also its <c>id</c> locator.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the control has children.
    /// </summary>
    public bool IsContainer { get; set; }

    /// <summary>
    /// Gets or sets the name the developer gave the control. Empty when there is none.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the visible text. The driver never returns the text of a password field.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the type, such as <c>JButton</c>.
    /// </summary>
    public string Type { get; set; } = string.Empty;
    #endregion
}

/// <summary>
/// Represents one row of the property grid.
/// </summary>
public class PropertyEntry
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets a value indicating whether the row belongs to the short view.
    /// </summary>
    public bool IsBasic { get; set; }

    /// <summary>
    /// Gets or sets the attribute name, exactly as a locator uses it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the value as text.
    /// </summary>
    public string Value { get; set; }
    #endregion
}

/// <summary>
/// Holds everything the details show about one control at one moment.
/// </summary>
public class ElementSnapshot
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the actions the driver offers for this control.
    /// </summary>
    public IList<QuickAction> Actions { get; set; } = [];

    /// <summary>
    /// Gets or sets the paths of the parents, from the application down.
    /// </summary>
    public IList<string> AncestorIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the place on the desktop in physical pixels, for the frame around the control.
    /// </summary>
    public RectangleModel DesktopRectangle { get; set; } = new();

    /// <summary>
    /// Gets or sets the property rows.
    /// </summary>
    public IList<PropertyEntry> Properties { get; set; } = [];

    /// <summary>
    /// Gets or sets the place on the screen in the coordinates of Java, for the screenshot.
    /// </summary>
    public RectangleModel Rectangle { get; set; } = new();

    /// <summary>
    /// Gets or sets the summary of the control.
    /// </summary>
    public ElementSummary Summary { get; set; } = new();

    /// <summary>
    /// Gets or sets the path of the window that holds the control. Empty for the application itself.
    /// </summary>
    public string WindowId { get; set; } = string.Empty;
    #endregion
}

/// <summary>
/// Represents a control that a cursor position or a locator found.
/// </summary>
public class HitResult
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the place on the desktop in physical pixels.
    /// </summary>
    public RectangleModel DesktopRectangle { get; set; } = new();

    /// <summary>
    /// Gets or sets the path of the control.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the place on the screen in the coordinates of Java.
    /// </summary>
    public RectangleModel Rectangle { get; set; } = new();

    /// <summary>
    /// Gets or sets the summary of the control.
    /// </summary>
    public ElementSummary Summary { get; set; } = new();
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Tests whether another result is the same control. The place and the text do not count, because they change.
    /// </summary>
    /// <param name="other">The other result, or null.</param>
    /// <returns><see langword="true"/> for the same control.</returns>
    public bool TestSameTarget(HitResult other)
    {
        return other is not null && string.Equals(Id, other.Id, StringComparison.Ordinal);
    }
    #endregion
}

/// <summary>
/// Represents a cursor position.
/// </summary>
/// <param name="X">The horizontal position: physical pixels on the desktop, or Java coordinates without a window.</param>
/// <param name="Y">The vertical position in the same unit.</param>
/// <param name="WindowHandle">The native window under the cursor, or 0 for a position on the screenshot.</param>
public record InspectorPoint(int X, int Y, long WindowHandle);

/// <summary>
/// Represents one suggested locator with the result of its check.
/// </summary>
public class LocatorCandidate
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets a value indicating whether the locator finds the selected control and nothing else.
    /// </summary>
    public bool IsUnique { get; set; }

    /// <summary>
    /// Gets or sets the number of controls the driver found.
    /// </summary>
    public int MatchCount { get; set; }

    /// <summary>
    /// Gets or sets the locator strategy.
    /// </summary>
    public string Strategy { get; set; }

    /// <summary>
    /// Gets or sets the locator value.
    /// </summary>
    public string Value { get; set; }
    #endregion
}

/// <summary>
/// Represents a button of the actions tab.
/// </summary>
/// <param name="Id">One of the names in <c>ActionCatalog</c>.</param>
/// <param name="Label">The text of the button.</param>
public record QuickAction(string Id, string Label);

/// <summary>
/// Represents a key the inspector can send to a control.
/// </summary>
/// <param name="Text">The character that W3C defines for the key.</param>
/// <param name="Name">The name for the user.</param>
public record KeyEntry(string Text, string Name)
{
    /// <summary>
    /// Returns the text of the selector, which a screen reader also reads.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Name;
    }
}

/// <summary>
/// Represents the saved settings of a driver session.
/// </summary>
public class CapabilitySet
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the capabilities as JSON.
    /// </summary>
    public string Capabilities { get; set; } = "{}";

    /// <summary>
    /// Gets or sets the address of the driver.
    /// </summary>
    public string DriverUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the unique name the user chose.
    /// </summary>
    public string Name { get; set; } = string.Empty;
    #endregion

    /// <summary>
    /// Returns the text of the selector, which a screen reader also reads.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Name;
    }
}

/// <summary>
/// Represents a running Swing application in a picker.
/// </summary>
/// <param name="Application">The application that the driver found.</param>
public record ApplicationOption(SwingApplicationModel Application)
{
    /// <summary>
    /// Gets the text of the picker: the title of a window, or else the main class, and the process.
    /// </summary>
    public string Display
    {
        get
        {
            var title = Application.WindowTitles.Count > 0
                ? Application.WindowTitles[0]
                : Application.MainClass;
            var bits = Application.Is32Bit
                ? ", 32-bit"
                : string.Empty;

            return $"{title}  (process {Application.ProcessId}{bits})";
        }
    }

    /// <summary>
    /// Returns the text of the selector, which a screen reader also reads.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Display;
    }
}

/// <summary>
/// Tells the window which parts it shows for the selected source.
/// </summary>
public class SourceFeatures
{
    #region *** Properties   ***
    /// <summary>
    /// Gets a value indicating whether the application runs on this desktop, so hovering and frames work there.
    /// </summary>
    public bool HasDesktopOverlay { get; init; }

    /// <summary>
    /// Gets a value indicating whether the source shows a screenshot.
    /// </summary>
    public bool HasScreenCanvas { get; init; }
    #endregion
}

/// <summary>
/// Represents a picture of a window and its place on the screen.
/// </summary>
public class ScreenCapture
{
    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the PNG image.
    /// </summary>
    public byte[] Image { get; set; } = [];

    /// <summary>
    /// Gets or sets the path of the window.
    /// </summary>
    public string WindowId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the place of the window in the coordinates of Java.
    /// </summary>
    public RectangleModel WindowRectangle { get; set; } = new();
    #endregion
}

/// <summary>
/// Represents a call of the member invoker.
/// </summary>
public class MemberInvocation
{
    #region *** Constants    ***
    /// <summary>
    /// Reads a property.
    /// </summary>
    public const string GetProperty = "Get property";

    /// <summary>
    /// Calls a method.
    /// </summary>
    public const string Method = "Method";

    /// <summary>
    /// Writes a property.
    /// </summary>
    public const string SetProperty = "Set property";
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the arguments, or the one value of a property.
    /// </summary>
    public object[] Arguments { get; set; } = [];

    /// <summary>
    /// Gets or sets the kind of call.
    /// </summary>
    public string Kind { get; set; } = Method;

    /// <summary>
    /// Gets or sets the name of the member.
    /// </summary>
    public string Name { get; set; }
    #endregion
}
