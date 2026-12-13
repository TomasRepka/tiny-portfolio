using JsonEditor.Core;
using JsonEditor.Desktop;
using System.IO;

namespace JsonEditor.Desktop.Tests;

public class MainWindowViewModelTests
{
    [Fact]
    public async Task NewSaveAndCloseUpdateTitleAndState()
    {
        var files = new FakeFiles();
        var dialogs = new FakeDialogs { SavePath = @"C:\temp\new.json" };
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.NewCommand.ExecuteAsync(null);
        Assert.Equal("Untitled* - JsonEditor", vm.Title);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("new.json - JsonEditor", vm.Title);
        Assert.Equal(dialogs.SavePath, files.SavedPath);
        await vm.CloseCommand.ExecuteAsync(null);
        Assert.Null(vm.Document);
        Assert.Equal("JsonEditor", vm.Title);
    }

    [Fact]
    public async Task CancelledReplacementAndFailedOpenKeepCurrentDocument()
    {
        var dialogs = new FakeDialogs { OpenPath = @"C:\temp\bad.json", Choice = UnsavedChoice.Cancel };
        var files = new FakeFiles { FailLoad = true };
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.NewCommand.ExecuteAsync(null);
        var original = vm.Document;
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Same(original, vm.Document);
        Assert.Equal(0, files.LoadCount);
        dialogs.Choice = UnsavedChoice.Discard;
        await vm.OpenCommand.ExecuteAsync(null);
        Assert.Same(original, vm.Document);
        Assert.NotNull(dialogs.Error);
    }

    [Fact]
    public async Task SaveErrorOrCancelledSavePreventsClosing()
    {
        var files = new FakeFiles { FailSave = true };
        var dialogs = new FakeDialogs { SavePath = @"C:\temp\new.json", Choice = UnsavedChoice.Save };
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.NewCommand.ExecuteAsync(null);
        Assert.False(await vm.CanCloseWindowAsync());
        Assert.NotNull(dialogs.Error);
        Assert.True(vm.Document!.IsModified);
        dialogs.SavePath = null;
        Assert.False(await vm.CanCloseWindowAsync());
        Assert.Equal("Untitled* - JsonEditor", vm.Title);
    }

    [Fact]
    public async Task DropOpensJsonAndRejectsOtherFiles()
    {
        var files = new FakeFiles();
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.JSON");
        Assert.Equal("file.JSON - JsonEditor", vm.Title);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.txt");
        Assert.NotNull(dialogs.Error);
        Assert.Equal(1, files.LoadCount);
    }

    [Fact]
    public async Task StartupArgumentOpensOneFileIncludingSpaces()
    {
        var files = new FakeFiles { Source = "{\"opened\":true}" };
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(files, dialogs);
        const string path = @"C:\folder with spaces\document.json";
        await vm.OpenStartupArgumentsAsync(new[] { path });
        Assert.Equal(path, vm.Document!.OriginalFilePath);
        Assert.Equal("{\"opened\":true}", vm.SourceBuffer);
        Assert.Equal("document.json - JsonEditor", vm.Title);
        Assert.Equal(1, files.LoadCount);
        Assert.Null(dialogs.Error);
    }

