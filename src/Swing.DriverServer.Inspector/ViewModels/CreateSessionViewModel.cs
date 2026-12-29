using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Input;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Inspector.Models;
using Swing.DriverServer.Inspector.Mvvm;
using Swing.DriverServer.Inspector.Services;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.Inspector.ViewModels;

/// <summary>
/// Holds the state of the dialog that creates a driver session or joins an open one.
/// </summary>
/// <remarks>
/// The form and the JSON show the same capabilities. A change in the form rewrites only its own members of
/// <c>swing:options</c>, so options without a field, such as <c>startTimeout</c>, survive.
/// </remarks>
public sealed class CreateSessionViewModel : ObservableObject
{
    #region *** Constants    ***
    // The member of the options that describes a running application.
    private const string AttachKey = "attach";

    // Reports JSON that is valid but no object.
    private const string ObjectMessage = "The capabilities must be a JSON object.";

    // Writes JSON for a person, with the indent of the other G4 editors.
    private static readonly JsonSerializerOptions IndentedJson = new()
    {
        IndentSize = 4,
        WriteIndented = true
    };
    #endregion

    #region *** Fields       ***
    // Lists the applications of this computer.
    private readonly Func<Task<IReadOnlyList<ApplicationOption>>> _getApplicationsAsync;

    // Keeps the saved settings.
    private readonly CapabilitySetStore _store;

    // Backs ApplicationPath.
    private string _applicationPath = string.Empty;

    // Backs Arguments.
    private string _arguments = string.Empty;

    // Backs CapabilitiesJson.
    private string _capabilitiesJson = "{}";

    // Backs DriverUrl.
    private string _driverUrl = SwingDriverClient.DefaultDriverUrl;

    // Backs IsBusy.
    private bool _isBusy;

    // Set while one side writes the other, so they do not answer each other forever.
    private bool _isSyncing;

    // Backs JavaArguments.
    private string _javaArguments = string.Empty;

    // Backs JavaPath.
    private string _javaPath = string.Empty;

    // Backs JsonError.
    private string _jsonError = string.Empty;

    // Backs MainClass.
    private string _mainClass = string.Empty;

    // Backs ProcessId.
    private string _processId = string.Empty;

    // Backs SelectedApplication.
    private ApplicationOption _selectedApplication;

    // Backs SelectedOpenSession.
    private string _selectedOpenSession;

    // Backs SelectedSet.
    private CapabilitySet _selectedSet;

    // Backs SetName.
    private string _setName = string.Empty;

    // Backs StatusText.
    private string _statusText = string.Empty;

    // Backs WindowTitle.
    private string _windowTitle = string.Empty;

    // Backs WorkingDirectory.
    private string _workingDirectory = string.Empty;

    /// <summary>
    /// Occurs when <see cref="Result"/> is ready and the dialog can close.
    /// </summary>
    public event EventHandler Completed;
    #endregion

    #region *** Constructors ***
    /// <summary>
    /// Initializes a new instance and reads the saved settings.
    /// </summary>
    /// <param name="store">Keeps the saved settings.</param>
    /// <param name="getApplicationsAsync">Lists the applications of this computer.</param>
    public CreateSessionViewModel(
        CapabilitySetStore store,
        Func<Task<IReadOnlyList<ApplicationOption>>> getApplicationsAsync
    )
    {
        AssertArguments(store, getApplicationsAsync);
        _store = store;
        _getApplicationsAsync = getApplicationsAsync;

        AttachCommand = NewCommand(AttachAsync, () => !string.IsNullOrEmpty(SelectedOpenSession));
        CreateCommand = NewCommand(CreateAsync, () => JsonError.Length == 0);
        DeleteSetCommand = new RelayCommand(_ => RemoveSet(), _ => SelectedSet is not null);
        FormatJsonCommand = new RelayCommand(_ => FormatJson());
        PrefillCommand = new RelayCommand(
            _ => SetApplication(SelectedApplication),
            _ => SelectedApplication is not null
        );
        RefreshApplicationsCommand = NewCommand(RefreshApplicationsAsync, () => true);
        RefreshOpenSessionsCommand = NewCommand(RefreshOpenSessionsAsync, () => true);
        RenameSetCommand = new RelayCommand(
            _ => RenameSet(),
            _ => SelectedSet is not null && !string.IsNullOrWhiteSpace(SetName)
        );
        SaveSetCommand = new RelayCommand(
            _ => SaveSet(),
            _ => !string.IsNullOrWhiteSpace(SetName) && JsonError.Length == 0
        );

        foreach (var set in _store.ReadSets())
        {
            SavedSets.Add(set);
        }

        return;

        // Requires both collaborators, because the commands use them without a check.
        static void AssertArguments(
            CapabilitySetStore store,
            Func<Task<IReadOnlyList<ApplicationOption>>> getApplicationsAsync
        )
        {
            ArgumentNullException.ThrowIfNull(argument: store);
            ArgumentNullException.ThrowIfNull(argument: getApplicationsAsync);
        }
    }
    #endregion

