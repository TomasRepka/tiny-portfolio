# Large JSON performance

## Measurement

The following are single-run, warm-file-cache measurements from the Core performance harness on Windows x64, .NET 10.0.16, using the .NET 11.0.101 SDK. The machine reported an Intel Xeon E-2414 with two logical processors available and approximately 7.84 GiB of RAM. These figures are indicative, not a guarantee for another machine or document.

The generated UTF-8 document is one object containing an array of similarly sized objects. Each array item has a numeric ID, a roughly 972-character ASCII string, and a Boolean. Search looks for an absent string in string values, so it traverses the whole document and returns no results. Timings do not include file generation. Each size ran in a separate process.

| Actual file size | File read | `JsonNode.Parse` | Lazy root creation | Full search | Validated file load | Peak working set |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 102,615 bytes (~100 KiB) | 2.1 ms | 12.4 ms | 0.382 ms | 25.3 ms | 8.7 ms | 34.4 MiB |
| 1,049,237 bytes (~1 MiB) | 2.8 ms | 16.2 ms | 0.291 ms | 37.0 ms | 35.0 ms | 48.8 MiB |
| 10,486,537 bytes (~10 MiB) | 7.0 ms | 126.2 ms | 0.292 ms | 132.8 ms | 268.3 ms | 147.6 MiB |
| 52,429,658 bytes (~50 MiB) | 37.8 ms | 383.2 ms | 1.154 ms | 659.7 ms | 482.9 ms | 553.1 MiB |

File read measures `File.ReadAllBytesAsync` alone. Parsing measures `JsonNode.Parse` alone. Lazy root creation does not expand the tree. Validated file load includes reading, strict decoding, validation, parsing, the last-valid snapshot, and fingerprinting; it runs after the other operations in that process, so JIT and file-cache effects differ from a cold start. Peak working set covers the entire harness process, including the independent parse and search phases, and is not the memory footprint of a WPF window. The corresponding managed-heap readings after file load were 1.5, 16.7, 117.7, and 536.9 MiB. No WPF rendering or source-editor interaction was measured.

To reproduce, from the solution directory:

```powershell
dotnet build tools/JsonEditor.Performance/JsonEditor.Performance.csproj -c Release
foreach ($size in @(102400, 1048576, 10485760, 52428800)) {
    dotnet tools/JsonEditor.Performance/bin/Release/net10.0/JsonEditor.Performance.dll $size
}
```

Output columns are actual bytes, read milliseconds, parse milliseconds, lazy-root milliseconds, search milliseconds, validated-load milliseconds, managed MiB after loading, peak working-set MiB, and match count. The harness creates and removes its own temporary file.

## Practical limits

This is an in-memory editor, not a streaming or unlimited-size editor. There is no fixed file-size guarantee: the usable limit depends on available memory, document shape, and other running applications. The 50 MiB synthetic case used roughly 553 MiB peak working set without WPF, so files in that range can require substantially more memory in the application. Documents with many small nodes, very long strings, or large numbers of search results can be more expensive than this sample. Results above 50 MiB were not measured.

File reads and background search are asynchronous. Validation and search check cancellation during traversal; `JsonNode.Parse`, UTF-8 conversion, container materialization, and individual large token operations cannot be interrupted until the current operation finishes. Tree children are constructed lazily, and the WPF tree requests visible items where virtualization applies. Expanding everything or searching for a very common term can still allocate many objects and cause delays. Source search navigation runs off the UI thread, but the editor itself and other operations may still pause for large documents.

Folding and bracket matching are disabled for source text over 5,000,000 characters to avoid repeatedly scanning large buffers on the UI thread. The snapshot history has a 16 MiB estimated storage limit; source text above roughly 8 Mi UTF-16 characters cannot fit even before model snapshots and therefore has no retained undo history. Smaller documents may also exceed that limit because model snapshots consume additional space. JSON nesting remains limited to 64 objects/arrays. File loading and saving still create full in-memory copies, and structured edits can clone and serialize the document. Use caution with files in the tens of MiB and keep an external backup when working near available memory limits.
