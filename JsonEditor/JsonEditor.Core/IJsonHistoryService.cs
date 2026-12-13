namespace JsonEditor.Core;

/// <summary>Tracks bounded snapshots for one document.</summary>
public interface IJsonHistoryService
{
    bool CanUndo { get; }
    bool CanRedo { get; }

    /// <summary>Starts a new history with an initial snapshot.</summary>
    void Reset(JsonDocumentState document);

    /// <summary>Records a new current snapshot, discarding any redo history.</summary>
    void Record(JsonDocumentState document, bool coalesceWithPrevious = false);

    /// <summary>Moves to and returns the previous snapshot. Requires CanUndo.</summary>
    void Undo(JsonDocumentState document);

    /// <summary>Moves to and returns the next snapshot. Requires CanRedo.</summary>
    void Redo(JsonDocumentState document);
}
