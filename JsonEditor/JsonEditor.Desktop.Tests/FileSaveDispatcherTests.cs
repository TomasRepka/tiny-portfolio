using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using JsonEditor.Core;

namespace JsonEditor.Desktop.Tests;

public class FileSaveDispatcherTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuccessfulSaveUpdatesDocumentOnCallingDispatcher(bool saveAs)
    {
        var directory = Path.Combine(Path.GetTempPath(), "JsonEditorDispatcherTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var original = Path.Combine(directory, "original.json");
            var target = Path.Combine(directory, "copy.json");
            await File.WriteAllTextAsync(original, "{\"value\":1}");
            await OnDispatcherAsync(async dispatcher =>
            {
                var files = new JsonFileService(new JsonValidationService());
                var document = await files.LoadAsync(original);
                const string edited = "{\"value\":2}";
                document.SetValidDocument(JsonNode.Parse(edited), edited, true);
                var notifications = 0;
                document.PropertyChanged += (_, _) =>
                {
                    dispatcher.VerifyAccess();
                    notifications++;
                };
                if (saveAs) await files.SaveAsAsync(document, target);
                else await files.SaveAsync(document);
                Assert.True(notifications > 0);
                Assert.False(document.IsModified);
                Assert.Equal(edited, await File.ReadAllTextAsync(saveAs ? target : original));
            });
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static async Task OnDispatcherAsync(Func<Dispatcher, Task> action)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(async () =>
            {
                try { await action(dispatcher); completed.TrySetResult(); }
                catch (Exception exception) { completed.TrySetException(exception); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(20));
        thread.Join();
    }
}
