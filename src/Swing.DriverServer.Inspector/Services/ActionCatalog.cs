using System;
using System.Collections.Generic;

using Swing.DriverServer.Inspector.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Decides which actions the inspector offers for a control, and lists the keys it can send.
/// </summary>
/// <remarks>
/// The actions are commands of the driver. The names of those without input are also the last part of their route.
/// </remarks>
public static class ActionCatalog
{
    #region *** Constants    ***
    /// <summary>
    /// Brings an internal frame to the front.
    /// </summary>
    public const string Activate = "activate";

    /// <summary>
    /// Removes the text.
    /// </summary>
    public const string Clear = "clear";

    /// <summary>
    /// Clicks the control.
    /// </summary>
    public const string Click = "click";

    /// <summary>
    /// Closes an internal frame.
    /// </summary>
    public const string Close = "close";

    /// <summary>
    /// Closes a tree node.
    /// </summary>
    public const string Collapse = "collapse";

    /// <summary>
    /// Opens a tree node.
    /// </summary>
    public const string Expand = "expand";

    /// <summary>
    /// Maximizes an internal frame.
    /// </summary>
    public const string Maximize = "maximize";

    /// <summary>
    /// Gives an internal frame its normal size.
    /// </summary>
    public const string Restore = "restore";

    /// <summary>
    /// Selects the entry or the tab with the text.
    /// </summary>
    public const string SelectItem = "selectItem";

    /// <summary>
    /// Types the text.
    /// </summary>
    public const string SendText = "sendText";

    // The controls whose entries are found by text.
    private static readonly HashSet<string> ItemTypes = new(StringComparer.Ordinal)
    {
        "JComboBox",
        "JList",
        "JTabbedPane"
    };
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the keys a user presses in a form, with the characters that W3C defines for them.
    /// </summary>
    public static IReadOnlyList<KeyEntry> Keys { get; } =
    [
        new KeyEntry("\uE007", "Enter"),
        new KeyEntry("\uE004", "Tab"),
        new KeyEntry("\uE00C", "Escape"),
        new KeyEntry(" ", "Space"),
        new KeyEntry("\uE003", "Backspace"),
        new KeyEntry("\uE017", "Delete"),
        new KeyEntry("\uE013", "Up"),
        new KeyEntry("\uE015", "Down"),
        new KeyEntry("\uE012", "Left"),
        new KeyEntry("\uE014", "Right"),
        new KeyEntry("\uE011", "Home"),
        new KeyEntry("\uE010", "End"),
        new KeyEntry("\uE00E", "Page Up"),
        new KeyEntry("\uE00F", "Page Down"),
        new KeyEntry("\uE031", "F1"),
        new KeyEntry("\uE032", "F2"),
        new KeyEntry("\uE033", "F3"),
        new KeyEntry("\uE034", "F4"),
        new KeyEntry("\uE035", "F5"),
        new KeyEntry("\uE036", "F6"),
        new KeyEntry("\uE037", "F7"),
        new KeyEntry("\uE038", "F8"),
        new KeyEntry("\uE039", "F9"),
        new KeyEntry("\uE03A", "F10"),
        new KeyEntry("\uE03B", "F11"),
        new KeyEntry("\uE03C", "F12")
    ];
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Lists the actions for a control.
    /// </summary>
    /// <param name="type">The type of the control.</param>
    /// <param name="isEditable">Whether the control accepts text.</param>
    /// <param name="isWindow">Whether the control is the application or a window, which cannot be clicked.</param>
    /// <returns>The actions in the order of their buttons.</returns>
    public static IList<QuickAction> GetActions(string type, bool isEditable, bool isWindow)
    {
        var actions = new List<QuickAction>();

        if (isWindow)
        {
            return actions;
        }

        actions.Add(new QuickAction(Click, "Click"));

        if (isEditable)
        {
            actions.Add(new QuickAction(SendText, "Type text"));
            actions.Add(new QuickAction(Clear, "Clear"));
        }

        if (ItemTypes.Contains(type))
        {
            actions.Add(new QuickAction(SelectItem, "Select entry"));
        }

        if (type == "Node")
        {
            actions.Add(new QuickAction(Expand, "Expand"));
            actions.Add(new QuickAction(Collapse, "Collapse"));
        }

        if (type == "JInternalFrame")
        {
            actions.Add(new QuickAction(Activate, "Bring to front"));
            actions.Add(new QuickAction(Maximize, "Maximize"));
            actions.Add(new QuickAction(Restore, "Restore"));
            actions.Add(new QuickAction(Close, "Close"));
        }

        return actions;
    }
    #endregion
}
