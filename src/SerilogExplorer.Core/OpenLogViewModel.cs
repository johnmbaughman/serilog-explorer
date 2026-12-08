using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SerilogExplorer.Core;

/// <summary>Owns explicit file/template selection, recent choices, and current-catalog validation for Open Log.</summary>
public sealed partial class OpenLogViewModel : ObservableObject
{
    private readonly ViewerSettingsStore _store;
    private readonly string? _initialTemplateName;

    /// <summary>Loads choices without changing history; a missing catalog is seeded by the existing store.</summary>
    /// <param name="store">The settings transaction owner.</param>
    /// <param name="current">The displayed snapshot, whose identity and contents are never changed by this dialog.</param>
    public OpenLogViewModel(ViewerSettingsStore store, LogSnapshot? current = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _initialTemplateName = current?.UsesTemporaryTemplate == true ? null : current?.Template.Name ?? "Serilog Explorer";
        PathText = current?.FilePath ?? "";
        Reload();
    }

    /// <summary>Gets the saved catalog, or explicitly labeled temporary built-ins when settings cannot be read.</summary>
    [ObservableProperty]
    public partial ImmutableArray<LogTemplate> Templates { get; private set; } = [];

    /// <summary>Gets successfully opened recent files and their current template associations.</summary>
    [ObservableProperty]
    public partial ImmutableArray<RecentLogFile> RecentFiles { get; private set; } = [];

    /// <summary>Gets recent folders for initializing the native Browse dialog.</summary>
    [ObservableProperty]
    public partial ImmutableArray<string> RecentFolders { get; private set; } = [];

    /// <summary>Gets or sets the path to open; a missing file remains a load error rather than being removed from history.</summary>
    [ObservableProperty]
    public partial string PathText { get; set; } = "";

    /// <summary>Gets or sets the explicit template selection; null is invalid even when other templates exist.</summary>
    [ObservableProperty]
    public partial LogTemplate? SelectedTemplate { get; set; }

    /// <summary>Gets or sets a recent file whose saved association is restored when selected.</summary>
    [ObservableProperty]
    public partial RecentLogFile? SelectedRecentFile { get; set; }

    /// <summary>Gets or sets the recent folder used by Browse; selecting it does not open or record any file.</summary>
    [ObservableProperty]
    public partial string? SelectedRecentFolder { get; set; }

    /// <summary>Gets whether current choices are explicit temporary built-ins rather than the saved catalog.</summary>
    [ObservableProperty]
    public partial bool UsesTemporaryTemplates { get; private set; }

    /// <summary>Gets a visible settings warning, including the temporary-choice and no-history contract when unavailable.</summary>
    [ObservableProperty]
    public partial string SettingsWarning { get; private set; } = "";

    /// <summary>Gets selection validation feedback without reading the selected log file.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpen))]
    public partial string ValidationMessage { get; private set; } = "";

    /// <summary>Gets an error from final selection validation or native browsing, retaining all entered fields.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = "";

    /// <summary>Gets whether the current fields form a syntactically valid file/template choice.</summary>
    public bool CanOpen => ValidationMessage.Length == 0 && SelectedTemplate is not null;

    /// <summary>Gets the native file picker's initial directory from the explicit recent-folder choice or entered path.</summary>
    public string? BrowseDirectory
    {
        get
        {
            if (SelectedRecentFolder is not null)
            {
                return SelectedRecentFolder;
            }
            return TryGetPath(out string? path) ? Path.GetDirectoryName(path) : null;
        }
    }