    #region *** Properties   ***
    /// <summary>
    /// Gets or sets the jar file or the program to start.
    /// </summary>
    public string ApplicationPath
    {
        get => _applicationPath;
        set => SetFormField(ref _applicationPath, value);
    }

    /// <summary>
    /// Gets the running Swing applications of this computer.
    /// </summary>
    public ObservableCollection<ApplicationOption> Applications { get; } = [];

    /// <summary>
    /// Gets or sets the arguments of the application, separated by spaces.
    /// </summary>
    public string Arguments
    {
        get => _arguments;
        set => SetFormField(ref _arguments, value);
    }

    /// <summary>
    /// Gets the command that joins the selected open session.
    /// </summary>
    public ICommand AttachCommand { get; }

    /// <summary>
    /// Gets or sets the capabilities as JSON.
    /// </summary>
    public string CapabilitiesJson
    {
        get => _capabilitiesJson;
        set
        {
            if (SetProperty(ref _capabilitiesJson, value) && !_isSyncing)
            {
                UpdateForm();
            }
        }
    }

    /// <summary>
    /// Gets the command that creates the session.
    /// </summary>
    public ICommand CreateCommand { get; }

    /// <summary>
    /// Gets the command that deletes the selected saved set.
    /// </summary>
    public ICommand DeleteSetCommand { get; }

    /// <summary>
    /// Gets or sets the address of the driver.
    /// </summary>
    public string DriverUrl
    {
        get => _driverUrl;
        set => SetProperty(ref _driverUrl, value);
    }

    /// <summary>
    /// Gets the command that indents the JSON.
    /// </summary>
    public ICommand FormatJsonCommand { get; }

    /// <summary>
    /// Gets a value indicating whether the dialog waits for a driver.
    /// </summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>
    /// Gets or sets the arguments of Java, separated by spaces.
    /// </summary>
    public string JavaArguments
    {
        get => _javaArguments;
        set => SetFormField(ref _javaArguments, value);
    }

    /// <summary>
    /// Gets or sets the Java program.
    /// </summary>
    public string JavaPath
    {
        get => _javaPath;
        set => SetFormField(ref _javaPath, value);
    }

    /// <summary>
    /// Gets the mistake in the JSON. Empty when it is valid.
    /// </summary>
    public string JsonError
    {
        get => _jsonError;
        private set => SetProperty(ref _jsonError, value);
    }

    /// <summary>
    /// Gets or sets the main class of the application to attach to.
    /// </summary>
    public string MainClass
    {
        get => _mainClass;
        set => SetFormField(ref _mainClass, value);
    }

    /// <summary>
    /// Gets the open sessions of the driver.
    /// </summary>
    public ObservableCollection<string> OpenSessions { get; } = [];

    /// <summary>
    /// Gets the command that copies the selected application into the form.
    /// </summary>
    public ICommand PrefillCommand { get; }

    /// <summary>
    /// Gets or sets the process of the application to attach to.
    /// </summary>
    public string ProcessId
    {
        get => _processId;
        set => SetFormField(ref _processId, value);
    }

    /// <summary>
    /// Gets the command that lists the applications again.
    /// </summary>
    public ICommand RefreshApplicationsCommand { get; }

    /// <summary>
    /// Gets the command that lists the open sessions again.
    /// </summary>
    public ICommand RefreshOpenSessionsCommand { get; }

    /// <summary>
    /// Gets the command that renames the selected saved set.
    /// </summary>
    public ICommand RenameSetCommand { get; }

    /// <summary>
    /// Gets the source of the session. Null until the dialog succeeded.
    /// </summary>
    public InspectorSource Result { get; private set; }

    /// <summary>
    /// Gets the saved settings by name.
    /// </summary>
    public ObservableCollection<CapabilitySet> SavedSets { get; } = [];

    /// <summary>
    /// Gets the command that saves the settings under the name.
    /// </summary>
    public ICommand SaveSetCommand { get; }

