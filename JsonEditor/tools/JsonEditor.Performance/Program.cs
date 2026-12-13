using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using JsonEditor.Core;

if (args.Length != 1 || !int.TryParse(args[0], out var targetBytes) || targetBytes < 1024)
{
    Console.Error.WriteLine("Usage: dotnet run -c Release --project tools/JsonEditor.Performance -- <target-bytes>");
    return 1;
}

var path = Path.Combine(Path.GetTempPath(), $"jsoneditor-perf-{Guid.NewGuid():N}.json");
try
{
    const string text = "abcdefghijklmnopqrstuvwxyz0123456789";
    var padding = string.Concat(Enumerable.Repeat(text, 27));
    await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
    await using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 65536))
    {
        await writer.WriteAsync("{\"items\":[");
        var index = 0;
        var written = 10;
        while (written < targetBytes - 2)
        {
            var record = $"{(index == 0 ? "" : ",")}{{\"id\":{index},\"name\":\"{padding}\",\"active\":true}}";
            await writer.WriteAsync(record);
            written += record.Length;
            index++;
            if ((index & 255) == 0) await writer.FlushAsync();
        }
        await writer.WriteAsync("]}");
    }
    var actual = new FileInfo(path).Length;
    var clock = Stopwatch.StartNew();
    var data = await File.ReadAllBytesAsync(path);
    clock.Stop(); var readMs = clock.Elapsed.TotalMilliseconds;
    var source = Encoding.UTF8.GetString(data);
    data = null!;
    clock.Restart();
    var parsed = JsonNode.Parse(source);
    clock.Stop(); var parseMs = clock.Elapsed.TotalMilliseconds;
    clock.Restart();
    var tree = new JsonTreeService().BuildTree(parsed);
    clock.Stop(); var treeMs = clock.Elapsed.TotalMilliseconds;
    clock.Restart();
    var results = new JsonSearchService().Search(tree, "no-such-search-term-xyz", new() { Fields = JsonSearchFields.StringValues });
    clock.Stop(); var searchMs = clock.Elapsed.TotalMilliseconds;
    var matches = results.Count;
    results = null!; tree = null!; parsed = null; source = null!;
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    clock.Restart();
    var document = await new JsonFileService(new JsonValidationService()).LoadAsync(path);
    clock.Stop(); var loadMs = clock.Elapsed.TotalMilliseconds;
    var managedMiB = GC.GetTotalMemory(false) / (1024d * 1024d);
    using var process = Process.GetCurrentProcess();
    process.Refresh();
    var peakMiB = process.PeakWorkingSet64 / (1024d * 1024d);
    Console.WriteLine($"{actual},{readMs:F1},{parseMs:F1},{treeMs:F3},{searchMs:F1},{loadMs:F1},{managedMiB:F1},{peakMiB:F1},{matches}");
    GC.KeepAlive(document);
    return 0;
}
finally { File.Delete(path); }
