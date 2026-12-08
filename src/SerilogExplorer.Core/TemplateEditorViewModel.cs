using System.Collections.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SerilogExplorer.Core;

/// <summary>Owns explicit catalog drafts, validation, sample rendering, and immediate targeted persistence.</summary>
public sealed partial class TemplateEditorViewModel : ObservableObject
{
    private readonly ViewerSettingsStore _store;
    private LogTemplate? _original;

    /// <summary>Loads the catalog, reporting settings failures without replacing saved data.</summary>
    /// <param name="store">The existing transaction owner used for every load and mutation.</param>
    public TemplateEditorViewModel(ViewerSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        Reload();
    }

    /// <summary>Gets the most recently loaded or successfully saved catalog.</summary>
    [ObservableProperty]
    public partial ImmutableArray<LogTemplate> Templates { get; private set; } = [];

    /// <summary>Gets or sets the saved definition selected for inspection or a catalog operation.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(CloneCommand), nameof(DeleteCommand))]
    public partial LogTemplate? SelectedTemplate { get; set; }

    /// <summary>Gets whether settings have been loaded successfully and catalog actions are available.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseTemplate))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand), nameof(EditCommand), nameof(CloneCommand), nameof(DeleteCommand))]
    public partial bool IsCatalogAvailable { get; private set; }

    /// <summary>Gets whether an explicit unsaved draft is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDraftReadOnly), nameof(CanChooseTemplate), nameof(HasUnsavedChanges))]
    [NotifyCanExecuteChangedFor(nameof(AddCommand), nameof(EditCommand), nameof(CloneCommand), nameof(DeleteCommand),
        nameof(SaveCommand), nameof(CancelCommand), nameof(ReloadCommand))]
    public partial bool HasDraft { get; private set; }

    /// <summary>Gets or sets the draft name, trimmed only when saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnsavedChanges))]
    public partial string NameText { get; set; } = "";

    /// <summary>Gets or sets the exact draft output template.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnsavedChanges))]
    public partial string TemplateText { get; set; } = "";

    /// <summary>Gets Serilog's sample output, cleared when the layout cannot be read.</summary>
    [ObservableProperty]
    public partial string SampleOutput { get; private set; } = "";

    /// <summary>Gets draft validation feedback; invalid drafts cannot be saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string ValidationMessage { get; private set; } = "";

    /// <summary>Gets an operation error; failed saves retain both draft fields and the original definition.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    /// <summary>Gets whether the displayed fields are inspecting a saved definition rather than editing a draft.</summary>
    public bool IsDraftReadOnly => !HasDraft;

    /// <summary>Gets whether the catalog list may change selection without losing a draft.</summary>
    public bool CanChooseTemplate => IsCatalogAvailable && !HasDraft;

    /// <summary>Gets whether closing the editor would discard an unsaved new definition or changed fields.</summary>
    public bool HasUnsavedChanges => HasDraft && (_original is null
        || NameText != _original.Name || TemplateText != _original.Template);

    private bool CanManage => IsCatalogAvailable && !HasDraft;
    private bool CanModifySelected => CanManage && SelectedTemplate is not null;
    private bool CanSave => HasDraft && ValidationMessage.Length == 0;
    private bool CanFinishDraft => HasDraft;
    private bool CanReload => !HasDraft;

    [RelayCommand(CanExecute = nameof(CanReload))]
    private void Reload()
    {
        if (!CanReload)
        {
            return;
        }
        TryOperation(() => ApplyCatalog(_store.LoadOrCreate(), SelectedTemplate?.Name));
    }

    [RelayCommand(CanExecute = nameof(CanManage))]
    private void Add()
    {
        if (CanManage)
        {
            BeginDraft(new("", ViewerSettings.Defaults.Templates[1].Template), null);
        }
    }

    [RelayCommand(CanExecute = nameof(CanModifySelected))]
    private void Edit()
    {
        if (CanModifySelected)
        {
            BeginDraft(SelectedTemplate!, SelectedTemplate);
        }
    }

    [RelayCommand(CanExecute = nameof(CanModifySelected))]
    private void Clone()
    {
        if (CanModifySelected)
        {
            TryOperation(() => BeginDraft(_store.CreateClone(SelectedTemplate!.Name), null));
        }
    }

    [RelayCommand(CanExecute = nameof(CanModifySelected))]
    private void Delete()
    {
        if (CanModifySelected)
        {
            TryOperation(() => ApplyCatalog(_store.DeleteTemplate(SelectedTemplate!), null));
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (!CanSave)
        {
            return;
        }
        TryOperation(() =>
        {
            var replacement = new LogTemplate(NameText.Trim(), TemplateText);
            ViewerSettings saved = _original is null ? _store.AddTemplate(replacement)
                : _store.UpdateTemplate(_original, replacement);
            _original = null;
            HasDraft = false;
            ApplyCatalog(saved, replacement.Name);
        });
    }

    [RelayCommand(CanExecute = nameof(CanFinishDraft))]
    private void Cancel()
    {
        if (!HasDraft)
        {
            return;
        }
        _original = null;
        HasDraft = false;
        ErrorMessage = "";
        DisplaySelection();
    }

    partial void OnSelectedTemplateChanged(LogTemplate? value)
    {
        if (!HasDraft)
        {
            DisplaySelection();
        }
    }

    partial void OnNameTextChanged(string value) => DraftChanged();
    partial void OnTemplateTextChanged(string value) => DraftChanged();

    private void BeginDraft(LogTemplate draft, LogTemplate? original)
    {
        _original = original;
        NameText = draft.Name;
        TemplateText = draft.Template;
        HasDraft = true;
        DraftChanged();
    }

    private void DraftChanged()
    {
        if (!HasDraft)
        {
            return;
        }
        ErrorMessage = "";
        UpdatePreview();
        if (ValidationMessage.Length == 0)
        {
            string name = NameText.Trim();
            if (name.Length == 0)
            {
                ValidationMessage = "Enter a template name.";
            }
            else if (Templates.Any(item => item != _original && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                ValidationMessage = "A template with that name already exists.";
            }
        }
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void UpdatePreview()
    {
        try
        {
            SampleOutput = TemplatePreview.Render(CompiledLogTemplate.Compile(new(NameText, TemplateText)));
            ValidationMessage = "";
        }
        catch (InvalidDataException exception)
        {
            SampleOutput = "";
            ValidationMessage = exception.Message;
        }
    }

    private void DisplaySelection()
    {
        NameText = SelectedTemplate?.Name ?? "";
        TemplateText = SelectedTemplate?.Template ?? "";
        if (SelectedTemplate is null)
        {
            SampleOutput = "";
            ValidationMessage = "";
        }
        else
        {
            UpdatePreview();
        }
    }

    private void ApplyCatalog(ViewerSettings settings, string? selectedName)
    {
        Templates = settings.Templates;
        IsCatalogAvailable = true;
        SelectedTemplate = Templates.FirstOrDefault(item => string.Equals(item.Name, selectedName, StringComparison.OrdinalIgnoreCase))
            ?? Templates.FirstOrDefault();
        DisplaySelection();
    }

    private void TryOperation(Action operation)
    {
        ErrorMessage = "";
        try
        {
            operation();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            ErrorMessage = exception.Message;
        }
    }
}