    /// <summary>
    /// Gets or sets the application to copy into the form.
    /// </summary>
    public ApplicationOption SelectedApplication
    {
        get => _selectedApplication;
        set => SetProperty(ref _selectedApplication, value);
    }

    /// <summary>
    /// Gets or sets the open session to join.
    /// </summary>
    public string SelectedOpenSession
    {
        get => _selectedOpenSession;
        set => SetProperty(ref _selectedOpenSession, value);
    }

    /// <summary>
    /// Gets or sets the saved set. Choosing one loads it.
    /// </summary>
    public CapabilitySet SelectedSet
    {
        get => _selectedSet;
        set
        {
            if (SetProperty(ref _selectedSet, value) && value is not null)
            {
                SetName = value.Name;
                DriverUrl = value.DriverUrl;
                CapabilitiesJson = value.Capabilities;
            }
        }
    }

    /// <summary>
    /// Gets or sets the name for saving and renaming.
    /// </summary>
    public string SetName
    {
        get => _setName;
        set => SetProperty(ref _setName, value);
    }

    /// <summary>
    /// Gets the text of the status line.
    /// </summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>
    /// Gets or sets the window title of the application to attach to.
    /// </summary>
    public string WindowTitle
    {
        get => _windowTitle;
        set => SetFormField(ref _windowTitle, value);
    }

    /// <summary>
    /// Gets or sets the folder the application starts in.
    /// </summary>
    public string WorkingDirectory
    {
        get => _workingDirectory;
        set => SetFormField(ref _workingDirectory, value);
    }
    #endregion

    #region *** Methods      ***
    /// <summary>
    /// Joins the selected open session. The inspector never ends it.
    /// </summary>
    /// <returns>A task that ends when the session is loaded.</returns>
    public Task AttachAsync()
    {
        return ConnectAsync(client => client.ConnectSessionAsync(SelectedOpenSession));
    }

    /// <summary>
    /// Creates a session with the capabilities.
    /// </summary>
    /// <returns>A task that ends when the session is loaded.</returns>
    public Task CreateAsync()
    {
        var capabilities = JsonNode.Parse(CapabilitiesJson) as JsonObject
            ?? throw new FormatException(ObjectMessage);
        StatusText = "Creating the session…";

        return ConnectAsync(client => client.NewSessionAsync(capabilities));
    }

    /// <summary>
    /// Indents the JSON. Text with a mistake stays as it is.
    /// </summary>
    public void FormatJson()
    {
        if (ReadJson() is { } root)
        {
            CapabilitiesJson = root.ToJsonString(IndentedJson);
        }
    }

    /// <summary>
    /// Copies a running application into the form and removes what starts another one.
    /// </summary>
    /// <param name="option">The application.</param>
    public void SetApplication(ApplicationOption option)
    {
        ArgumentNullException.ThrowIfNull(argument: option);
        UpdateSilently(() =>
        {
            ApplicationPath = string.Empty;
            Arguments = string.Empty;
            JavaArguments = string.Empty;
            JavaPath = string.Empty;
            MainClass = string.Empty;
            ProcessId = option.Application.ProcessId.ToString(CultureInfo.InvariantCulture);
            WindowTitle = string.Empty;
            WorkingDirectory = string.Empty;
        });
        UpdateJson();
    }