    /// <summary>Resolves the latest saved definition at acceptance, or retains the explicitly chosen temporary built-in.</summary>
    /// <param name="request">The selected immutable pair on success, or null when fields or settings changed.</param>
    /// <returns>True when selection is valid; no file is opened and no history is written here.</returns>
    public bool TryCreateRequest(out LogOpenRequest? request)
    {
        request = null;
        Validate();
        if (!CanOpen || !TryGetPath(out string? path))
        {
            return false;
        }
        try
        {
            LogTemplate selected = SelectedTemplate!;
            LogTemplate definition = UsesTemporaryTemplates ? selected : _store.LoadOrCreate().Templates
                .FirstOrDefault(item => string.Equals(item.Name, selected.Name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The selected template no longer exists. Reload or choose/create a template.");
            request = new(path!, CompiledLogTemplate.Compile(definition), UsesTemporaryTemplates);
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            ErrorMessage = exception.Message + " Reload to review current choices.";
            return false;
        }
    }

    [RelayCommand]
    private void Reload()
    {
        string? selectedName = SelectedTemplate?.Name;
        bool hadSelection = SelectedTemplate is not null;
        RecentLogFile? previousRecent = TryGetPath(out string? previousPath) ? RecentFiles.FirstOrDefault(file =>
            string.Equals(file.Path, previousPath, StringComparison.OrdinalIgnoreCase)) : null;
        bool usedSavedAssociation = selectedName is not null && string.Equals(selectedName, previousRecent?.TemplateName, StringComparison.OrdinalIgnoreCase);
        ErrorMessage = "";
        SettingsWarning = "";
        try
        {
            ViewerSettings settings = _store.LoadOrCreate();
            UsesTemporaryTemplates = false;
            Templates = settings.Templates;
            RecentFiles = settings.History.Files;
            RecentFolders = settings.History.Folders;
            SelectedRecentFile = null;
            SelectedRecentFolder = null;
            RecentLogFile? recent = TryGetPath(out string? path) ? RecentFiles.FirstOrDefault(file =>
                string.Equals(file.Path, path, StringComparison.OrdinalIgnoreCase)) : null;
            // Keep an explicit different choice when the editor closes. Only follow a rename for the association being used.
            if (!hadSelection)
            {
                SelectedTemplate = recent is { TemplateName: null } ? null
                    : FindTemplate(_initialTemplateName) ?? FindTemplate(recent?.TemplateName);
            }
            else if (usedSavedAssociation && recent is { TemplateName: null })
            {
                SelectedTemplate = null;
            }
            else
            {
                SelectedTemplate = FindTemplate(selectedName) ?? (usedSavedAssociation ? FindTemplate(recent?.TemplateName) : null);
            }
            if (Templates.IsEmpty)
            {
                SettingsWarning = "The template catalog is empty. Use Templates to create a valid template before opening a log.";
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            UsesTemporaryTemplates = true;
            Templates = ViewerSettings.Defaults.Templates;
            RecentFiles = [];
            RecentFolders = [];
            SelectedRecentFile = null;
            SelectedRecentFolder = null;
            SelectedTemplate = null;
            SettingsWarning = "Settings are unavailable. Choose a temporary built-in template explicitly. "
                + "Saved settings stay unchanged and recent history will not be saved. Repair settings and Reload to use the catalog. "
                + exception.Message;
        }
        Validate();
    }

    partial void OnSelectedRecentFileChanged(RecentLogFile? value)
    {
        if (value is not null)
        {
            PathText = value.Path;
            SelectedTemplate = FindTemplate(value.TemplateName);
            Validate();
        }
    }

    partial void OnPathTextChanged(string value)
    {
        if (SelectedRecentFile is not null && !string.Equals(value, SelectedRecentFile.Path, StringComparison.OrdinalIgnoreCase))
        {
            SelectedRecentFile = null;
        }
        Validate();
    }

    partial void OnSelectedTemplateChanged(LogTemplate? value)
    {
        Validate();
        OnPropertyChanged(nameof(CanOpen));
    }

    private LogTemplate? FindTemplate(string? name) => Templates.FirstOrDefault(item =>
        string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));

    private bool TryGetPath(out string? path)
    {
        path = null;
        if (string.IsNullOrWhiteSpace(PathText))
        {
            return false;
        }
        try
        {
            path = Path.GetFullPath(PathText.Trim());
            return Path.IsPathFullyQualified(path) && Path.GetFileName(path).Length > 0;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private void Validate()
    {
        ErrorMessage = "";
        ValidationMessage = !TryGetPath(out _) ? "Enter a log file path."
            : SelectedTemplate is null || !Templates.Contains(SelectedTemplate) ? "Choose a valid template before opening the log." : "";
        if (ValidationMessage.Length == 0)
        {
            try
            {
                CompiledLogTemplate.Compile(SelectedTemplate!);
            }
            catch (InvalidDataException exception)
            {
                ValidationMessage = exception.Message;
            }
        }
    }
}
