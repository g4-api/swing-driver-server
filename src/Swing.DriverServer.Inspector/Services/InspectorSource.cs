using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Inspector.Native;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.Services;

/// <summary>
/// Shows one application to the window: its tree, its controls under the cursor and its actions.
/// </summary>
/// <remarks>
/// The source works on the page source of the driver, so the tree and the properties are what locators search. It keeps
/// the last page source for a short time, because hovering asks for it often.
/// </remarks>
/// <param name="client">The commands of the session. Owned by this source.</param>
/// <param name="getWindows">Lists the visible native windows of a process.</param>
public sealed class InspectorSource(
    ISwingClient client,
    Func<int, IReadOnlyList<DesktopMap.NativeWindow>> getWindows
) : IAsyncDisposable
{
    #region *** Constants    ***
    /// <summary>
    /// The most matches of a locator that are shown on the screen.
    /// </summary>
    public const int MaximumMatches = 50;

    /// <summary>
    /// The path of the application itself, which has none in the page source.
    /// </summary>
    public const string RootId = "/";

    // The attributes of the short view.
    private static readonly HashSet<string> BasicAttributes = new(StringComparer.Ordinal)
    {
        "id",
        "type",
        "name",
        "text",
        "label",
        "tooltip",
        "value",
        "enabled",
        "x",
        "y",
        "width",
        "height"
    };

    // How old the page source may be while the cursor moves.
    private static readonly TimeSpan HoverAge = TimeSpan.FromSeconds(1);

    // How old it may be for a control the user looks at.
    private static readonly TimeSpan SelectionAge = TimeSpan.FromMilliseconds(250);
    #endregion

    #region *** Fields       ***
    // Lets one caller load the page source while the others wait for it.
    private readonly SemaphoreSlim _lock = new(1, 1);

    // The last page source, replaced as a whole. Null after an action, which can change everything.
    private PageSource _page;
    #endregion

    #region *** Constructors ***
    /// <summary>
    /// Initializes a new instance that reads the native windows from Windows.
    /// </summary>
    /// <param name="client">The commands of the session. Owned by this source.</param>
    public InspectorSource(ISwingClient client)
        : this(client, NativeMethods.GetProcessWindows)
    { }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets the name for the source selector.
    /// </summary>
    public string DisplayName => client.DisplayName;

    /// <summary>
    /// Gets the parts of the window that work with this source.
    /// </summary>
    public SourceFeatures Features => client.Features;

    /// <summary>
    /// Gets a value indicating whether leaving ends the session.
    /// </summary>
    public bool IsOwner => client.IsOwner;

    /// <summary>
    /// Gets the process of the application, or 0 when it is unknown.
    /// </summary>
    public int ProcessId => client.ProcessId;
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Leaves the session, and ends it when the inspector created it.
    /// </summary>
    /// <returns>A task that ends when the session is left.</returns>
    public ValueTask DisposeAsync()
    {
        return client.DisposeAsync();
    }

    /// <summary>
    /// Finds the controls that a locator matches.
    /// </summary>
    /// <param name="locator">The locator.</param>
    /// <returns>The number of matches, and the first ones with their place.</returns>
    public async Task<(int Count, IReadOnlyList<HitResult> Hits)> FindElementsAsync(LocatorModel locator)
    {
        var references = await client.FindElementsAsync(locator).ConfigureAwait(false);
        var page = await GetPageAsync(TimeSpan.Zero).ConfigureAwait(false);
        var hits = new List<HitResult>();

        foreach (var reference in references.Take(MaximumMatches))
        {
            var id = await client.GetAttributeAsync(reference, "id").ConfigureAwait(false);

            if (page.FindElement(id) is { } element)
            {
                hits.Add(NewHitResult(page, element));
            }
        }

        return (references.Count, hits);
    }

    /// <summary>
    /// Suggests locators for a control and lets the driver check each of them.
    /// </summary>
    /// <param name="id">The path of the control.</param>
    /// <returns>The locators with the number of controls they find. Empty for the application itself.</returns>
    public async Task<IList<LocatorCandidate>> GetLocatorsAsync(string id)
    {
        var page = await GetPageAsync(SelectionAge).ConfigureAwait(false);

        if (page.FindElement(id) is not { } element)
        {
            return [];
        }

        var candidates = LocatorCandidates.NewCandidates(element);

        if (candidates.Count == 0)
        {
            return candidates;
        }

        // Compare references and not paths, because only a reference is the control itself.
        var target = await GetReferenceAsync(id).ConfigureAwait(false);

        foreach (var candidate in candidates)
        {
            var locator = new LocatorModel
            {
                Using = candidate.Strategy,
                Value = candidate.Value
            };
            var matches = await client.FindElementsAsync(locator).ConfigureAwait(false);
            candidate.MatchCount = matches.Count;
            candidate.IsUnique = matches.Count == 1 && matches[0] == target;
        }

        return candidates;
    }

    /// <summary>
    /// Lists the children of a control.
    /// </summary>
    /// <param name="id">The path of the control.</param>
    /// <returns>The children. Empty when the control is gone.</returns>
    public async Task<IList<ElementSummary>> GetChildrenAsync(string id)
    {
        var page = await GetPageAsync(HoverAge).ConfigureAwait(false);
        var element = page.FindElement(id);

        return element is null
            ? []
            : [.. element.Elements().Select(NewSummary)];
    }

    /// <summary>
    /// Finds the control that has the keyboard focus.
    /// </summary>
    /// <returns>The path, or null when the application does not have the focus.</returns>
    public async Task<string> GetFocusedIdAsync()
    {
        var page = await GetPageAsync(SelectionAge).ConfigureAwait(false);
        var element = page.Root
            .Descendants()
            .LastOrDefault(i => (string)i.Attribute("focused") == "true");

        return element is null
            ? null
            : GetId(element);
    }

    /// <summary>
    /// Finds a neighbour of a control in the tree.
    /// </summary>
    /// <param name="id">The path of the control.</param>
    /// <param name="direction">One of the names in <see cref="InspectorNavigation"/>.</param>
    /// <returns>The path of the neighbour, or null when there is none.</returns>
    public async Task<string> GetRelativeIdAsync(string id, string direction)
    {
        var page = await GetPageAsync(SelectionAge).ConfigureAwait(false);
        var element = page.FindElement(id);
        var relative = direction switch
        {
            InspectorNavigation.FirstChild => element?.Elements().FirstOrDefault(),
            InspectorNavigation.LastChild => element?.Elements().LastOrDefault(),
            InspectorNavigation.NextSibling => element?.ElementsAfterSelf().FirstOrDefault(),
            InspectorNavigation.PreviousSibling => element?.ElementsBeforeSelf().LastOrDefault(),
            _ => element?.Parent
        };

        return relative is null
            ? null
            : GetId(relative);
    }

    /// <summary>
    /// Reads the application again.
    /// </summary>
    /// <returns>The summary of the application, whose children are its windows.</returns>
    public async Task<ElementSummary> GetRootAsync()
    {
        var page = await GetPageAsync(TimeSpan.Zero).ConfigureAwait(false);

        return NewSummary(page.Root);
    }

    /// <summary>
    /// Takes a picture of the current window.
    /// </summary>
    /// <returns>The picture and the place of the window.</returns>
    public async Task<ScreenCapture> GetScreenCaptureAsync()
    {
        var page = await GetPageAsync(TimeSpan.Zero).ConfigureAwait(false);
        var window = await GetCurrentWindowAsync(page).ConfigureAwait(false);
        var image = await client.NewScreenshotAsync().ConfigureAwait(false);
        var id = await client.GetAttributeAsync(window, "id").ConfigureAwait(false);
        var element = page.FindElement(id);

        return new ScreenCapture
        {
            Image = image,
            WindowId = id,
            WindowRectangle = element is null
                ? new RectangleModel()
                : NewRectangle(element)
        };
    }

    /// <summary>
    /// Reads everything the details show about a control.
    /// </summary>
    /// <param name="id">The path of the control.</param>
    /// <returns>The details, or null when the control is gone.</returns>
    public async Task<ElementSnapshot> GetSnapshotAsync(string id)
    {
        var page = await GetPageAsync(SelectionAge).ConfigureAwait(false);

        if (page.FindElement(id) is not { } element)
        {
            return null;
        }

        var window = GetWindow(element);
        var isEditable = (string)element.Attribute("editable") == "true";
        var isWindow = element == page.Root || element == window;

        return new ElementSnapshot
        {
            Actions = ActionCatalog.GetActions(element.Name.LocalName, isEditable, isWindow),
            AncestorIds = [.. element.Ancestors().Reverse().Select(GetId)],
            DesktopRectangle = ConvertToDesktop(page, element),
            Properties = [.. element.Attributes().Select(NewProperty)],
            Rectangle = NewRectangle(element),
            Summary = NewSummary(element),
            WindowId = window is null
                ? string.Empty
                : GetId(window)
        };
    }

    /// <summary>
    /// Finds the control under the cursor.
    /// </summary>
    /// <param name="point">The position on the desktop, or on the screenshot when it names no window.</param>
    /// <returns>The control, or null when the window belongs to another application.</returns>
    public async Task<HitResult> GetElementAtAsync(InspectorPoint point)
    {
        ArgumentNullException.ThrowIfNull(argument: point);
        var place = point.WindowHandle == 0
            ? new SwingPointModel
            {
                X = point.X,
                Y = point.Y
            }
            : await ConvertToApplicationPointAsync(point).ConfigureAwait(false);

        if (place is null)
        {
            return null;
        }

        var reference = await client.FindElementAtAsync(place).ConfigureAwait(false);

        if (reference is null)
        {
            return null;
        }

        // The control can be newer than the page source, so read it again when it is unknown.
        var id = await client.GetAttributeAsync(reference, "id").ConfigureAwait(false);
        var page = await GetPageAsync(HoverAge).ConfigureAwait(false);

        if (page.FindElement(id) is null)
        {
            page = await GetPageAsync(SelectionAge).ConfigureAwait(false);
        }

        return page.FindElement(id) is { } element
            ? NewHitResult(page, element)
            : null;
    }

    /// <summary>
    /// Runs one of the actions of <see cref="ActionCatalog"/>.
    /// </summary>
    /// <param name="id">The path of the control.</param>
    /// <param name="action">The name of the action.</param>
    /// <param name="text">The text for the actions that need one.</param>
    /// <returns>A task that ends when the application did it.</returns>
    public Task InvokeActionAsync(string id, string action, string text)
    {
        return InvokeAsync(id, SendActionAsync);

        // Uses the route of the action. The simple ones share one.
        Task SendActionAsync(string reference)
        {
            return action switch
            {
                ActionCatalog.Click => client.InvokeClickAsync(reference),
                ActionCatalog.Clear => client.ClearElementAsync(reference),
                ActionCatalog.SendText => client.SendTextAsync(reference, text),
                ActionCatalog.SelectItem => SelectItemAsync(reference, text),
                _ => client.InvokeCommandAsync(reference, action)
            };
        }
    }

    /// <summary>
    /// Calls a member of a control.
    /// </summary>
    /// <param name="id">The path of the control.</param>
    /// <param name="invocation">The call.</param>
    /// <returns>The result as text.</returns>
    public async Task<string> InvokeMemberAsync(string id, MemberInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(argument: invocation);

        if (string.IsNullOrWhiteSpace(invocation.Name))
        {
            throw new ArgumentException("Enter the name of the member.", nameof(invocation));
        }

        // Without this check the driver would read the property instead, because the value is what makes a write.
        if (invocation.Kind == MemberInvocation.SetProperty && invocation.Arguments.Length != 1)
        {
            throw new ArgumentException(
                "Writing a property needs exactly one value.",
                nameof(invocation)
            );
        }

        var result = string.Empty;
        await InvokeAsync(
            id,
            async reference => result = await client.InvokeMemberAsync(
                reference,
                invocation
            ).ConfigureAwait(false)
        ).ConfigureAwait(false);

        return result;
    }

    /// <summary>
    /// Chooses an item from the menu bar of a window.
    /// </summary>
    /// <param name="window">The path of the window.</param>
    /// <param name="path">The texts of the menus and the item.</param>
    /// <returns>A task that ends when the application did it.</returns>
    public Task InvokeMenuAsync(string window, string[] path)
    {
        return InvokeAsync(window, InvokePathAsync);

        // Makes the window the current one first, because the driver uses the menu bar of that one.
        async Task InvokePathAsync(string reference)
        {
            await client.SwitchWindowAsync(reference).ConfigureAwait(false);
            await client.InvokeMenuAsync(path).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sends a key to a control.
    /// </summary>
    /// <param name="id">The path of the control.</param>
    /// <param name="key">The key.</param>
    /// <returns>A task that ends when the application did it.</returns>
    public Task SendKeyAsync(string id, KeyEntry key)
    {
        ArgumentNullException.ThrowIfNull(argument: key);

        return InvokeAsync(id, reference => client.SendTextAsync(reference, key.Text));
    }

    /// <summary>
    /// Maximizes a window.
    /// </summary>
    /// <param name="window">The path of the window.</param>
    /// <returns>A task that ends when the application did it.</returns>
    public Task SetWindowMaximizedAsync(string window)
    {
        return InvokeAsync(window, MaximizeAsync);

        // Makes the window the current one first, because the driver maximizes that one.
        async Task MaximizeAsync(string reference)
        {
            await client.SwitchWindowAsync(reference).ConfigureAwait(false);
            await client.SetMaximizedAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Makes a window the current one, which the screenshot shows.
    /// </summary>
    /// <param name="window">The path of the window.</param>
    /// <returns>A task that ends when the application did it.</returns>
    public Task SwitchWindowAsync(string window)
    {
        return InvokeAsync(window, client.SwitchWindowAsync);
    }

    /// <summary>
    /// Returns the text of the selector, which a screen reader also reads.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return DisplayName;
    }

    // Reads the path of a control. The application has none and gets the root.
    private static string GetId(XElement element)
    {
        return (string)element.Attribute("id") ?? RootId;
    }

    // Finds the window around a control. The windows are the children of the application.
    private static XElement GetWindow(XElement element)
    {
        return element.AncestorsAndSelf().FirstOrDefault(i => i.Parent is not null && i.Parent.Parent is null);
    }

    // Creates one row of the property grid.
    private static PropertyEntry NewProperty(XAttribute attribute)
    {
        return new PropertyEntry
        {
            IsBasic = BasicAttributes.Contains(attribute.Name.LocalName),
            Name = attribute.Name.LocalName,
            Value = attribute.Value
        };
    }

    // Reads the place of a control. The application has none.
    private static RectangleModel NewRectangle(XElement element)
    {
        return new RectangleModel
        {
            Height = (int?)element.Attribute("height") ?? 0,
            Width = (int?)element.Attribute("width") ?? 0,
            X = (int?)element.Attribute("x") ?? 0,
            Y = (int?)element.Attribute("y") ?? 0
        };
    }

    // Describes a control for the tree. Without a text the label or the value helps to recognize it.
    private static ElementSummary NewSummary(XElement element)
    {
        var text = (string)element.Attribute("text");

        return new ElementSummary
        {
            Id = GetId(element),
            IsContainer = element.HasElements,
            Name = (string)element.Attribute("name") ?? string.Empty,
            Text = string.IsNullOrEmpty(text)
                ? (string)element.Attribute("label") ?? (string)element.Attribute("value") ?? string.Empty
                : text,
            Type = element.Name.LocalName
        };
    }

    // Converts a cursor position; null when the window under the cursor is not a window of the application.
    private async Task<SwingPointModel> ConvertToApplicationPointAsync(InspectorPoint point)
    {
        if (!Features.HasDesktopOverlay)
        {
            return null;
        }

        var window = getWindows(ProcessId).FirstOrDefault(i => i.Handle == point.WindowHandle);

        if (window is null)
        {
            return null;
        }

        // The page source is too old when the window was opened, moved or resized after it.
        var page = await GetPageAsync(HoverAge).ConfigureAwait(false);

        if (page.FindWindow(window) is null)
        {
            page = await GetPageAsync(TimeSpan.Zero).ConfigureAwait(false);
        }

        if (page.FindWindow(window) is not { } match)
        {
            return null;
        }

        var (x, y) = DesktopMap.ConvertToApplicationPoint(match.Pair, point.X, point.Y);

        return new SwingPointModel
        {
            Window = await GetReferenceAsync(GetId(match.Element)).ConfigureAwait(false),
            X = x,
            Y = y
        };
    }

    // Converts the place of a control to the desktop, through the window that holds it.
    private RectangleModel ConvertToDesktop(PageSource page, XElement element)
    {
        var rectangle = NewRectangle(element);
        var window = Features.HasDesktopOverlay
            ? GetWindow(element)
            : null;

        return window is null
            ? rectangle
            : DesktopMap.ConvertToDesktop(page.FindPair(window), rectangle);
    }

    // Reads the current window. An own session moves on to another window when the current one was closed.
    private async Task<string> GetCurrentWindowAsync(PageSource page)
    {
        try
        {
            return await client.GetWindowAsync().ConfigureAwait(false);
        }
        catch (SwingDriverException e) when (e.Error == WebDriverErrorCodes.NoSuchWindow && IsOwner && page.Root.HasElements)
        {
            var window = await GetReferenceAsync(GetId(page.Root.Elements().First())).ConfigureAwait(false);
            await client.SwitchWindowAsync(window).ConfigureAwait(false);

            return window;
        }
    }

    // Returns the page source, and reads it again when it is older than the caller accepts.
    private async Task<PageSource> GetPageAsync(TimeSpan age)
    {
        // Use the precise clock: the coarse one can give a page read before the request the same time as the request.
        var requested = Stopwatch.GetTimestamp();
        await _lock.WaitAsync().ConfigureAwait(false);

        try
        {
            // Another caller may have read it while this one waited.
            if (_page is not null && Stopwatch.GetElapsedTime(_page.Time, requested) <= age)
            {
                return _page;
            }

            // Take the time and the windows first, so a change during the reading makes the page old and not new.
            var time = Stopwatch.GetTimestamp();
            var windows = Features.HasDesktopOverlay
                ? getWindows(ProcessId)
                : [];
            var document = await client.GetDocumentAsync().ConfigureAwait(false);
            _page = new PageSource(document.Root, windows, time);

            return _page;
        }
        finally
        {
            _lock.Release();
        }
    }

    // Asks the driver for the reference of a control.
    private async Task<string> GetReferenceAsync(string id)
    {
        var locator = new LocatorModel
        {
            Using = ElementLocator.Id,
            Value = id
        };
        var references = await client.FindElementsAsync(locator).ConfigureAwait(false);

        return references.Count > 0
            ? references[0]
            : throw new SwingDriverException(
                WebDriverErrorCodes.StaleElementReference,
                errorKind: null,
                message: $"'{id}' is gone. Select a control again."
            );
    }

    // Runs a command on a control and forgets the page source, because the command can change everything.
    private async Task InvokeAsync(string id, Func<string, Task> command)
    {
        var reference = await GetReferenceAsync(id).ConfigureAwait(false);

        try
        {
            await command(reference).ConfigureAwait(false);
        }
        finally
        {
            _page = null;
        }
    }

    // Describes a control that was found by its place or by a locator.
    private HitResult NewHitResult(PageSource page, XElement element)
    {
        return new HitResult
        {
            DesktopRectangle = ConvertToDesktop(page, element),
            Id = GetId(element),
            Rectangle = NewRectangle(element),
            Summary = NewSummary(element)
        };
    }

    // Selects an entry the way a user does.
    private async Task SelectItemAsync(string reference, string text)
    {
        var item = await client.FindItemAsync(reference, text).ConfigureAwait(false);
        await client.InvokeClickAsync(item).ConfigureAwait(false);
    }
    #endregion

    #region *** Nested Types ***
    // The window of the application that a native window shows, and where both are.
    private sealed record WindowMatch(XElement Element, DesktopMap.WindowPair Pair);

    // Holds one page source with the native windows of the same moment. It never changes.
    private sealed class PageSource(
        XElement root,
        IReadOnlyList<DesktopMap.NativeWindow> windows,
        long time
    )
    {
        // Finds the controls by their path.
        private readonly Dictionary<string, XElement> _elements = root
            .DescendantsAndSelf()
            .GroupBy(GetId, StringComparer.Ordinal)
            .ToDictionary(i => i.Key, i => i.First(), StringComparer.Ordinal);

        // The application itself.
        public XElement Root { get; } = root;

        // The moment before the reading started, as a timestamp of the stopwatch.
        public long Time { get; } = time;

        // Finds a control by its path; null when there is none.
        public XElement FindElement(string id)
        {
            return id is null
                ? null
                : _elements.GetValueOrDefault(id);
        }

        // Finds the native window of a window of the application.
        public DesktopMap.WindowPair FindPair(XElement window)
        {
            return DesktopMap.FindWindow(
                NewRectangle(window),
                (string)window.Attribute("text"),
                windows
            );
        }

        // Finds the window of the application that a native window shows, if that is still in the same place.
        public WindowMatch FindWindow(DesktopMap.NativeWindow window)
        {
            foreach (var element in Root.Elements())
            {
                var pair = FindPair(element);

                if (pair?.Handle == window.Handle && TestSamePlace(pair.Desktop, window.Rectangle))
                {
                    return new WindowMatch(element, pair);
                }
            }

            return null;
        }

        // Tests whether a window neither moved nor changed its size.
        private static bool TestSamePlace(RectangleModel first, RectangleModel second)
        {
            return first.X == second.X
                && first.Y == second.Y
                && first.Width == second.Width
                && first.Height == second.Height;
        }
    }
    #endregion
}
