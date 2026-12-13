using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JsonEditor.Core;
using System.ComponentModel;
using System.IO;
using System.Text.Json.Nodes;

namespace JsonEditor.Desktop;

public enum EditorViewMode { Tree, Source, Split }

public partial class MainWindowViewModel : ObservableObject
{
    private readonly IJsonFileService files;
    private readonly IFileDialogs dialogs;
    private readonly IEditingDialogs editingDialogs;
    private readonly IClipboardService clipboard;
    private readonly ISettingsService? settingsService;
    private JsonDocumentState? document;
    private bool isBusy;
    private string sourceBuffer = string.Empty;
    private string sourceBufferBaseline = string.Empty;

    public string SourceBuffer
    {
        get => sourceBuffer;
        set
        {
            if (SetProperty(ref sourceBuffer, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(HasUnsynchronizedSource));
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(SourceOutOfDate));
                OnPropertyChanged(nameof(CanEditSource));
                ClearValidationNotice();
                RefreshEditingCommands();
                if (!updatingSourceBuffer && document is not null) { NoteSourceInput(); ScheduleSourceValidation(); }
            }
        }
    }
    public bool HasUnsynchronizedSource => sourceBuffer != sourceBufferBaseline;
    public bool SourceOutOfDate => document?.Validation.Status == JsonValidationStatus.Valid && document.SourceText != sourceBufferBaseline && !HasUnsynchronizedSource;
    public bool CanEditSource => HasDocument && !SourceOutOfDate && !isBusy;
    [ObservableProperty]
    private bool wordWrap;

    public MainWindowViewModel() : this(new JsonFileService(new JsonValidationService()), new WindowsFileDialogs(), new WindowsEditingDialogs(), settingsService: new JsonSettingsService()) { }
    public MainWindowViewModel(IJsonFileService files, IFileDialogs dialogs, IEditingDialogs? editingDialogs = null, IJsonValidationService? validationService = null, IClipboardService? clipboard = null, ISettingsService? settingsService = null)
    {
        this.files = files ?? throw new ArgumentNullException(nameof(files));
        this.dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        this.editingDialogs = editingDialogs ?? new WindowsEditingDialogs();
        this.validationService = validationService ?? new JsonValidationService();
        this.clipboard = clipboard ?? new WindowsClipboardService();
        this.settingsService = settingsService;
    }

    public event EventHandler? ExitRequested;
    public JsonDocumentState? Document => document;
    public string Title => document is null ? "JsonEditor" : $"{(document.OriginalFilePath is null ? "Untitled" : Path.GetFileName(document.OriginalFilePath))}{(document.IsModified || HasUnsynchronizedSource ? "*" : "")} - JsonEditor";
    public string Status => isBusy ? "Working…" : validationNotice ?? "Ready";
    public string DocumentStatus => document is null ? "No document loaded" : document.OriginalFilePath ?? "Untitled document";
    public bool HasDocument => document is not null;

    private bool CanAct() => !isBusy;
    private bool CanSave() => !isBusy && document is not null;
    private void SetBusy(bool value)
    {
        isBusy = value;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(CanEditSource));
        NewCommand.NotifyCanExecuteChanged(); OpenCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged(); SaveAsCommand.NotifyCanExecuteChanged();
        CloseCommand.NotifyCanExecuteChanged(); ExitCommand.NotifyCanExecuteChanged();
        ValidateCommand.NotifyCanExecuteChanged();
        OpenRecentCommand.NotifyCanExecuteChanged();
        RefreshEditingCommands();
        RefreshHistoryCommands();
    }

    private void SetDocument(JsonDocumentState? value)
    {
        CancelSourceValidation();
        if (document is not null) document.PropertyChanged -= DocumentChanged;
        document = value;
        if (document is not null) document.PropertyChanged += DocumentChanged;
        ResetHistory();
        sourceBufferBaseline = document?.SourceText ?? string.Empty;
        updatingSourceBuffer = true;
        try { SourceBuffer = sourceBufferBaseline; }
        finally { updatingSourceBuffer = false; }
        OnPropertyChanged(nameof(HasUnsynchronizedSource));
        OnPropertyChanged(nameof(Document)); OnPropertyChanged(nameof(HasDocument));
        ResetTree();
        ScheduleSearch();
        ClearValidationNotice();
        RefreshDocument();
        if (value is not null) WorkspaceFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private void DocumentChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(JsonDocumentState.Root) or nameof(JsonDocumentState.SourceText)) documentRevision++;
        if (args.PropertyName == nameof(JsonDocumentState.Root))
        {
            if (!IsSourceValidationPending && !HasUnsynchronizedSource && document?.Validation.Status == JsonValidationStatus.Valid)
                UpdateSourceFromDocument();
            RefreshTree();
        }
        if (args.PropertyName is nameof(JsonDocumentState.Root) or nameof(JsonDocumentState.Validation)) ScheduleSearch();
        RefreshDocument();
    }
    private void RefreshDocument()
    {
        OnPropertyChanged(nameof(Title)); OnPropertyChanged(nameof(DocumentStatus));
        OnPropertyChanged(nameof(SourceOutOfDate)); OnPropertyChanged(nameof(CanEditSource));
        OnPropertyChanged(nameof(ValidationError));
        RefreshEditingCommands();
        SaveCommand.NotifyCanExecuteChanged(); SaveAsCommand.NotifyCanExecuteChanged(); CloseCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task NewAsync()
    {
        SetBusy(true);
        try
        {
            if (!await ConfirmDiscardAsync()) return;
            var state = new JsonDocumentState();
            state.SetValidDocument(new JsonObject(), "{}", isModified: true);
            SetDocument(state);
        }
        catch (Exception) { dialogs.ShowError("A new document could not be created. Review the current document and try again."); }
        finally { SetBusy(false); }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task OpenAsync()
    {
        SetBusy(true);
        try
        {
            var path = dialogs.OpenFile();
            if (path is not null) await OpenPathCoreAsync(path);
        }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Open(exception)); }
        finally { SetBusy(false); }
    }

    public async Task OpenDroppedFileAsync(string path)
    {
        if (isBusy) return;
        SetBusy(true);
        try
        {
            if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            {
                dialogs.ShowError("Drop a JSON file (.json).");
                return;
            }
            await OpenPathCoreAsync(path);
        }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Open(exception)); }
        finally { SetBusy(false); }
    }

    /// <summary>Opens one file supplied on the command line after the window is ready.</summary>
    public async Task OpenStartupArgumentsAsync(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Count == 0) return;
        if (arguments.Count != 1)
        {
            dialogs.ShowError("Provide one JSON file to open.");
            return;
        }
        if (isBusy) return;
        SetBusy(true);
        try { await OpenPathCoreAsync(arguments[0]); }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Open(exception)); }
        finally { SetBusy(false); }
    }

    private async Task OpenPathCoreAsync(string path)
    {
        if (!await ConfirmDiscardAsync()) return;
        var loaded = await files.LoadAsync(path);
        SetDocument(loaded);
        AddRecentFile(path);
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        SetBusy(true);
        try { await SaveCoreAsync(false); }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Save(exception)); }
        finally { SetBusy(false); }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsAsync()
    {
        SetBusy(true);
        try { await SaveCoreAsync(true); }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Save(exception)); }
        finally { SetBusy(false); }
    }

    private async Task<bool> SaveCoreAsync(bool saveAs)
    {
        var state = document;
        if (state is null) return false;
        string? destination = null;
        var needDestination = saveAs || state.OriginalFilePath is null;
        while (true)
        {
            var pending = SourceSynchronizationTask;
            await pending;
            if (!ReferenceEquals(document, state)) throw new InvalidOperationException("The document changed while saving.");
            if (!ReferenceEquals(pending, SourceSynchronizationTask) || IsSourceValidationPending) continue;
            if (state.Validation.Status == JsonValidationStatus.Invalid) throw new JsonFileValidationException(state.Validation);
            if (HasUnsynchronizedSource || state.Validation.Status != JsonValidationStatus.Valid)
                throw new InvalidOperationException("Correct the JSON validation errors before saving.");
            if (needDestination)
            {
                destination ??= dialogs.SaveFile(state.OriginalFilePath);
                if (destination is null) return false;
            }
            var savedSource = state.SourceText;
            if (needDestination) await files.SaveAsAsync(state, destination!);
            else await files.SaveAsync(state);
            needDestination = false;
            if (!ReferenceEquals(document, state)) throw new InvalidOperationException("The document changed while saving.");
            if (state.SourceText == savedSource && !state.IsModified && !HasUnsynchronizedSource && !IsSourceValidationPending)
            {
                EndSourceHistoryGroup();
                return true;
            }
        }
    }

    private async Task<bool> ConfirmDiscardAsync()
    {
        if (document is null || (!document.IsModified && !HasUnsynchronizedSource)) return true;
        var choice = dialogs.ConfirmUnsavedChanges();
        if (choice == UnsavedChoice.Discard) return true;
        if (choice != UnsavedChoice.Save) return false;
        try { return await SaveCoreAsync(false); }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Save(exception)); return false; }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task CloseAsync()
    {
        SetBusy(true);
        try { if (await ConfirmDiscardAsync()) SetDocument(null); }
        catch (Exception) { dialogs.ShowError("The document could not be closed. It remains open."); }
        finally { SetBusy(false); }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Exit() => ExitRequested?.Invoke(this, EventArgs.Empty);

    public async Task<bool> CanCloseWindowAsync()
    {
        if (isBusy) return false;
        SetBusy(true);
        try { return await ConfirmDiscardAsync(); }
        catch (Exception) { dialogs.ShowError("The document could not be closed. It remains open."); return false; }
        finally { SetBusy(false); }
    }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTreeVisible))]
    [NotifyPropertyChangedFor(nameof(IsSourceVisible))]
    [NotifyPropertyChangedFor(nameof(IsSplitView))]
    [NotifyPropertyChangedFor(nameof(IsTreeView))]
    [NotifyPropertyChangedFor(nameof(IsSourceView))]
    private EditorViewMode viewMode = EditorViewMode.Split;

    public bool IsTreeVisible => ViewMode is EditorViewMode.Tree or EditorViewMode.Split;
    public bool IsSourceVisible => ViewMode is EditorViewMode.Source or EditorViewMode.Split;
    public bool IsSplitView => ViewMode == EditorViewMode.Split;
    public bool IsTreeView => ViewMode == EditorViewMode.Tree;
    public bool IsSourceView => ViewMode == EditorViewMode.Source;

    [RelayCommand]
    private void SetViewMode(EditorViewMode mode)
    {
        if (ViewMode == mode)
        {
            // Clicking an already checked menu item must leave it checked.
            OnPropertyChanged(nameof(IsTreeView));
            OnPropertyChanged(nameof(IsSourceView));
            OnPropertyChanged(nameof(IsSplitView));
            return;
        }
        ViewMode = mode;
    }
}