    // Writes a list as one line. An item with a space or a quote is quoted, and quotes inside it are doubled.
    private static string JoinArguments(JsonNode node)
    {
        if (node is not JsonArray items)
        {
            return ReadText(node);
        }

        return string.Join(' ', items.Select(QuoteArgument));

        // Adds quotes only where the text could not be split again without them.
        static string QuoteArgument(JsonNode item)
        {
            var text = ReadText(item);

            return text.Length == 0 || text.Any(c => c == '"' || char.IsWhiteSpace(c))
                ? $"\"{text.Replace("\"", "\"\"")}\""
                : text;
        }
    }

    // Reads a value as text; a number keeps its form.
    private static string ReadText(JsonNode node)
    {
        return node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : node?.ToJsonString() ?? string.Empty;
    }

    // Writes one member, or removes it when the field is empty.
    private static void SetMember(JsonObject target, string name, JsonNode value)
    {
        if (value is null)
        {
            target.Remove(name);

            return;
        }

        target[name] = value;
    }

    // Splits one line into a list, the reverse of JoinArguments. An empty line gives no list.
    private static JsonArray SplitArguments(string line)
    {
        var items = new JsonArray();
        var item = new StringBuilder();
        var hasItem = false;
        var isQuoted = false;

        for (var i = 0; i < line.Length; i++)
        {
            var character = line[i];
            var isDoubled = isQuoted && character == '"' && i + 1 < line.Length && line[i + 1] == '"';

            if (isDoubled)
            {
                item.Append(character);
                i++;
            }
            else if (character == '"')
            {
                isQuoted = !isQuoted;
                hasItem = true;
            }
            else if (!isQuoted && char.IsWhiteSpace(character))
            {
                AddItem();
            }
            else
            {
                item.Append(character);
                hasItem = true;
            }
        }

        AddItem();

        return items.Count == 0
            ? null
            : items;

        // Ends the current item, if there is one.
        void AddItem()
        {
            if (hasItem)
            {
                items.Add(JsonValue.Create(item.ToString()));
            }

            item.Clear();
            hasItem = false;
        }
    }

    // Opens a session and reads it once, so a wrong one fails here and not in the main window.
    private async Task ConnectAsync(Func<SwingDriverClient, Task> openAsync)
    {
        var client = new SwingDriverClient(DriverUrl);
        var source = new InspectorSource(client);

        try
        {
            await openAsync(client).ConfigureAwait(true);
            StatusText = "Reading the application…";
            await source.GetRootAsync().ConfigureAwait(true);
        }
        catch
        {
            // Nobody else knows the session, so end it here if it is ours.
            await source.DisposeAsync().ConfigureAwait(true);
            throw;
        }

        Result = source;
        Completed?.Invoke(this, EventArgs.Empty);
    }

    // Creates a command that is off while the dialog waits, and reports its failure in the status line.
    private RelayCommand NewCommand(Func<Task> command, Func<bool> canExecute)
    {
        return new RelayCommand(_ => _ = RunAsync(command), _ => !IsBusy && canExecute());
    }

    // Reads the JSON and reports a mistake. Empty text counts as an empty object.
    private JsonObject ReadJson()
    {
        try
        {
            var text = string.IsNullOrWhiteSpace(CapabilitiesJson)
                ? "{}"
                : CapabilitiesJson;
            var root = JsonNode.Parse(text) as JsonObject;
            JsonError = root is null
                ? ObjectMessage
                : string.Empty;

            return root;
        }
        catch (JsonException e)
        {
            JsonError = e.Message;

            return null;
        }
    }

    // Lists the applications of this computer.
    private async Task RefreshApplicationsAsync()
    {
        var applications = await Task.Run(_getApplicationsAsync).ConfigureAwait(true);
        Applications.Clear();

        foreach (var application in applications)
        {
            Applications.Add(application);
        }

        SelectedApplication = applications.Count > 0
            ? applications[0]
            : null;
    }

    // Lists the open sessions of the driver.
    private async Task RefreshOpenSessionsAsync()
    {
        await using var client = new SwingDriverClient(DriverUrl);
        var sessions = await client.GetSessionsAsync().ConfigureAwait(true);
        OpenSessions.Clear();

        foreach (var session in sessions)
        {
            OpenSessions.Add(session);
        }

        SelectedOpenSession = sessions.Count > 0
            ? sessions[0]
            : null;
        StatusText = $"{sessions.Count} open session(s).";
    }

    // Deletes the selected saved set.
    private void RemoveSet()
    {
        SavedSets.Remove(SelectedSet);
        SelectedSet = null;
        SaveSets("The set is deleted.");
    }

    // Renames the selected saved set. A name belongs to one set only.
    private void RenameSet()
    {
        var name = SetName.Trim();
        var selected = SelectedSet;

        if (SavedSets.Any(i => i != selected && string.Equals(
            i.Name,
            name,
            StringComparison.OrdinalIgnoreCase
        )))
        {
            StatusText = $"Another set has the name '{name}'.";

            return;
        }

        selected.Name = name;
        SortSets(selected);
        SaveSets($"The set is now '{name}'.");
    }

    // Runs a command that waits for a driver and reports its failure.
    private async Task RunAsync(Func<Task> command)
    {
        IsBusy = true;

        try
        {
            await command().ConfigureAwait(true);
        }
        catch (Exception e)
        {
            StatusText = e is SwingDriverException driverException
                ? $"{driverException.Error}: {driverException.Message}"
                : e.GetBaseException().Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Saves the settings under the name and replaces a set that has it already.
    private void SaveSet()
    {
        var name = SetName.Trim();
        var set = SavedSets.FirstOrDefault(i => string.Equals(
            i.Name,
            name,
            StringComparison.OrdinalIgnoreCase
        ));

        if (set is null)
        {
            set = new CapabilitySet
            {
                Name = name
            };
            SavedSets.Add(set);
        }

        set.DriverUrl = DriverUrl;
        set.Capabilities = CapabilitiesJson;
        SortSets(set);
        SaveSets($"The set '{name}' is saved.");
    }

    // Writes the sets to the disk and reports the result.
    private void SaveSets(string message)
    {
        try
        {
            _store.SaveSets(SavedSets);
            StatusText = message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            StatusText = $"'{_store.FilePath}' could not be written. {e.Message}";
        }
    }

    // Changes a field and the JSON with it.
    private void SetFormField(
        ref string field,
        string value,
        [CallerMemberName] string propertyName = null
    )
    {
        if (SetProperty(ref field, value ?? string.Empty, propertyName) && !_isSyncing)
        {
            UpdateJson();
        }
    }

    // Puts the sets in the order of their names and keeps one selected without loading it again.
    private void SortSets(CapabilitySet selected)
    {
        var sorted = SavedSets.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        SavedSets.Clear();

        foreach (var set in sorted)
        {
            SavedSets.Add(set);
        }

        _selectedSet = selected;
        OnPropertyChanged(nameof(SelectedSet));
    }

    // Fills the form from the JSON. JSON with a mistake leaves the form alone.
    private void UpdateForm()
    {
        if (ReadJson() is not { } root)
        {
            return;
        }

        var options = root[SwingOptionsModel.CapabilityName] as JsonObject;
        var attach = options?[AttachKey] as JsonObject;
        UpdateSilently(() =>
        {
            ApplicationPath = ReadText(options?["app"]);
            Arguments = JoinArguments(options?["arguments"]);
            JavaArguments = JoinArguments(options?["javaArguments"]);
            JavaPath = ReadText(options?["javaPath"]);
            MainClass = ReadText(attach?["mainClass"]);
            ProcessId = ReadText(attach?["processId"]);
            WindowTitle = ReadText(attach?["windowTitle"]);
            WorkingDirectory = ReadText(options?["workingDirectory"]);
        });
    }

    // Writes the form into the JSON and keeps everything the form does not show.
    private void UpdateJson()
    {
        // Start again when the JSON has a mistake, because nothing in it can be kept safely.
        var root = ReadJson() ?? [];
        var options = root[SwingOptionsModel.CapabilityName] as JsonObject ?? [];
        var attach = options[AttachKey] as JsonObject ?? [];

        SetMember(
            options,
            "app",
            NewText(ApplicationPath)
        );
        SetMember(
            options,
            "arguments",
            SplitArguments(Arguments)
        );
        SetMember(
            options,
            "javaArguments",
            SplitArguments(JavaArguments)
        );
        SetMember(
            options,
            "javaPath",
            NewText(JavaPath)
        );
        SetMember(
            options,
            "workingDirectory",
            NewText(WorkingDirectory)
        );
        SetMember(
            attach,
            "mainClass",
            NewText(MainClass)
        );
        SetMember(
            attach,
            "windowTitle",
            NewText(WindowTitle)
        );

        // Text that is no number stays text, and the driver explains what is wrong with it.
        var hasProcess = int.TryParse(
            ProcessId,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var process
        );
        var processValue = hasProcess
            ? JsonValue.Create(process)
            : NewText(ProcessId);
        SetMember(attach, "processId", processValue);

        // Take both out before they are put back, because a node can have one parent only.
        options.Remove(AttachKey);
        root.Remove(SwingOptionsModel.CapabilityName);
        SetMember(
            options,
            AttachKey,
            NewObject(attach)
        );
        SetMember(
            root,
            SwingOptionsModel.CapabilityName,
            NewObject(options)
        );
        UpdateSilently(() => CapabilitiesJson = root.ToJsonString(IndentedJson));
        JsonError = string.Empty;

        return;

        // Leaves out an object without members.
        static JsonObject NewObject(JsonObject value)
        {
            return value.Count == 0
                ? null
                : value;
        }

        // Creates a text value, or nothing for an empty field.
        static JsonNode NewText(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? null
                : JsonValue.Create(value.Trim());
        }
    }

    // Changes one side without an answer from the other.
    private void UpdateSilently(Action change)
    {
        _isSyncing = true;

        try
        {
            change();
        }
        finally
        {
            _isSyncing = false;
        }
    }
    #endregion
}
