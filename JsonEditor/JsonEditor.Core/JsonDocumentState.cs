using System.Text.Json.Nodes;
using System.Text.Json;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace JsonEditor.Core;

/// <summary>Tracks the source and mutable model without performing parsing or I/O.</summary>
public sealed class JsonDocumentState : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private string? originalFilePath;
    private string? savedSource;
    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    // JSON null is a null reference in JsonNode, so presence is tracked separately.
    public bool HasDocument { get; private set; }
    public JsonNode? Root { get; private set; }
    public string? OriginalFilePath { get => originalFilePath; set { if (originalFilePath != value) { originalFilePath = value; Notify(); } } }
    public string SourceText { get; private set; } = string.Empty;
    public bool IsModified { get; private set; }
    public JsonValidationResult Validation { get; private set; } = JsonValidationResult.NotValidated;
    public bool HasLastValidDocument { get; private set; }
    public JsonNode? LastValidDocument { get; private set; }
    internal string? FileBaselinePath { get; private set; }
    internal byte[]? FileBaselineHash { get; private set; }

    internal void RecordFileBaseline(string path, byte[] hash, string savedSource)
    {
        OriginalFilePath = path;
        FileBaselinePath = Path.GetFullPath(path);
        FileBaselineHash = hash;
        this.savedSource = savedSource;
        if (SourceText == savedSource) IsModified = false;
        Notify(nameof(IsModified));
    }

    /// <summary>Records a validated model and captures an independent snapshot.</summary>
    public void SetValidDocument(JsonNode? root, string sourceText, bool isModified = false)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        var lastValid = root?.DeepClone();
        Root = root;
        HasDocument = true;
        SourceText = sourceText;
        IsModified = savedSource is null ? isModified : sourceText != savedSource;
        Validation = JsonValidationResult.Valid;
        LastValidDocument = lastValid;
        HasLastValidDocument = true;
        Notify(nameof(HasDocument));
        Notify(nameof(Root));
        Notify(nameof(SourceText));
        Notify(nameof(IsModified));
        Notify(nameof(Validation));
        Notify(nameof(LastValidDocument));
        Notify(nameof(HasLastValidDocument));
    }

    /// <summary>Records invalid source while retaining any previously valid model.</summary>
    public void SetInvalidSource(string sourceText, JsonValidationResult validation, bool isModified = true)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        ArgumentNullException.ThrowIfNull(validation);
        if (validation.Status != JsonValidationStatus.Invalid)
            throw new ArgumentException("Validation status must be invalid.", nameof(validation));

        SourceText = sourceText;
        IsModified = isModified;
        Validation = validation;
        Notify(nameof(SourceText));
        Notify(nameof(IsModified));
        Notify(nameof(Validation));
    }

    internal JsonDocumentSnapshot CaptureSnapshot() => new(
        HasDocument, Root?.ToJsonString(), SourceText, IsModified, Validation,
        HasLastValidDocument, LastValidDocument?.ToJsonString());

    internal void RestoreSnapshot(JsonDocumentSnapshot snapshot)
    {
        var options = new JsonDocumentOptions { MaxDepth = JsonValidationService.MaximumNestingDepth };
        var root = snapshot.RootJson is null ? null : JsonNode.Parse(snapshot.RootJson, documentOptions: options);
        var lastValid = snapshot.LastValidJson is null ? null : JsonNode.Parse(snapshot.LastValidJson, documentOptions: options);
        Root = root;
        HasDocument = snapshot.HasDocument;
        SourceText = snapshot.SourceText;
        Validation = snapshot.Validation;
        HasLastValidDocument = snapshot.HasLastValidDocument;
        LastValidDocument = lastValid;
        IsModified = savedSource is null ? snapshot.IsModified : SourceText != savedSource;
        Notify(nameof(HasDocument)); Notify(nameof(Root)); Notify(nameof(SourceText));
        Notify(nameof(IsModified)); Notify(nameof(Validation)); Notify(nameof(LastValidDocument)); Notify(nameof(HasLastValidDocument));
    }
}
