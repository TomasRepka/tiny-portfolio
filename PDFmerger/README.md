# PDF processing and memory

Uploads are copied to temporary files using a fixed-size buffer. Validation opens the stored, seekable file directly. If validation is called with a non-seekable stream (or a stream positioned after its start), it copies the remaining bytes to a private delete-on-close temporary file, enforcing the per-file limit during the copy. The caller retains ownership of the input stream.

The merge service opens source files as streams and writes the output to another temporary file. It does not create an application-level byte array containing each uploaded PDF. `PdfMerger:MaximumConcurrentMerges` limits active merges per application instance (default 1); excess merge requests are rejected with a retry message. Existing upload count and size limits also apply. A cancellation while waiting for a merge slot is honored, and merge resources are disposed when processing ends.

PDFsharp is not a constant-memory PDF merger. It parses PDF objects and page content into memory, and the merge retains the imported documents and output document until the output is saved. Verifying the saved output opens another PDFsharp document while those objects may still be retained. Memory usage depends on document structure, expanded data and page resources, and can substantially exceed the input file sizes. The concurrency limit applies to merges, not simultaneous upload validations. ASP.NET Core may buffer multipart uploads in memory or temporary files, and the browser currently buffers the downloaded PDF as a Blob. File size limits are not a guarantee of a maximum memory footprint. PDFsharp parsing and saving are synchronous and cannot be interrupted while a single library call is running.

PDFsharp source: [document save and in-memory document](https://github.com/empira/PDFsharp/blob/master/src/foundation/src/PDFsharp/src/PdfSharp/Pdf/PdfDocument.cs), [PDF stream parser](https://github.com/empira/PDFsharp/blob/master/src/foundation/src/PDFsharp/src/PdfSharp/Pdf.IO/Lexer.cs).

# Windows x64 release

Run the publish commands from the repository root (the folder containing `PdfMerger.sln`). In Command Prompt or PowerShell, first change to that folder, for example: `cd /d C:\Users\eppri\source\repos\PDFmerger` in Command Prompt, or `Set-Location C:\Users\eppri\source\repos\PDFmerger` in PowerShell. Publishing requires the .NET SDK; the published app does not.

Publish with `dotnet publish PdfMerger.Web/PdfMerger.Web.csproj -c Release -f net10.0 -r win-x64 --self-contained true -o dist/PdfMerger-win-x64`. Copy the entire published folder to a Windows x64 machine and run `Start-PdfMerger.cmd`. The launcher starts the bundled application on `http://localhost:5000`, waits for it to respond, and opens the default browser. Running it again opens the existing instance. If another program owns port 5000, the launcher reports the conflict. Close the PDF Merger process in Task Manager when it is no longer needed. No separate .NET runtime, IIS, or database is needed.

Before publishing to an existing output folder, stop any PDF Merger process running from that folder; Windows locks its executable and DLLs. Alternatively, choose a different output folder with `-o`, such as `dist/PdfMerger-win-x64-new`.

# Windows x86 release

For 32-bit Windows, publish with `dotnet publish PdfMerger.Web/PdfMerger.Web.csproj -c Release -f net10.0 -r win-x86 --self-contained true -o dist/PdfMerger-win-x86`. Copy the entire x86 folder and run `Start-PdfMerger.cmd` as described above. The 32-bit process has a smaller address space, so large or complex PDF files may exhaust memory even within the configured file-size limits. The x86 and x64 launchers share port 5000 and reuse an already running instance.

PDFsharp 6.5 defaults to its AGPL license. A commercial license key can instead be supplied with the `PdfSharp__LicenseKey` environment variable; see [PDFsharp licensing](https://docs.pdfsharp.net/General/License/License.html).
