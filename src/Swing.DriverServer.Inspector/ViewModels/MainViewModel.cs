using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Inspector.Mvvm;
using Swing.DriverServer.Inspector.Services;
using Swing.DriverServer.Inspector.Views;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.ViewModels;

/// <summary>
/// Holds the state of the inspector window: the sources, the tree, the selection and the actions on it.
/// </summary>
/// <remarks>
/// Everything runs on the thread of the window. Every command reports its failure in the status line, so an error of
/// the application never closes the inspector.
/// </remarks>
public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    #region *** Constants    ***
    // The header before the first selection.
    private const string EmptyHeader = "Hover over a Swing control";

    // Explains the empty tree before the first source.
    private const string EmptyHint = "Choose a running Swing application above and press Inspect, or use Create session "
        + "to inspect through a driver.";

    // The cursor ticks between two looks at the keyboard focus, which reads the whole application.
    private const int FocusPollInterval = 5;

    // Explains the empty list of locators while hovering.
    private const string PauseHint = "Pause live inspection (Shift+F5) or select a node to get locators.";
    #endregion

    #region *** Fields       ***
    // Lists the applications of this computer and opens them.
    private readonly LocalApplications _applications;

    // Draws the frames on the desktop.
    private readonly Highlighter _highlighter;

    // Turns cursor positions into selections.
    private readonly LiveInspector _live;

    // Keeps the saved settings of driver sessions.
    private readonly CapabilitySetStore _setStore;

    // Backs ActionText.
    private string _actionText = string.Empty;

    // Backs Header.
    private string _header = EmptyHeader;

    // Backs InvokeArguments.
    private string _invokeArguments = string.Empty;

    // Backs InvokeKind.
    private string _invokeKind = MemberInvocation.Method;

    // Backs InvokeName.
    private string _invokeName = string.Empty;

    // Backs InvokeResult.
    private string _invokeResult = string.Empty;

    // Set while the focus is read, so a slow application does not collect waiting requests.
    private bool _isFocusPolling;

    // Backs IsFollowFocus.
    private bool _isFollowFocus;

    // Backs IsHighlighterEnabled.
    private bool _isHighlighterEnabled = true;

    // Backs IsPaused.
    private bool _isPaused;

    // The control that had the focus at the last look, so the same focus does not select it again.
    private string _lastFocusId;

    // Backs LocatorHint.
    private string _locatorHint = PauseHint;

    // Backs MenuPath.
    private string _menuPath = string.Empty;

    // Backs PropertyFilter.
    private string _propertyFilter = string.Empty;

    // Backs SelectedApplication.
    private ApplicationOption _selectedApplication;

    // Backs SelectedId.
    private string _selectedId = string.Empty;

    // Backs SelectedKey.
    private KeyEntry _selectedKey = ActionCatalog.Keys[0];

    // Counts the selections, so the answer for an older one is not shown.
    private int _selectionVersion;

    // Backs ShowAllProperties.
    private bool _showAllProperties;

    // The details on the screen. Null before the first selection.
    private ElementSnapshot _snapshot;

    // Backs SelectedSource. Null before the first source.
    private InspectorSource _source;

    // Backs StatusText.
    private string _statusText = "Ready.";

    // Backs TestResult.
    private string _testResult = string.Empty;

    // Backs TestStrategy.
    private string _testStrategy = ElementLocator.Xpath;

    // Backs TestValue.
    private string _testValue = string.Empty;

    // Counts the cursor ticks for the focus.
    private int _tickCount;

    // Backs TreeHint.
    private string _treeHint = EmptyHint;
    #endregion

    #region *** Constructors ***
    /// <summary>
    /// Initializes a new instance without a source.
    /// </summary>
    /// <param name="applications">Lists and opens the applications of this computer. Owned by this object.</param>
    /// <param name="highlighter">Draws the frames on the desktop. Owned by this object.</param>
    /// <param name="setStore">Keeps the saved settings of driver sessions.</param>
    public MainViewModel(
        LocalApplications applications,
        Highlighter highlighter,
        CapabilitySetStore setStore
    )
    {
        AssertArguments(applications, highlighter, setStore);
        _applications = applications;
        _highlighter = highlighter;
        _setStore = setStore;

        // Turn what is under the cursor into a selection.
        _live = new LiveInspector(FindHitAsync);
        _live.HitChanged += (_, hit) => _ = RunAsync(() => SelectAsync(
            hit.Id,
            isDeliberate: false
        ));
        _live.ResolveFailed += (_, e) => _ = ShowErrorAsync(e);

        PropertiesView = CollectionViewSource.GetDefaultView(Properties);
        PropertiesView.Filter = TestPropertyVisible;

        ClearLocatorTestCommand = new RelayCommand(_ => HideMatches());
        CopyCommand = new RelayCommand(
            value => SetClipboard($"{value}"),
            value => !string.IsNullOrEmpty($"{value}")
        );
        DisconnectCommand = NewCommand(DisconnectAsync, () => _source is not null);
        InspectApplicationCommand = NewCommand(
            InspectApplicationAsync,
            () => SelectedApplication is not null
        );
        InvokeMemberCommand = NewCommand(InvokeMemberAsync, TestHasControl);
        InvokeMenuCommand = NewCommand(
            InvokeMenuAsync,
            () => TestHasWindow() && !string.IsNullOrWhiteSpace(MenuPath)
        );
        NavigateCommand = new RelayCommand(
            direction => _ = RunAsync(() => NavigateAsync($"{direction}")),
            _ => _snapshot is not null
        );
        RefreshApplicationsCommand = NewCommand(RefreshApplicationsAsync, () => true);
        RefreshCommand = NewCommand(LoadSourceAsync, () => _source is not null);
        RefreshScreenCommand = NewCommand(RefreshScreenAsync, () => Features.HasScreenCanvas);
        SendKeyCommand = NewCommand(SendKeyAsync, TestHasControl);
        SetWindowMaximizedCommand = NewCommand(SetWindowMaximizedAsync, TestHasWindow);
        SwitchWindowCommand = NewCommand(SwitchWindowAsync, TestHasWindow);
        TestLocatorCommand = NewCommand(
            TestLocatorAsync,
            () => _source is not null && !string.IsNullOrWhiteSpace(TestValue)
        );
        TogglePauseCommand = new RelayCommand(_ => IsPaused = !IsPaused);

        return;

        // Requires every collaborator, because the commands use them without a check.
        static void AssertArguments(
            LocalApplications applications,
            Highlighter highlighter,
            CapabilitySetStore setStore
        )
        {
            ArgumentNullException.ThrowIfNull(argument: applications);
            ArgumentNullException.ThrowIfNull(argument: highlighter);
            ArgumentNullException.ThrowIfNull(argument: setStore);
        }
    }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the text for the actions that need one.
    /// </summary>
    public string ActionText
    {
        get => _actionText;
        set => SetProperty(ref _actionText, value);
    }

    /// <summary>
    /// Gets the running Swing applications. Listing them loads nothing into them.
    /// </summary>
    public ObservableCollection<ApplicationOption> Applications { get; } = [];

    /// <summary>
    /// Gets the command that removes the frames of the locator test.
    /// </summary>
    public ICommand ClearLocatorTestCommand { get; }

    /// <summary>
    /// Gets the command that copies its parameter.
    /// </summary>
    public ICommand CopyCommand { get; }

    /// <summary>
    /// Gets the command that leaves the selected source.
    /// </summary>
    public ICommand DisconnectCommand { get; }

    /// <summary>
    /// Gets the parts of the window that work with the selected source.
    /// </summary>
    public SourceFeatures Features => _source?.Features ?? new SourceFeatures();

    /// <summary>
    /// Gets the type and the name of the selected control.
    /// </summary>
    public string Header
    {
        get => _header;
        private set => SetProperty(ref _header, value);
    }

    /// <summary>
    /// Gets the command that loads the agent into the selected application and shows it.
    /// </summary>
    public ICommand InspectApplicationCommand { get; }

    /// <summary>
    /// Gets or sets the arguments of the member call, separated by commas.
    /// </summary>
    public string InvokeArguments
    {
        get => _invokeArguments;
        set => SetProperty(ref _invokeArguments, value);
    }

    /// <summary>
    /// Gets or sets the kind of the member call.
    /// </summary>
    public string InvokeKind
    {
        get => _invokeKind;
        set => SetProperty(ref _invokeKind, value);
    }

    /// <summary>
    /// Gets the kinds of member calls.
    /// </summary>
    public IReadOnlyList<string> InvokeKinds { get; } =
    [
        MemberInvocation.Method,
        MemberInvocation.GetProperty,
        MemberInvocation.SetProperty
    ];

    /// <summary>
    /// Gets the command that runs the member call.
    /// </summary>
    public ICommand InvokeMemberCommand { get; }

    /// <summary>
    /// Gets the command that chooses the menu item.
    /// </summary>
    public ICommand InvokeMenuCommand { get; }

    /// <summary>
    /// Gets or sets the name of the member.
    /// </summary>
    public string InvokeName
    {
        get => _invokeName;
        set => SetProperty(ref _invokeName, value);
    }

    /// <summary>
    /// Gets the result of the last member call.
    /// </summary>
    public string InvokeResult
    {
        get => _invokeResult;
        private set => SetProperty(ref _invokeResult, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the control with the keyboard focus is selected.
    /// </summary>
    public bool IsFollowFocus
    {
        get => _isFollowFocus;
        set => SetProperty(ref _isFollowFocus, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether the selected control gets a frame.
    /// </summary>
    public bool IsHighlighterEnabled
    {
        get => _isHighlighterEnabled;
        set
        {
            if (SetProperty(ref _isHighlighterEnabled, value))
            {
                ShowSelection();
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether hovering is off and the selection stays.
    /// </summary>
    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            if (!SetProperty(ref _isPaused, value))
            {
                return;
            }

            _live.IsPaused = value;

            if (!value)
            {
                _live.Reset();
                HideMatches();
            }
            else if (_snapshot is not null)
            {
                _ = RunAsync(() => LoadLocatorsAsync(SelectedId));
            }
        }
    }

    /// <summary>
    /// Gets the keys that can be sent.
    /// </summary>
    public IReadOnlyList<KeyEntry> Keys { get; } = ActionCatalog.Keys;

    /// <summary>
    /// Gets the text above the suggested locators.
    /// </summary>
    public string LocatorHint
    {
        get => _locatorHint;
        private set => SetProperty(ref _locatorHint, value);
    }

    /// <summary>
    /// Gets the suggested locators of the selected control.
    /// </summary>
    public ObservableCollection<LocatorCandidate> Locators { get; } = [];

    /// <summary>
    /// Gets the locator strategies of the driver.
    /// </summary>
    public IReadOnlyList<string> LocatorStrategies { get; } =
    [
        ElementLocator.Xpath,
        ElementLocator.Id,
        ElementLocator.TagName,
        ElementLocator.CssSelector
    ];

    /// <summary>
    /// Gets or sets the menu item to choose, such as <c>File > Export > PDF</c>.
    /// </summary>
    public string MenuPath
    {
        get => _menuPath;
        set => SetProperty(ref _menuPath, value);
    }

    /// <summary>
    /// Gets the command that selects a neighbour in the tree. The parameter is the direction.
    /// </summary>
    public ICommand NavigateCommand { get; }

    /// <summary>
    /// Gets the property rows of the selected control.
    /// </summary>
    public ObservableCollection<PropertyEntry> Properties { get; } = [];

    /// <summary>
    /// Gets the property rows that pass the filter.
    /// </summary>
    public ICollectionView PropertiesView { get; }

    /// <summary>
    /// Gets or sets the text that a property name or value has to contain.
    /// </summary>
    public string PropertyFilter
    {
        get => _propertyFilter;
        set
        {
            if (SetProperty(ref _propertyFilter, value))
            {
                PropertiesView.Refresh();
            }
        }
    }

    /// <summary>
    /// Gets the actions for the selected control.
    /// </summary>
    public ObservableCollection<QuickActionItem> QuickActions { get; } = [];

    /// <summary>
    /// Gets the command that lists the applications again.
    /// </summary>
    public ICommand RefreshApplicationsCommand { get; }

    /// <summary>
    /// Gets the command that reads the tree again.
    /// </summary>
    public ICommand RefreshCommand { get; }

    /// <summary>
    /// Gets the command that takes a new screenshot.
    /// </summary>
    public ICommand RefreshScreenCommand { get; }

    /// <summary>
    /// Gets the top of the tree: the application, or nothing.
    /// </summary>
    public ObservableCollection<TreeNodeViewModel> RootNodes { get; } = [];

    /// <summary>
    /// Gets the state of the screenshot.
    /// </summary>
    public ScreenViewModel Screen { get; } = new();

    /// <summary>
    /// Gets or sets the application to inspect. Choosing one here does not touch it yet.
    /// </summary>
    public ApplicationOption SelectedApplication
    {
        get => _selectedApplication;
        set => SetProperty(ref _selectedApplication, value);
    }

    /// <summary>
    /// Gets the path of the selected control. Empty without a selection.
    /// </summary>
    public string SelectedId
    {
        get => _selectedId;
        private set => SetProperty(ref _selectedId, value);
    }

    /// <summary>
    /// Gets or sets the key to send.
    /// </summary>
    public KeyEntry SelectedKey
    {
        get => _selectedKey;
        set => SetProperty(ref _selectedKey, value);
    }

    /// <summary>
    /// Gets or sets the source on the screen. Null without one.
    /// </summary>
    public InspectorSource SelectedSource
    {
        get => _source;
        set
        {
            if (value is not null && !ReferenceEquals(value, _source))
            {
                _ = RunAsync(() => SwitchSourceAsync(value));
            }
        }
    }

    /// <summary>
    /// Gets the command that sends the key to the selected control.
    /// </summary>
    public ICommand SendKeyCommand { get; }

    /// <summary>
    /// Gets the command that maximizes the window of the selected control.
    /// </summary>
    public ICommand SetWindowMaximizedCommand { get; }

    /// <summary>
    /// Gets or sets a value indicating whether every attribute is shown and not only the usual ones.
    /// </summary>
    public bool ShowAllProperties
    {
        get => _showAllProperties;
        set
        {
            if (SetProperty(ref _showAllProperties, value))
            {
                PropertiesView.Refresh();
            }
        }
    }

    /// <summary>
    /// Gets the open sources.
    /// </summary>
    public ObservableCollection<InspectorSource> Sources { get; } = [];

    /// <summary>
    /// Gets the text of the status line.
    /// </summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>
    /// Gets the command that brings the window of the selected control to the front and into the screenshot.
    /// </summary>
    public ICommand SwitchWindowCommand { get; }

    /// <summary>
    /// Gets the command that runs the locator test.
    /// </summary>
    public ICommand TestLocatorCommand { get; }

    /// <summary>
    /// Gets the number of matches of the locator test.
    /// </summary>
    public string TestResult
    {
        get => _testResult;
        private set => SetProperty(ref _testResult, value);
    }

    /// <summary>
    /// Gets or sets the strategy of the locator test.
    /// </summary>
    public string TestStrategy
    {
        get => _testStrategy;
        set => SetProperty(ref _testStrategy, value);
    }

    /// <summary>
    /// Gets or sets the locator to test.
    /// </summary>
    public string TestValue
    {
        get => _testValue;
        set => SetProperty(ref _testValue, value);
    }

    /// <summary>
    /// Gets the command that pauses and resumes hovering.
    /// </summary>
    public ICommand TogglePauseCommand { get; }

    /// <summary>
    /// Gets the text over an empty tree.
    /// </summary>
    public string TreeHint
    {
        get => _treeHint;
        private set => SetProperty(ref _treeHint, value);
    }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Adds a source and shows it.
    /// </summary>
    /// <param name="source">The source, which belongs to this object from now on.</param>
    /// <returns>A task that ends when the tree is loaded.</returns>
    public Task ConnectAsync(InspectorSource source)
    {
        ArgumentNullException.ThrowIfNull(argument: source);
        Sources.Add(source);

        return RunAsync(() => SwitchSourceAsync(source));
    }

    /// <summary>
    /// Leaves every source. Call <see cref="HideHighlights"/> on the thread of the window first.
    /// </summary>
    /// <returns>A task that ends when the sessions of the inspector are ended.</returns>
    public async ValueTask DisposeAsync()
    {
        foreach (var source in Sources.ToArray())
        {
            try
            {
                await source.DisposeAsync().ConfigureAwait(false);
            }
            catch (SwingDriverException)
            {
                // The driver or the application is already gone, and the session went with it.
            }
        }

        await _applications.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Finds the application of a picker for the session dialog.
    /// </summary>
    /// <returns>The state of the dialog.</returns>
    public CreateSessionViewModel NewCreateSessionViewModel()
    {
        return new CreateSessionViewModel(_setStore, _applications.GetApplicationsAsync);
    }

    /// <summary>
    /// Removes the frames from the desktop for good. Must run on the thread of the window.
    /// </summary>
    public void HideHighlights()
    {
        _highlighter.Dispose();
    }

    /// <summary>
    /// Lists the applications for the first time.
    /// </summary>
    /// <returns>A task that ends when the list is there.</returns>
    public Task InitializeAsync()
    {
        return RunAsync(RefreshApplicationsAsync);
    }

    /// <summary>
    /// Selects the control at a place of the screenshot and pauses hovering.
    /// </summary>
    /// <param name="imageX">The horizontal position in pixels of the picture.</param>
    /// <param name="imageY">The vertical position in pixels of the picture.</param>
    /// <returns>A task that ends when the control is selected.</returns>
    public Task SelectAtAsync(double imageX, double imageY)
    {
        return RunAsync(async () =>
        {
            var point = Screen.ConvertToScreenPoint(imageX, imageY);
            var hit = point is null
                ? null
                : await FindHitAsync(point).ConfigureAwait(true);

            if (hit is null)
            {
                StatusText = "There is no control at that place.";

                return;
            }

            IsPaused = true;
            await SelectAsync(hit.Id, isDeliberate: true).ConfigureAwait(true);
        });
    }

    /// <summary>
    /// Shows the control at a place of the screenshot while the cursor moves over it.
    /// </summary>
    /// <param name="imageX">The horizontal position in pixels of the picture.</param>
    /// <param name="imageY">The vertical position in pixels of the picture.</param>
    /// <returns>A task that ends when the position is handled.</returns>
    public Task UpdateCanvasAsync(double imageX, double imageY)
    {
        return _live.UpdateAsync(Screen.ConvertToScreenPoint(imageX, imageY));
    }

    /// <summary>
    /// Handles one look at the cursor.
    /// </summary>
    /// <param name="point">The position, or null over the inspector itself.</param>
    /// <returns>A task that ends when the position is handled.</returns>
    public async Task UpdateCursorAsync(InspectorPoint point)
    {
        if (_source is null)
        {
            return;
        }

        if (Features.HasDesktopOverlay)
        {
            await _live.UpdateAsync(point).ConfigureAwait(true);
        }

        _tickCount++;
        var isFocusTick = _tickCount % FocusPollInterval == 0;

        if (isFocusTick && IsFollowFocus && !IsPaused && !_isFocusPolling)
        {
            _isFocusPolling = true;

            try
            {
                await RunAsync(SelectFocusedAsync).ConfigureAwait(true);
            }
            finally
            {
                _isFocusPolling = false;
            }
        }
    }

    // Shows new details and the actions of the control.
    private void ApplySnapshot(ElementSnapshot snapshot)
    {
        _snapshot = snapshot;
        SelectedId = snapshot.Summary.Id;
        Header = $"{snapshot.Summary.Type}  {snapshot.Summary.Name}".TrimEnd();
        Properties.Clear();

        foreach (var property in snapshot.Properties)
        {
            Properties.Add(property);
        }

        QuickActions.Clear();

        foreach (var action in snapshot.Actions)
        {
            var command = NewCommand(() => InvokeActionAsync(action), () => true);
            QuickActions.Add(new QuickActionItem(action.Label, command));
        }
    }

    // Removes everything that belongs to the source on the screen.
    private void ClearState()
    {
        _highlighter.HideAll();
        Screen.Clear();
        _live.Reset();

        // Raise the version, so an answer that is still on its way is not shown.
        _selectionVersion++;
        _snapshot = null;
        _lastFocusId = null;
        SelectedId = string.Empty;
        Header = EmptyHeader;
        RootNodes.Clear();
        Properties.Clear();
        Locators.Clear();
        QuickActions.Clear();
        TestResult = string.Empty;
        InvokeResult = string.Empty;
        LocatorHint = PauseHint;
    }

    // Leaves the source on the screen and shows the next one, if there is any.
    private async Task DisconnectAsync()
    {
        if (_source is not { } source)
        {
            return;
        }

        // Show another source first, so nothing uses this one while it ends.
        Sources.Remove(source);
        await SwitchSourceAsync(Sources.LastOrDefault()).ConfigureAwait(true);
        await source.DisposeAsync().ConfigureAwait(true);
        StatusText = source.IsOwner
            ? $"Left {source.DisplayName}."
            : $"Left {source.DisplayName}. The session stays open on the driver.";
    }

    // Finds the control under the cursor in the source on the screen.
    private Task<HitResult> FindHitAsync(InspectorPoint point)
    {
        return _source is null
            ? Task.FromResult<HitResult>(null)
            : _source.GetElementAtAsync(point);
    }

    // Removes the frames of the locator test. The frame of the selection stays.
    private void HideMatches()
    {
        _highlighter.HideMatches();
        Screen.HideMatches();
    }

    // Loads the agent into the chosen application, or shows it when that is already done.
    private async Task InspectApplicationAsync()
    {
        var option = SelectedApplication;
        var known = Sources.FirstOrDefault(i => i.ProcessId == option.Application.ProcessId && !i.Features.HasScreenCanvas);

        if (known is not null)
        {
            await SwitchSourceAsync(known).ConfigureAwait(true);

            return;
        }

        StatusText = $"Connecting to {option.Display}…";
        var client = await Task.Run(() => _applications.ConnectAsync(option)).ConfigureAwait(true);
        var source = new InspectorSource(client);
        Sources.Add(source);
        await SwitchSourceAsync(source).ConfigureAwait(true);
    }

    // Runs an action and shows what it changed.
    private async Task InvokeActionAsync(QuickAction action)
    {
        // Keep the control, because hovering can select another one while the action runs.
        var id = SelectedId;
        await _source.InvokeActionAsync(id, action.Id, ActionText).ConfigureAwait(true);
        await UpdateAfterActionAsync(id).ConfigureAwait(true);
        StatusText = $"{action.Label}: {id}";
    }

    // Runs the member call and shows its result.
    private async Task InvokeMemberAsync()
    {
        var id = SelectedId;
        var invocation = new MemberInvocation
        {
            Arguments = ArgumentParser.ConvertToArguments(InvokeArguments),
            Kind = InvokeKind,
            Name = InvokeName.Trim()
        };
        InvokeResult = string.Empty;
        InvokeResult = await _source.InvokeMemberAsync(id, invocation).ConfigureAwait(true);
        await UpdateAfterActionAsync(id).ConfigureAwait(true);
        StatusText = $"{invocation.Kind} {invocation.Name}: {id}";
    }

    // Chooses the menu item in the window of the selection.
    private async Task InvokeMenuAsync()
    {
        var path = MenuPath.Split(
            '>',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
        var id = SelectedId;
        await _source.InvokeMenuAsync(_snapshot.WindowId, path).ConfigureAwait(true);
        await UpdateAfterActionAsync(id).ConfigureAwait(true);
        StatusText = $"Chose {string.Join(" > ", path)}.";
    }

    // Gets the locators of a control and shows them, unless another control was selected meanwhile.
    private async Task LoadLocatorsAsync(string id)
    {
        LocatorHint = "Checking locators…";
        var locators = await _source.GetLocatorsAsync(id).ConfigureAwait(true);

        if (id != SelectedId)
        {
            return;
        }

        Locators.Clear();

        foreach (var locator in locators)
        {
            Locators.Add(locator);
        }

        LocatorHint = locators.Count == 0
            ? "The application itself has no locator."
            : "The driver searched for each of these just now.";
    }

    // Reads the tree of the source on the screen.
    private async Task LoadSourceAsync()
    {
        ClearState();

        if (_source is not { } source)
        {
            TreeHint = EmptyHint;

            return;
        }

        TreeHint = "The application could not be read. Press Refresh, or Disconnect.";
        StatusText = $"Reading {source.DisplayName}…";
        var root = await source.GetRootAsync().ConfigureAwait(true);

        if (!ReferenceEquals(source, _source))
        {
            return;
        }

        var node = new TreeNodeViewModel(
            root,
            source.GetChildrenAsync,
            onSelected: i => _ = RunAsync(() => SelectAsync(i.Id, isDeliberate: true))
        );
        RootNodes.Add(node);
        await node.LoadChildrenAsync().ConfigureAwait(true);
        node.IsExpanded = true;
        TreeHint = string.Empty;
        await RefreshScreenAsync().ConfigureAwait(true);
        StatusText = $"{source.DisplayName}: {node.Children.Count} window(s).";
    }

    // Selects a neighbour in the tree. Hovering is paused, or else it would take the selection back.
    private async Task NavigateAsync(string direction)
    {
        var target = await _source.GetRelativeIdAsync(SelectedId, direction).ConfigureAwait(true);

        if (target is null)
        {
            StatusText = "There is no control in that direction.";

            return;
        }

        IsPaused = true;
        await SelectAsync(target, isDeliberate: true).ConfigureAwait(true);
    }

    // Creates a command that reports its failure in the status line.
    private RelayCommand NewCommand(Func<Task> command, Func<bool> canExecute)
    {
        return new RelayCommand(_ => _ = RunAsync(command), _ => canExecute());
    }

    // Lists the applications and keeps the chosen one when it still runs.
    private async Task RefreshApplicationsAsync()
    {
        var processId = SelectedApplication?.Application.ProcessId;
        var applications = await Task.Run(_applications.GetApplicationsAsync).ConfigureAwait(true);
        Applications.Clear();

        foreach (var application in applications)
        {
            Applications.Add(application);
        }

        // Offer the first application when nothing was chosen before.
        var first = applications.Count > 0
            ? applications[0]
            : null;
        SelectedApplication = applications.FirstOrDefault(i => i.Application.ProcessId == processId)
            ?? first;
        StatusText = applications.Count == 0
            ? "No Swing application is running on this computer."
            : $"{applications.Count} Swing application(s) on this computer.";
    }

    // Takes a new screenshot when the source shows one.
    private async Task RefreshScreenAsync()
    {
        if (!Features.HasScreenCanvas)
        {
            return;
        }

        var source = _source;
        var capture = await source.GetScreenCaptureAsync().ConfigureAwait(true);

        if (ReferenceEquals(source, _source))
        {
            Screen.ApplyCapture(capture);
        }
    }

    // Opens the tree down to a control and marks it there.
    private async Task RevealInTreeAsync(ElementSnapshot snapshot)
    {
        var node = RootNodes.FirstOrDefault();

        if (node is null)
        {
            return;
        }

        // Skip the application, which is the top of the tree already.
        foreach (var id in snapshot.AncestorIds.Append(snapshot.Summary.Id).Skip(1))
        {
            node = await node.OpenChildAsync(id).ConfigureAwait(true);

            if (node is null)
            {
                return;
            }
        }

        node.SelectSilently();
    }

    // Runs a command and reports its failure.
    private async Task RunAsync(Func<Task> command)
    {
        try
        {
            await command().ConfigureAwait(true);
        }
        catch (Exception e)
        {
            await ShowErrorAsync(e).ConfigureAwait(true);
        }
    }

    // Shows a control. Locators take several searches, so hovering leaves them out.
    private async Task SelectAsync(string id, bool isDeliberate)
    {
        var version = ++_selectionVersion;
        var snapshot = await _source.GetSnapshotAsync(id).ConfigureAwait(true);

        if (version != _selectionVersion)
        {
            return;
        }

        if (snapshot is null)
        {
            StatusText = $"{id} is gone.";

            return;
        }

        ApplySnapshot(snapshot);
        ShowSelection();
        await RevealInTreeAsync(snapshot).ConfigureAwait(true);

        if (version != _selectionVersion)
        {
            return;
        }

        StatusText = $"Selected {id}";

        if (isDeliberate || IsPaused)
        {
            await LoadLocatorsAsync(id).ConfigureAwait(true);

            return;
        }

        Locators.Clear();
        LocatorHint = PauseHint;
    }

    // Selects the control with the keyboard focus when that changed.
    private async Task SelectFocusedAsync()
    {
        var id = await _source.GetFocusedIdAsync().ConfigureAwait(true);

        if (id is not null && id != _lastFocusId)
        {
            _lastFocusId = id;
            await SelectAsync(id, isDeliberate: true).ConfigureAwait(true);
        }
    }

    // Sends the key and shows what it changed.
    private async Task SendKeyAsync()
    {
        var id = SelectedId;
        var key = SelectedKey;
        await _source.SendKeyAsync(id, key).ConfigureAwait(true);
        await UpdateAfterActionAsync(id).ConfigureAwait(true);
        StatusText = $"Sent {key.Name} to {id}.";
    }

    // Copies a text. Another program can hold the clipboard for a moment.
    private void SetClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
            StatusText = "Copied.";
        }
        catch (ExternalException)
        {
            StatusText = "The clipboard is busy. Try again.";
        }
    }

    // Maximizes the window of the selection.
    private async Task SetWindowMaximizedAsync()
    {
        var id = SelectedId;
        await _source.SetWindowMaximizedAsync(_snapshot.WindowId).ConfigureAwait(true);
        await UpdateAfterActionAsync(id).ConfigureAwait(true);
        StatusText = "The window is maximized.";
    }

    // Reports a failure. An application that ended takes its source with it.
    private async Task ShowErrorAsync(Exception exception)
    {
        if (exception is not SwingDriverException driverException)
        {
            StatusText = exception.GetBaseException().Message;

            return;
        }

        var isEnded = driverException.ErrorKind is SwingErrorKinds.ApplicationClosed or SwingErrorKinds.AgentNotConnected
            || driverException.Error == WebDriverErrorCodes.InvalidSessionId;

        if (isEnded && _source is { } source)
        {
            Sources.Remove(source);
            await RunAsync(() => SwitchSourceAsync(Sources.LastOrDefault())).ConfigureAwait(true);
            await RunAsync(() => source.DisposeAsync().AsTask()).ConfigureAwait(true);
            StatusText = $"{source.DisplayName} has ended.";

            return;
        }

        StatusText = $"{driverException.Error}: {driverException.Message}";
    }

    // Puts the frame around the selection, or removes it.
    private void ShowSelection()
    {
        if (!IsHighlighterEnabled || _snapshot is null)
        {
            _highlighter.HideAll();
            Screen.ShowSelection(rectangle: null, label: string.Empty);

            return;
        }

        if (Features.HasDesktopOverlay)
        {
            _highlighter.ShowSelection(_snapshot.DesktopRectangle, Header);
        }

        Screen.ShowSelection(_snapshot.Rectangle, Header);
    }

    // Shows another source, or the start page without one.
    private Task SwitchSourceAsync(InspectorSource source)
    {
        _source = source;
        OnPropertyChanged(nameof(SelectedSource));
        OnPropertyChanged(nameof(Features));
        CommandManager.InvalidateRequerySuggested();

        return LoadSourceAsync();
    }

    // Brings the window of the selection to the front.
    private async Task SwitchWindowAsync()
    {
        var id = SelectedId;
        await _source.SwitchWindowAsync(_snapshot.WindowId).ConfigureAwait(true);
        await UpdateAfterActionAsync(id).ConfigureAwait(true);
        StatusText = "The window is in front.";
    }

    // Tests whether something inside a window is selected, which the control commands need.
    private bool TestHasControl()
    {
        return TestHasWindow() && _snapshot.WindowId != _snapshot.Summary.Id;
    }

    // Tests whether a window or something inside it is selected.
    private bool TestHasWindow()
    {
        return !string.IsNullOrEmpty(_snapshot?.WindowId);
    }

    // Runs the locator and puts a frame around every match.
    private async Task TestLocatorAsync()
    {
        TestResult = string.Empty;
        var locator = new LocatorModel
        {
            Using = TestStrategy,
            Value = TestValue
        };
        var (count, hits) = await _source.FindElementsAsync(locator).ConfigureAwait(true);

        // Pause, or else hovering would remove the frames at once.
        IsPaused = true;
        TestResult = count == 1
            ? "1 match"
            : $"{count} matches";
        var labels = hits
            .Select((hit, index) => $"#{index + 1}  {hit.Summary.Type}  {hit.Summary.Name}".TrimEnd())
            .ToArray();

        if (Features.HasDesktopOverlay)
        {
            var frames = hits.Select((hit, index) => (hit.DesktopRectangle, labels[index]));
            _highlighter.ShowMatches([.. frames]);
        }

        Screen.ShowMatches([.. hits.Select((hit, index) => (hit.Rectangle, labels[index]))]);
    }

    // Tests whether a property row passes the switch and the filter.
    private bool TestPropertyVisible(object item)
    {
        if (item is not PropertyEntry entry || (!ShowAllProperties && !entry.IsBasic))
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(PropertyFilter)
            || entry.Name.Contains(PropertyFilter, StringComparison.OrdinalIgnoreCase)
            || entry.Value.Contains(PropertyFilter, StringComparison.OrdinalIgnoreCase);
    }

    // Shows the application after an action. The control itself can be gone, for example with its dialog.
    private async Task UpdateAfterActionAsync(string id)
    {
        await RefreshScreenAsync().ConfigureAwait(true);

        if (RootNodes.FirstOrDefault() is { } root)
        {
            await root.UpdateChildrenAsync().ConfigureAwait(true);
        }

        await SelectAsync(id, isDeliberate: true).ConfigureAwait(true);
    }
    #endregion
}
