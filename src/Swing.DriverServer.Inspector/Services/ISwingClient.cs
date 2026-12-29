using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Xml.Linq;

using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Gives the inspector the commands of one driver session, whether the driver runs inside the inspector or elsewhere.
/// </summary>
/// <remarks>
/// Both implementations end in the same driver code, so the inspector never has its own idea of what a locator finds.
/// Disposing ends the session when the inspector created it, and leaves it alone otherwise.
/// </remarks>
public interface ISwingClient : IAsyncDisposable
{
    #region *** Properties   ***
    /// <summary>
    /// Gets the name for the source selector.
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Gets the parts of the window that work with this session.
    /// </summary>
    SourceFeatures Features { get; }

    /// <summary>
    /// Gets a value indicating whether the inspector created the session and therefore ends it.
    /// </summary>
    bool IsOwner { get; }

    /// <summary>
    /// Gets the process of the application, or 0 when it is unknown.
    /// </summary>
    int ProcessId { get; }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Removes the text of a control.
    /// </summary>
    /// <param name="element">The reference of the control.</param>
    /// <returns>A task that ends when the application did it.</returns>
    Task ClearElementAsync(string element);

    /// <summary>
    /// Finds a control by a place on the screen.
    /// </summary>
    /// <param name="point">The place in the coordinates of Java.</param>
    /// <returns>The reference, or null when there is no control.</returns>
    Task<string> FindElementAtAsync(SwingPointModel point);

    /// <summary>
    /// Finds every control that a locator matches.
    /// </summary>
    /// <param name="locator">The locator.</param>
    /// <returns>The references in the order of the page source.</returns>
    Task<IReadOnlyList<string>> FindElementsAsync(LocatorModel locator);

    /// <summary>
    /// Finds an entry or a tab inside a control.
    /// </summary>
    /// <param name="element">The reference of the control.</param>
    /// <param name="text">The text of the entry.</param>
    /// <returns>The reference of the entry.</returns>
    Task<string> FindItemAsync(string element, string text);

    /// <summary>
    /// Reads one attribute of a control.
    /// </summary>
    /// <param name="element">The reference of the control.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <returns>The value, or null.</returns>
    Task<string> GetAttributeAsync(string element, string name);

    /// <summary>
    /// Reads the controls of every open window.
    /// </summary>
    /// <returns>The page source.</returns>
    Task<XDocument> GetDocumentAsync();

    /// <summary>
    /// Reads the reference of the current window.
    /// </summary>
    /// <returns>The window handle.</returns>
    Task<string> GetWindowAsync();

    /// <summary>
    /// Clicks a control.
    /// </summary>
    /// <param name="element">The reference of the control.</param>
    /// <returns>A task that ends when the application did it.</returns>
    Task InvokeClickAsync(string element);

    /// <summary>
    /// Runs one of the commands that take no input, such as <c>expand</c> or <c>activate</c>.
    /// </summary>
    /// <param name="element">The reference of the control.</param>
    /// <param name="command">The last part of the route.</param>
    /// <returns>A task that ends when the application did it.</returns>
    Task InvokeCommandAsync(string element, string command);

    /// <summary>
    /// Calls a method, or reads or writes a property. The driver refuses members it does not know.
    /// </summary>
    /// <param name="element">The reference of the control.</param>
    /// <param name="invocation">The call.</param>
    /// <returns>The result as text.</returns>
    Task<string> InvokeMemberAsync(string element, MemberInvocation invocation);

    /// <summary>
    /// Chooses an item from the menu bar of the current window.
    /// </summary>
    /// <param name="path">The texts of the menus and the item.</param>
    /// <returns>A task that ends when the application did it.</returns>
    Task InvokeMenuAsync(string[] path);

    /// <summary>
    /// Takes a picture of the current window.
    /// </summary>
    /// <returns>The PNG image.</returns>
    Task<byte[]> NewScreenshotAsync();

    /// <summary>
    /// Types into a control.
    /// </summary>
    /// <param name="element">The reference of the control.</param>
    /// <param name="text">The text, which can contain the key characters of W3C.</param>
    /// <returns>A task that ends when the application did it.</returns>
    Task SendTextAsync(string element, string text);

    /// <summary>
    /// Maximizes the current window.
    /// </summary>
    /// <returns>A task that ends when the application did it.</returns>
    Task SetMaximizedAsync();

    /// <summary>
    /// Makes a window the current one and brings it to the front.
    /// </summary>
    /// <param name="window">The window handle.</param>
    /// <returns>A task that ends when the application did it.</returns>
    Task SwitchWindowAsync(string window);
    #endregion
}