    [Fact]
    public async Task StartupRejectsMultipleArgumentsAndReportsOpenFailures()
    {
        var files = new FakeFiles { FailLoad = true };
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.OpenStartupArgumentsAsync(Array.Empty<string>());
        Assert.Null(vm.Document);
        await vm.OpenStartupArgumentsAsync(new[] { "one.json", "two.json" });
        Assert.Equal("Provide one JSON file to open.", dialogs.Error);
        Assert.Equal(0, files.LoadCount);
        await vm.OpenStartupArgumentsAsync(new[] { @"C:\missing.json" });
        Assert.Null(vm.Document);
        Assert.Equal(1, files.LoadCount);
        Assert.Contains("could not", dialogs.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TitleTracksSubsequentDocumentModificationsAndExitCommand()
    {
        var vm = new MainWindowViewModel(new FakeFiles(), new FakeDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.Document!.SetInvalidSource("{", new(JsonValidationStatus.Invalid));
        Assert.Equal("file.json* - JsonEditor", vm.Title);
        var requested = false;
        vm.ExitRequested += (_, _) => requested = true;
        vm.ExitCommand.Execute(null);
        Assert.True(requested);
    }

    [Fact]
    public async Task TreeShowsTypesAndRestoresSelectionAndExpansionAfterEditing()
    {
        var files = new FakeFiles { Source = "{\"a/b\":{\"nested\":[1,true,null,\"text\"]},\"other\":1}" };
        var vm = new MainWindowViewModel(files, new FakeDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        var root = Assert.Single(vm.TreeRoots);
        var a = root.Children[0];
        var array = a.Children[0];
        a.IsExpanded = true;
        array.IsExpanded = true;
        vm.SelectTreeItem(array.Children[2]);
        Assert.Equal(new[] { "Number", "Boolean", "Null", "String" }, array.Children.Select(n => n.TypeLabel));

        var edited = System.Text.Json.Nodes.JsonNode.Parse("{\"a/b\":{\"nested\":[1,true,null,\"changed\"]},\"other\":2}");
        vm.Document!.SetValidDocument(edited, edited!.ToJsonString(), true);

        var newRoot = Assert.Single(vm.TreeRoots);
        Assert.True(newRoot.IsExpanded);
        Assert.True(newRoot.Children[0].IsExpanded);
        Assert.True(newRoot.Children[0].Children[0].IsExpanded);
        Assert.Equal("/a~1b/nested/2", vm.SelectedTreeItem!.Node.JsonPointer);
        Assert.True(vm.SelectedTreeItem.IsSelected);
    }

    [Fact]
    public async Task ExpandAndCollapseAllCoverNestedContainersAndRemoveMissingSelection()
    {
        var files = new FakeFiles { Source = "{\"a\":[{\"b\":null}]}" };
        var vm = new MainWindowViewModel(files, new FakeDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.ExpandAllCommand.Execute(null);
        var root = vm.TreeRoots[0];
        var array = root.Children[0];
        var inner = array.Children[0];
        Assert.True(root.IsExpanded);
        Assert.True(array.IsExpanded);
        Assert.True(inner.IsExpanded);
        vm.SelectTreeItem(inner.Children[0]);
        vm.CollapseAllCommand.Execute(null);
        Assert.False(root.IsExpanded);
        Assert.False(array.IsExpanded);
        Assert.False(inner.IsExpanded);
        var replacement = System.Text.Json.Nodes.JsonNode.Parse("{\"a\":[]}");
        vm.Document!.SetValidDocument(replacement, "{\"a\":[]}", true);
        Assert.Null(vm.SelectedTreeItem);
        Assert.False(vm.TreeRoots[0].IsExpanded);
    }

    [Fact]
    public async Task TreeDisplaysNullRootAndClearsWhenDocumentCloses()
    {
        var vm = new MainWindowViewModel(new FakeFiles { Source = "null" }, new FakeDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        Assert.Equal("Null", Assert.Single(vm.TreeRoots).TypeLabel);
        await vm.CloseCommand.ExecuteAsync(null);
        Assert.Empty(vm.TreeRoots);
    }

    [Fact]
    public async Task UnsynchronizedSourceCannotBeLostThroughSaveOrClose()
    {
        var files = new FakeFiles { Source = "{\"a\":1}" };
        var dialogs = new FakeDialogs { Choice = UnsavedChoice.Save };
        var vm = new MainWindowViewModel(files, dialogs);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        Assert.Equal("{\"a\":1}", vm.SourceBuffer);
        vm.SourceBuffer = "{\"a\":";
        Assert.Equal("file.json* - JsonEditor", vm.Title);
        Assert.Equal("{\"a\":1}", vm.Document!.SourceText);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Null(files.SavedPath);
        Assert.Contains("malformed", dialogs.Error!);
        Assert.False(await vm.CanCloseWindowAsync());
        Assert.Equal("{\"a\":", vm.SourceBuffer);
        dialogs.Choice = UnsavedChoice.Discard;
        Assert.True(await vm.CanCloseWindowAsync());
    }

    [Fact]
    public async Task PropertyEditorAppliesTypedValuesAndRejectsInvalidInput()
    {
        var files = new FakeFiles { Source = "{\"n\":1,\"flag\":true}" };
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(files, dialogs, new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SelectTreeItem(vm.TreeRoots[0].Children[0]);
        Assert.Equal("n", vm.SelectedName);
        Assert.Equal("$[\"n\"]", vm.SelectedPath);
        Assert.Equal("Number", vm.SelectedType);
        Assert.True(vm.ApplyValueCommand.CanExecute(null));
        vm.EditorValue = "not a number";
        vm.ApplyValueCommand.Execute(null);
        Assert.NotNull(dialogs.Error);
        Assert.Equal("{\"n\":1,\"flag\":true}", vm.Document!.SourceText);
        vm.EditorValue = "123456789012345678901234567890.123456789";
        vm.ApplyValueCommand.Execute(null);
        Assert.Contains("123456789012345678901234567890.123456789", vm.Document.SourceText);
        Assert.True(vm.Document.IsModified);
        Assert.False(vm.SourceOutOfDate);
        Assert.True(vm.CanEditSource);
        Assert.Equal(vm.Document.SourceText, vm.SourceBuffer);
        Assert.Equal("Number", vm.SelectedType);
    }

    [Fact]
    public async Task ContextCommandsRespectSelectionAndDestructiveConfirmation()
    {
        var files = new FakeFiles { Source = "{\"a\":[1,2],\"o\":{\"x\":1}}" };
        var editing = new FakeEditingDialogs { Confirmed = false };
        var vm = new MainWindowViewModel(files, new FakeDialogs(), editing);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SelectTreeItem(vm.TreeRoots[0].Children[0].Children[0]);
        Assert.False(vm.MoveItemUpCommand.CanExecute(null));
        Assert.True(vm.MoveItemDownCommand.CanExecute(null));
        vm.DeleteItemCommand.Execute(null);
        Assert.Equal("{\"a\":[1,2],\"o\":{\"x\":1}}", vm.Document!.SourceText);
        editing.Confirmed = true;
        vm.MoveItemDownCommand.Execute(null);
        Assert.Equal("{\"a\":[2,1],\"o\":{\"x\":1}}", vm.Document.SourceText);
        vm.SelectTreeItem(vm.TreeRoots[0].Children[1]);
        editing.Confirmed = false;
        vm.ConvertNodeCommand.Execute(JsonNodeType.Null);
        Assert.Contains("\"o\":{\"x\":1}", vm.Document.SourceText);
        editing.Confirmed = true;
        vm.ConvertNodeCommand.Execute(JsonNodeType.Null);
        Assert.Contains("\"o\":null", vm.Document.SourceText);
    }

    [Fact]
    public async Task UnsynchronizedSourceDisablesStructuredEditing()
    {
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{\"a\":1}" }, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SelectTreeItem(vm.TreeRoots[0].Children[0]);
        Assert.True(vm.ApplyValueCommand.CanExecute(null));
        Assert.False(vm.ConvertNodeCommand.CanExecute(JsonNodeType.Boolean));
        vm.SourceBuffer = "{\"a\":2}";
        Assert.False(vm.ApplyValueCommand.CanExecute(null));
        Assert.False(vm.DeletePropertyCommand.CanExecute(null));
    }

    [Fact]
    public async Task SourceSynchronizationRetainsLastValidTreeUntilRecovery()
    {
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{\"a\":1}" }, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        var tree = vm.TreeRoots[0];
        vm.SelectTreeItem(tree.Children[0]);
        vm.SourceBuffer = "{\n  \"a\":\n}";
        Assert.True(vm.IsSourceValidationPending);
        Assert.False(vm.ApplyValueCommand.CanExecute(null));
        await vm.SourceSynchronizationTask;
        Assert.Equal(JsonValidationStatus.Invalid, vm.Document!.Validation.Status);
        Assert.Same(tree, vm.TreeRoots[0]);
        Assert.Equal(1, vm.Document.Root!["a"]!.GetValue<int>());
        Assert.Equal(1, vm.Document.LastValidDocument!["a"]!.GetValue<int>());
        Assert.Contains("Line 3, byte 1", vm.ValidationError);
        Assert.False(vm.ApplyValueCommand.CanExecute(null));

        vm.SourceBuffer = "{\"a\":123456789012345678901234567890}";
        await vm.SourceSynchronizationTask;
        Assert.Equal(JsonValidationStatus.Valid, vm.Document.Validation.Status);
        Assert.Equal("123456789012345678901234567890", vm.Document.Root!["a"]!.ToJsonString());
        Assert.Equal("/a", vm.SelectedTreeItem!.Node.JsonPointer);
        Assert.True(vm.ApplyValueCommand.CanExecute(null));
        Assert.True(vm.Document.IsModified);
        Assert.Equal("", vm.ValidationError);
        Assert.False(vm.HasUnsynchronizedSource);
    }

    [Fact]
    public async Task DebouncesRapidChangesAndHandlesNullRoot()
    {
        var validator = new CountingValidator();
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{}" }, new FakeDialogs(), new FakeEditingDialogs(), validator);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SourceBuffer = "[";
        vm.SourceBuffer = "[1]";
        vm.SourceBuffer = "null";
        await vm.SourceSynchronizationTask;
        Assert.Equal(1, validator.Count);
        Assert.True(vm.Document!.HasDocument);
        Assert.Null(vm.Document.Root);
        Assert.True(vm.Document.HasLastValidDocument);
        Assert.Null(vm.Document.LastValidDocument);
        Assert.Equal("Null", Assert.Single(vm.TreeRoots).TypeLabel);
    }

    [Fact]
    public async Task OldValidationCannotOverwriteNewTextOrNewDocument()
    {
        var validator = new BlockingValidator();
        var files = new FakeFiles { Source = "{}" };
        var vm = new MainWindowViewModel(files, new FakeDialogs(), new FakeEditingDialogs(), validator);
        await vm.OpenDroppedFileAsync(@"C:\temp\first.json");
        vm.SourceBuffer = "{\"old\":1}";
        var old = vm.SourceSynchronizationTask;
        try
        {
            await validator.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            vm.SourceBuffer = "{\"new\":2}";
            await vm.SourceSynchronizationTask;
            Assert.Equal("{\"new\":2}", vm.Document!.SourceText);
            validator.Release.Set();
            await old;
            Assert.Equal("{\"new\":2}", vm.Document.SourceText);
        }
        finally { validator.Release.Set(); }

        vm.SourceBuffer = "{\"pending\":3}";
        var pending = vm.SourceSynchronizationTask;
        files.Source = "[9]";
        await vm.OpenDroppedFileAsync(@"C:\temp\second.json");
        await pending;
        Assert.Equal("[9]", vm.Document!.SourceText);
        Assert.Equal("second.json - JsonEditor", vm.Title);
    }

    [Fact]
    public async Task PendingResultCannotOverwriteDocumentChangedInPlace()
    {
        var validator = new BlockingValidator();
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{}" }, new FakeDialogs(), new FakeEditingDialogs(), validator);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SourceBuffer = "{\"old\":1}";
        var pending = vm.SourceSynchronizationTask;
        try
        {
            await validator.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            vm.Document!.SetValidDocument(System.Text.Json.Nodes.JsonNode.Parse("{\"external\":2}"), "{\"external\":2}", true);
            validator.Release.Set();
            await pending;
            Assert.Equal("{\"external\":2}", vm.Document.SourceText);
        }
        finally { validator.Release.Set(); }
    }

    [Fact]
    public async Task SourceAndStructuredEditsSynchronizeAndSaveToFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "JsonEditorSyncTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "document.json");
        try
        {
            await File.WriteAllTextAsync(path, "{\"a\":{\"n\":1},\"other\":true}");
            var validator = new CountingValidator();
            var vm = new MainWindowViewModel(new JsonFileService(new JsonValidationService()), new FakeDialogs(), new FakeEditingDialogs(), validator);
            await vm.OpenDroppedFileAsync(path);
            var root = vm.TreeRoots[0];
            root.Children[0].IsExpanded = true;
            vm.SelectTreeItem(root.Children[0].Children[0]);

            vm.SourceBuffer = "{ \"a\": { \"n\": 123456789012345678901234567890 }, \"other\": true }";
            await vm.SourceSynchronizationTask;
            Assert.Equal("/a/n", vm.SelectedTreeItem!.Node.JsonPointer);
            Assert.True(vm.TreeRoots[0].Children[0].IsExpanded);
            Assert.Equal("123456789012345678901234567890", vm.EditorValue);
            Assert.Equal(1, validator.Count);

            vm.EditorValue = "987654321098765432109876543210";
            vm.ApplyValueCommand.Execute(null);
            Assert.Equal(vm.Document!.SourceText, vm.SourceBuffer);
            Assert.Contains("987654321098765432109876543210", vm.SourceBuffer);
            Assert.False(vm.IsSourceValidationPending);
            Assert.Equal(1, validator.Count);
            Assert.Equal("/a/n", vm.SelectedTreeItem!.Node.JsonPointer);
            Assert.True(vm.TreeRoots[0].Children[0].IsExpanded);
            Assert.True(vm.Document.IsModified);
            await vm.SaveCommand.ExecuteAsync(null);
            Assert.Equal(vm.SourceBuffer, await File.ReadAllTextAsync(path));
            Assert.False(vm.Document.IsModified);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task SaveRetriesWhenDocumentChangesDuringWrite()
    {
        var files = new DelayedFiles();
        var vm = new MainWindowViewModel(files, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        var save = vm.SaveCommand.ExecuteAsync(null);
        await files.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            vm.Document!.SetValidDocument(System.Text.Json.Nodes.JsonNode.Parse("{\"new\":2}"), "{\"new\":2}", true);
            files.Release.TrySetResult();
            await save;
            Assert.Equal(new[] { "{}", "{\"new\":2}" }, files.Writes);
            Assert.Equal("{\"new\":2}", vm.SourceBuffer);
            Assert.False(vm.Document.IsModified);
        }
        finally { files.Release.TrySetResult(); }
    }

    [Fact]
    public async Task UnifiedHistoryTraversesMixedSourceAndStructuredEdits()
    {
        var editing = new FakeEditingDialogs { Confirmed = true };
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{\"a\":1,\"arr\":[]}" }, new FakeDialogs(), editing);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        var states = new List<string> { vm.SourceBuffer };
        vm.SourceBuffer = "{\"a\":2,\"arr\":[]}";
        await vm.SourceSynchronizationTask; states.Add(vm.SourceBuffer);
        vm.SelectTreeItem(vm.TreeRoots[0].Children[0]);
        vm.EditorValue = "3"; vm.ApplyValueCommand.Execute(null); states.Add(vm.SourceBuffer);
        vm.DuplicatePropertyCommand.Execute(null); states.Add(vm.SourceBuffer);
        vm.SelectTreeItem(vm.TreeRoots[0].Children.Last());
        editing.Responses.Enqueue("true");
        vm.AppendItemCommand.Execute(null); states.Add(vm.SourceBuffer);
        vm.SelectTreeItem(vm.TreeRoots[0].Children[0]);
        vm.ConvertNodeCommand.Execute(JsonNodeType.String); states.Add(vm.SourceBuffer);
        vm.FormatCommand.Execute(null); states.Add(vm.SourceBuffer);
        vm.MinifyCommand.Execute(null); states.Add(vm.SourceBuffer);
        Assert.Equal(8, states.Count);
        Assert.NotEqual(states[5], states[6]);
        Assert.Equal(states[5], states[7]);

        for (var i = states.Count - 2; i >= 0; i--)
        {
            Assert.True(vm.UndoCommand.CanExecute(null));
            await vm.UndoCommand.ExecuteAsync(null);
            Assert.Equal(states[i], vm.SourceBuffer);
            Assert.Equal(states[i], vm.Document!.SourceText);
        }
        Assert.False(vm.UndoCommand.CanExecute(null));
        for (var i = 1; i < states.Count; i++)
        {
            Assert.True(vm.RedoCommand.CanExecute(null));
            vm.RedoCommand.Execute(null);
            Assert.Equal(states[i], vm.SourceBuffer);
        }
        Assert.False(vm.RedoCommand.CanExecute(null));
    }

    [Fact]
    public async Task ContinuousTypingCoalescesAndNewEditClearsRedo()
    {
        var vm = new MainWindowViewModel(new FakeFiles { Source = "0" }, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SourceBuffer = "1"; await vm.SourceSynchronizationTask;
        vm.SourceBuffer = "12"; await vm.SourceSynchronizationTask;
        vm.SourceBuffer = "123"; await vm.SourceSynchronizationTask;
        await vm.UndoCommand.ExecuteAsync(null);
        Assert.Equal("0", vm.SourceBuffer);
        Assert.True(vm.RedoCommand.CanExecute(null));
        vm.SourceBuffer = "4"; await vm.SourceSynchronizationTask;
        Assert.False(vm.RedoCommand.CanExecute(null));
        await vm.UndoCommand.ExecuteAsync(null);
        Assert.Equal("0", vm.SourceBuffer);
    }

    [Fact]
    public async Task UndoDuringPendingValidationRestoresPreviousRevisionAndRedoRestoresEdit()
    {
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{}" }, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SourceBuffer = "[1]";
        Assert.True(vm.IsSourceValidationPending);
        Assert.True(vm.UndoCommand.CanExecute(null));
        await vm.UndoCommand.ExecuteAsync(null);
        Assert.Equal("{}", vm.SourceBuffer);
        Assert.Equal("{}", vm.Document!.SourceText);
        Assert.False(vm.IsSourceValidationPending);
        Assert.True(vm.RedoCommand.CanExecute(null));
        vm.RedoCommand.Execute(null);
        Assert.Equal("[1]", vm.SourceBuffer);
        Assert.Equal("[1]", vm.Document.SourceText);
        Assert.Equal(JsonValidationStatus.Valid, vm.Document.Validation.Status);
    }

    [Fact]
    public async Task UndoAndRedoCompareModifiedStateToMostRecentSave()
    {
        var directory = Path.Combine(Path.GetTempPath(), "JsonEditorHistoryTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "document.json");
        try
        {
            await File.WriteAllTextAsync(path, "1");
            var vm = new MainWindowViewModel(new JsonFileService(new JsonValidationService()), new FakeDialogs(), new FakeEditingDialogs());
            await vm.OpenDroppedFileAsync(path);
            vm.SourceBuffer = "2";
            await vm.SourceSynchronizationTask;
            await vm.SaveCommand.ExecuteAsync(null);
            Assert.False(vm.Document!.IsModified);
            await vm.UndoCommand.ExecuteAsync(null);
            Assert.Equal("1", vm.SourceBuffer);
            Assert.True(vm.Document.IsModified);
            vm.RedoCommand.Execute(null);
            Assert.Equal("2", vm.SourceBuffer);
            Assert.False(vm.Document.IsModified);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData("new", UnsavedChoice.Save)]
    [InlineData("new", UnsavedChoice.Discard)]
    [InlineData("new", UnsavedChoice.Cancel)]
    [InlineData("open", UnsavedChoice.Save)]
    [InlineData("open", UnsavedChoice.Discard)]
    [InlineData("open", UnsavedChoice.Cancel)]
    [InlineData("drop", UnsavedChoice.Save)]
    [InlineData("drop", UnsavedChoice.Discard)]
    [InlineData("drop", UnsavedChoice.Cancel)]
    [InlineData("close", UnsavedChoice.Save)]
    [InlineData("close", UnsavedChoice.Discard)]
    [InlineData("close", UnsavedChoice.Cancel)]
    [InlineData("exit", UnsavedChoice.Save)]
    [InlineData("exit", UnsavedChoice.Discard)]
    [InlineData("exit", UnsavedChoice.Cancel)]
    public async Task LifecycleTransitionsHonorUnsavedChoice(string transition, UnsavedChoice choice)
    {
        var files = new FakeFiles();
        var dialogs = new FakeDialogs { Choice = choice, OpenPath = @"C:\temp\next.json" };
        var vm = new MainWindowViewModel(files, dialogs, new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\old.json");
        var original = vm.Document!;
        original.SetValidDocument(System.Text.Json.Nodes.JsonNode.Parse("[1]"), "[1]", true);

        var allowed = await PerformTransition(vm, transition);

        Assert.Equal(choice != UnsavedChoice.Cancel, allowed);
        if (choice == UnsavedChoice.Cancel || transition == "exit") Assert.Same(original, vm.Document);
        else if (transition == "close") Assert.Null(vm.Document);
        else Assert.NotSame(original, vm.Document);
        Assert.Equal(choice == UnsavedChoice.Save ? @"C:\temp\old.json" : null, files.SavedPath);
        Assert.Equal(1, dialogs.ConfirmationCount);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("open")]
    [InlineData("drop")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task CleanDocumentTransitionsWithoutPrompt(string transition)
    {
        var dialogs = new FakeDialogs { Choice = UnsavedChoice.Cancel, OpenPath = @"C:\temp\next.json" };
        var vm = new MainWindowViewModel(new FakeFiles(), dialogs, new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\old.json");
        Assert.True(await PerformTransition(vm, transition));
        Assert.Equal(0, dialogs.ConfirmationCount);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("open")]
    [InlineData("drop")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task SaveFailureBlocksEveryLifecycleTransition(string transition)
    {
        var files = new FakeFiles { FailSave = true };
        var dialogs = new FakeDialogs { Choice = UnsavedChoice.Save, OpenPath = @"C:\temp\next.json" };
        var vm = new MainWindowViewModel(files, dialogs, new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\old.json");
        var original = vm.Document!;
        original.SetValidDocument(System.Text.Json.Nodes.JsonNode.Parse("[1]"), "[1]", true);
        Assert.False(await PerformTransition(vm, transition));
        Assert.Same(original, vm.Document);
        Assert.Equal("[1]", vm.Document!.SourceText);
        Assert.True(vm.Document.IsModified);
        Assert.NotNull(dialogs.Error);
        Assert.Equal(1, files.LoadCount);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("open")]
    [InlineData("drop")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task InvalidSourceCannotBeSavedDuringLifecycleTransition(string transition)
    {
        var files = new FakeFiles();
        var dialogs = new FakeDialogs { Choice = UnsavedChoice.Save, OpenPath = @"C:\temp\next.json" };
        var vm = new MainWindowViewModel(files, dialogs, new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\old.json");
        var original = vm.Document;
        vm.SourceBuffer = "{";
        Assert.False(await PerformTransition(vm, transition));
        Assert.Same(original, vm.Document);
        Assert.Equal("{", vm.SourceBuffer);
        Assert.Equal(JsonValidationStatus.Invalid, vm.Document!.Validation.Status);
        Assert.Null(files.SavedPath);
        Assert.NotNull(dialogs.Error);
    }

    [Theory]
    [InlineData("new")]
    [InlineData("open")]
    [InlineData("drop")]
    [InlineData("close")]
    [InlineData("exit")]
    public async Task CancelledSaveAsBlocksEveryLifecycleTransition(string transition)
    {
        var dialogs = new FakeDialogs { Choice = UnsavedChoice.Save, OpenPath = @"C:\temp\next.json", SavePath = null };
        var vm = new MainWindowViewModel(new FakeFiles(), dialogs, new FakeEditingDialogs());
        await vm.NewCommand.ExecuteAsync(null);
        var original = vm.Document;
        Assert.False(await PerformTransition(vm, transition));
        Assert.Same(original, vm.Document);
        Assert.True(vm.Document!.IsModified);
    }

    [Fact]
    public async Task UndoToLoadedRevisionClearsModifiedIndicator()
    {
        var directory = Path.Combine(Path.GetTempPath(), "JsonEditorSavedRevisionTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "document.json");
        try
        {
            await File.WriteAllTextAsync(path, "1");
            var vm = new MainWindowViewModel(new JsonFileService(new JsonValidationService()), new FakeDialogs(), new FakeEditingDialogs());
            await vm.OpenDroppedFileAsync(path);
            vm.SourceBuffer = "2";
            await vm.SourceSynchronizationTask;
            Assert.True(vm.Document!.IsModified);
            await vm.UndoCommand.ExecuteAsync(null);
            Assert.Equal("1", vm.SourceBuffer);
            Assert.False(vm.Document.IsModified);
            Assert.Equal("document.json - JsonEditor", vm.Title);
            Assert.True(await vm.CanCloseWindowAsync());
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static async Task<bool> PerformTransition(MainWindowViewModel vm, string transition)
    {
        var original = vm.Document;
        switch (transition)
        {
            case "new": await vm.NewCommand.ExecuteAsync(null); return !ReferenceEquals(original, vm.Document);
            case "open": await vm.OpenCommand.ExecuteAsync(null); return !ReferenceEquals(original, vm.Document);
            case "drop": await vm.OpenDroppedFileAsync(@"C:\temp\next.json"); return !ReferenceEquals(original, vm.Document);
            case "close": await vm.CloseCommand.ExecuteAsync(null); return vm.Document is null;
            case "exit": return await vm.CanCloseWindowAsync();
            default: throw new ArgumentOutOfRangeException(nameof(transition));
        }
    }

    [Fact]
    public async Task UndoCanRestoreAndRedoInvalidSourceWithLastValidTree()
    {
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{\"x\":1}" }, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SourceBuffer = "{"; await vm.SourceSynchronizationTask;
        Assert.Equal(JsonValidationStatus.Invalid, vm.Document!.Validation.Status);
        await vm.UndoCommand.ExecuteAsync(null);
        Assert.Equal("{\"x\":1}", vm.SourceBuffer);
        Assert.Equal(JsonValidationStatus.Valid, vm.Document.Validation.Status);
        vm.RedoCommand.Execute(null);
        Assert.Equal("{", vm.SourceBuffer);
        Assert.Equal(JsonValidationStatus.Invalid, vm.Document.Validation.Status);
        Assert.Equal(1, vm.Document.Root!["x"]!.GetValue<int>());
    }

    [Fact]
    public async Task SearchNavigationExpandsAncestorsWrapsAndSelectsSource()
    {
        var files = new FakeFiles { Source = "{\"雪\":{\"items\":[\"needle one\",{\"x\":\"needle two\"}]}}" };
        var vm = new MainWindowViewModel(files, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.CollapseAllCommand.Execute(null);
        string? navigated = null;
        (int Offset, int Length)? range = null;
        vm.TreeNavigationRequested += pointer => navigated = pointer;
        vm.SourceNavigationRequested += (offset, length) => range = (offset, length);
        vm.SearchNames = false; vm.SearchPaths = false; vm.SearchQuery = "needle";
        await vm.SearchTask;
        Assert.Equal(2, vm.MatchCount);
        Assert.Equal("1 / 2", vm.MatchCountText);
        Assert.Equal("/雪/items/0", navigated);
        Assert.Equal("\"needle one\"", vm.SourceBuffer.Substring(range!.Value.Offset, range.Value.Length));
        Assert.True(vm.TreeRoots[0].IsExpanded);
        Assert.True(vm.TreeRoots[0].Children[0].IsExpanded);
        Assert.True(vm.TreeRoots[0].Children[0].Children[0].IsExpanded);
        Assert.Equal(navigated, vm.SelectedTreeItem!.Node.JsonPointer);
        vm.NextMatchCommand.Execute(null);
        await vm.SourceNavigationTask;
        Assert.Equal("2 / 2", vm.MatchCountText);
        Assert.Equal("/雪/items/1/x", navigated);
        Assert.Equal("\"needle two\"", vm.SourceBuffer.Substring(range!.Value.Offset, range.Value.Length));
        vm.NextMatchCommand.Execute(null);
        await vm.SourceNavigationTask;
        Assert.Equal("1 / 2", vm.MatchCountText);
        vm.PreviousMatchCommand.Execute(null);
        await vm.SourceNavigationTask;
        Assert.Equal("2 / 2", vm.MatchCountText);
        vm.ClearSearchCommand.Execute(null);
        Assert.Equal("", vm.SearchQuery);
        Assert.Equal("0 / 0", vm.MatchCountText);
        Assert.False(vm.NextMatchCommand.CanExecute(null));
    }

    [Fact]
    public async Task SearchNavigatesToEndOfLargeArrayAndEscapedPointer()
    {
        var source = "{\"a/b\":[" + string.Concat(Enumerable.Repeat("0,", 20_000)) + "\"unique-target\"]}";
        var vm = new MainWindowViewModel(new FakeFiles { Source = source }, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SearchNames = false; vm.SearchPaths = false; vm.SearchQuery = "unique-target";
        await vm.SearchTask;
        Assert.Equal(1, vm.MatchCount);
        Assert.Equal("/a~1b/20000", vm.SelectedTreeItem!.Node.JsonPointer);
        Assert.True(vm.TreeRoots[0].Children[0].IsExpanded);
    }

    [Fact]
    public async Task SearchOptionsAndNewEditsReplaceStaleResults()
    {
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{\"Name\":\"Alpha\",\"other\":\"alphabet\"}" }, new FakeDialogs(), new FakeEditingDialogs());
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SearchNames = false; vm.SearchPaths = false;
        vm.SearchQuery = "old"; var old = vm.SearchTask;
        vm.SearchQuery = "ALPHA"; await vm.SearchTask; await old;
        Assert.Equal(2, vm.MatchCount);
        vm.SearchExact = true; vm.SearchCaseSensitive = true; await vm.SearchTask;
        Assert.Equal(0, vm.MatchCount);
        vm.SearchQuery = "Alpha"; await vm.SearchTask;
        Assert.Equal(1, vm.MatchCount);
        vm.SourceBuffer = "{";
        Assert.Equal(0, vm.MatchCount);
        await vm.SourceSynchronizationTask;
        Assert.Equal(0, vm.MatchCount);
        vm.SourceBuffer = "{\"new\":\"Alpha\"}";
        await vm.SourceSynchronizationTask;
        await vm.SearchTask;
        Assert.Equal(1, vm.MatchCount);
        Assert.Equal("/new", vm.SelectedTreeItem!.Node.JsonPointer);
        vm.CloseSearchCommand.Execute(null);
        Assert.False(vm.IsSearchVisible);
        Assert.Equal(0, vm.MatchCount);
    }

    [Fact]
    public async Task ClipboardCommandsCopySelectedValuesPathsAndSubtreesWithoutChangingDocument()
    {
        var source = "{\"a/b~\":{\"text\":\"雪\\n\",\"number\":123456789012345678901234567890,\"nil\":null}}";
        var clip = new FakeClipboard();
        var vm = new MainWindowViewModel(new FakeFiles { Source = source }, new FakeDialogs(), new FakeEditingDialogs(), clipboard: clip);
        Assert.False(vm.CopyDocumentCommand.CanExecute(null));
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        var originalRoot = vm.Document!.Root;
        var obj = vm.TreeRoots[0].Children[0];
        vm.SelectTreeItem(obj);
        vm.CopyPropertyNameCommand.Execute(null); Assert.Equal("a/b~", clip.Text);
        vm.CopyPathCommand.Execute(null); Assert.Equal(obj.Node.Path, clip.Text);
        vm.CopyPointerCommand.Execute(null); Assert.Equal("/a~1b~0", clip.Text);
        vm.CopySubtreeCommand.Execute(null);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(obj.Node.Value, System.Text.Json.Nodes.JsonNode.Parse(clip.Text!)));
        vm.CopyValueCommand.Execute(null);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(obj.Node.Value, System.Text.Json.Nodes.JsonNode.Parse(clip.Text!)));
        vm.SelectTreeItem(obj.Children[0]);
        vm.CopyValueCommand.Execute(null); Assert.Equal("雪\n", clip.Text);
        vm.CopySubtreeCommand.Execute(null); Assert.Equal("雪\n", System.Text.Json.Nodes.JsonNode.Parse(clip.Text!)!.GetValue<string>());
        vm.SelectTreeItem(obj.Children[1]);
        vm.CopyValueCommand.Execute(null); Assert.Equal("123456789012345678901234567890", clip.Text);
        vm.SelectTreeItem(obj.Children[2]);
        vm.CopySubtreeCommand.Execute(null); Assert.Equal("null", clip.Text);
        vm.CopyDocumentCommand.Execute(null); Assert.Equal(source, clip.Text);
        Assert.Same(originalRoot, vm.Document.Root);
        Assert.Equal(source, vm.Document.SourceText);
        Assert.False(vm.Document.IsModified);
        Assert.False(vm.UndoCommand.CanExecute(null));
    }

    [Fact]
    public async Task ClipboardHandlesEmptyNamesNullRootsAndPendingSource()
    {
        var clip = new FakeClipboard();
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{\"\":\"\"}" }, new FakeDialogs(), new FakeEditingDialogs(), clipboard: clip);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SelectTreeItem(vm.TreeRoots[0].Children[0]);
        Assert.True(vm.CopyPropertyNameCommand.CanExecute(null));
        vm.CopyPropertyNameCommand.Execute(null); Assert.Equal("", clip.Text);
        vm.CopyValueCommand.Execute(null); Assert.Equal("", clip.Text);
        vm.SelectTreeItem(vm.TreeRoots[0]);
        Assert.False(vm.CopyPropertyNameCommand.CanExecute(null));
        vm.SourceBuffer = "{";
        vm.CopyDocumentCommand.Execute(null); Assert.Equal("{", clip.Text);
        await vm.SourceSynchronizationTask;
        vm.CopyDocumentCommand.Execute(null); Assert.Equal("{", clip.Text);

        var nullVm = new MainWindowViewModel(new FakeFiles { Source = "null" }, new FakeDialogs(), new FakeEditingDialogs(), clipboard: clip);
        await nullVm.OpenDroppedFileAsync(@"C:\temp\null.json");
        nullVm.SelectTreeItem(nullVm.TreeRoots[0]);
        nullVm.CopySubtreeCommand.Execute(null); Assert.Equal("null", clip.Text);
        nullVm.CopyPointerCommand.Execute(null); Assert.Equal("", clip.Text);
    }

    [Fact]
    public async Task ClipboardErrorsAreReportedWithoutChangingState()
    {
        var clip = new FakeClipboard { Fail = true };
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(new FakeFiles { Source = "[1]" }, dialogs, new FakeEditingDialogs(), clipboard: clip);
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        vm.SelectTreeItem(vm.TreeRoots[0].Children[0]);
        vm.CopySubtreeCommand.Execute(null);
        Assert.Contains("Unable to copy", dialogs.Error!);
        Assert.DoesNotContain("private JSON", dialogs.Error!);
        Assert.Equal("[1]", vm.Document!.SourceText);
        Assert.False(vm.Document.IsModified);
        Assert.False(vm.UndoCommand.CanExecute(null));
    }

    [Fact]
    public async Task ValidateWaitsForCurrentTextAndReportsInStatusWithoutDialog()
    {
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(new FakeFiles { Source = "{}" }, dialogs, new FakeEditingDialogs());
        Assert.False(vm.ValidateCommand.CanExecute(null));
        await vm.OpenDroppedFileAsync(@"C:\temp\file.json");
        await vm.ValidateCommand.ExecuteAsync(null);
        Assert.Equal("JSON is valid.", vm.Status);
        vm.ViewMode = EditorViewMode.Tree;
        vm.SourceBuffer = "{";
        await vm.ValidateCommand.ExecuteAsync(null);
        Assert.Contains("malformed", vm.Status);
        Assert.Equal(EditorViewMode.Split, vm.ViewMode);
        Assert.Null(dialogs.Error);
        vm.SourceBuffer = "null";
        await vm.ValidateCommand.ExecuteAsync(null);
        Assert.Equal("JSON is valid.", vm.Status);
        Assert.Null(vm.Document!.Root);
    }

    [Fact]
    public void SearchCommandsRequestAndRestoreFocus()
    {
        var vm = new MainWindowViewModel(new FakeFiles(), new FakeDialogs());
        var focused = 0;
        var closed = 0;
        vm.SearchFocusRequested += (_, _) => focused++;
        vm.SearchClosed += (_, _) => closed++;
        vm.ShowSearchCommand.Execute(null);
        Assert.True(vm.IsSearchVisible);
        Assert.Equal(1, focused);
        vm.CloseSearchCommand.Execute(null);
        Assert.False(vm.IsSearchVisible);
        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task PreferencesAndRecentFilesPersistAndDriveFormatting()
    {
        var directory = Path.Combine(Path.GetTempPath(), "JsonEditorPreferenceTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var settings = new JsonSettingsService(Path.Combine(directory, "settings.json"));
        var first = Path.Combine(directory, "first.json");
        var second = Path.Combine(directory, "second.json");
        try
        {
            await File.WriteAllTextAsync(first, "{\"a\":1}");
            await File.WriteAllTextAsync(second, "{}");
            var vm = new MainWindowViewModel(new JsonFileService(new JsonValidationService()), new FakeDialogs(), new FakeEditingDialogs(), settingsService: settings);
            await vm.LoadSettingsAsync();
            vm.EditorFontSize = 18; vm.IndentationSize = 4; vm.WordWrap = true; vm.ViewMode = EditorViewMode.Tree;
            await vm.OpenDroppedFileAsync(first);
            await vm.OpenDroppedFileAsync(second);
            await vm.OpenDroppedFileAsync(first);
            Assert.Equal(new[] { first, second }, vm.RecentFiles);
            vm.FormatCommand.Execute(null);
            Assert.Contains("\n    \"a\"", vm.SourceBuffer.Replace("\r\n", "\n"));
            await vm.SaveSettingsAsync(1300, 800, 50, 60);

            File.Delete(second);
            var restored = new MainWindowViewModel(new JsonFileService(new JsonValidationService()), new FakeDialogs(), new FakeEditingDialogs(), settingsService: settings);
            var bounds = await restored.LoadSettingsAsync();
            Assert.Equal(1300, bounds.WindowWidth);
            Assert.Equal(800, bounds.WindowHeight);
            Assert.Equal(50, bounds.WindowLeft);
            Assert.Equal(60, bounds.WindowTop);
            Assert.Equal(18, restored.EditorFontSize);
            Assert.Equal(4, restored.IndentationSize);
            Assert.True(restored.WordWrap);
            Assert.Equal(EditorViewMode.Tree, restored.ViewMode);
            Assert.Equal(first, Assert.Single(restored.RecentFiles));
            await restored.OpenRecentCommand.ExecuteAsync(first);
            Assert.Equal(first, restored.Document!.OriginalFilePath);
            File.Delete(first);
            await restored.OpenRecentCommand.ExecuteAsync(first);
            Assert.Empty(restored.RecentFiles);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class FakeClipboard : IClipboardService
    {
        public string? Text { get; private set; }
        public bool Fail { get; set; }
        public void SetText(string text)
        {
            if (Fail) throw new InvalidOperationException("Clipboard busy: private JSON");
            Text = text;
        }
    }

    private sealed class DelayedFiles : IJsonFileService
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> Writes { get; } = new();
        public Task<JsonDocumentState> LoadAsync(string path, CancellationToken cancellationToken = default)
        {
            var state = new JsonDocumentState { OriginalFilePath = path };
            state.SetValidDocument(new System.Text.Json.Nodes.JsonObject(), "{}");
            return Task.FromResult(state);
        }
        public async Task SaveAsync(JsonDocumentState document, CancellationToken cancellationToken = default)
        {
            var snapshot = document.SourceText;
            Writes.Add(snapshot);
            if (Writes.Count == 1) { Started.TrySetResult(); await Release.Task; }
            if (document.SourceText == snapshot) document.SetValidDocument(document.Root, snapshot);
        }
        public Task SaveAsAsync(JsonDocumentState document, string path, CancellationToken cancellationToken = default) => SaveAsync(document, cancellationToken);
    }

    private sealed class CountingValidator : IJsonValidationService
    {
        private readonly JsonValidationService inner = new();
        private int count;
        public int Count => count;
        public JsonValidationResult Validate(string sourceText) { Interlocked.Increment(ref count); return inner.Validate(sourceText); }
    }

    private sealed class BlockingValidator : IJsonValidationService
    {
        private readonly JsonValidationService inner = new();
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new();
        public JsonValidationResult Validate(string sourceText)
        {
            if (sourceText == "{\"old\":1}") { Started.TrySetResult(); Release.Wait(TimeSpan.FromSeconds(5)); }
            return inner.Validate(sourceText);
        }
    }

    private sealed class FakeEditingDialogs : IEditingDialogs
    {
        public bool Confirmed { get; set; }
        public Queue<string?> Responses { get; } = new();
        public string? Prompt(string title, string label, string initialValue) => Responses.Count > 0 ? Responses.Dequeue() : null;
        public bool Confirm(string message) => Confirmed;
    }

    private sealed class FakeDialogs : IFileDialogs
    {
        public string? OpenPath { get; set; }
        public string? SavePath { get; set; }
        public string? Error { get; private set; }
        public UnsavedChoice Choice { get; set; } = UnsavedChoice.Discard;
        public int ConfirmationCount { get; private set; }
        public string? OpenFile() => OpenPath;
        public string? SaveFile(string? currentPath) => SavePath;
        public UnsavedChoice ConfirmUnsavedChanges() { ConfirmationCount++; return Choice; }
        public void ShowError(string message) => Error = message;
    }

    private sealed class FakeFiles : IJsonFileService
    {
        public bool FailLoad { get; set; }
        public bool FailSave { get; set; }
        public int LoadCount { get; private set; }
        public string? SavedPath { get; private set; }
        public string Source { get; set; } = "{}";
        public Task<JsonDocumentState> LoadAsync(string path, CancellationToken cancellationToken = default)
        {
            LoadCount++;
            if (FailLoad) throw new IOException("Load failed");
            var state = new JsonDocumentState { OriginalFilePath = path };
            state.SetValidDocument(System.Text.Json.Nodes.JsonNode.Parse(Source), Source);
            return Task.FromResult(state);
        }
        public Task SaveAsync(JsonDocumentState document, CancellationToken cancellationToken = default) => SaveAsAsync(document, document.OriginalFilePath!, cancellationToken);
        public Task SaveAsAsync(JsonDocumentState document, string path, CancellationToken cancellationToken = default)
        {
            if (FailSave) throw new IOException("Save failed");
            SavedPath = path;
            document.OriginalFilePath = path;
            document.SetValidDocument(document.Root, document.SourceText);
            return Task.CompletedTask;
        }
    }
}
