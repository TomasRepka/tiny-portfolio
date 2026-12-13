# JsonEditor

A .NET 10 JSON editor containing a platform-independent core library, a WPF desktop application, and xUnit test projects.

JSON validation accepts up to 64 nested objects and arrays. It rejects duplicate property names within the same object, comments, trailing commas, and invalid Unicode. Diagnostic line numbers and byte positions are zero-based; positions count UTF-8 bytes from the start of the line.

The core formatting service uses two spaces per indentation level by default; callers can choose 1–127 spaces. Formatting and minification preserve property order and numeric text, including precision.

Tree paths use JSONPath bracket notation with JSON-escaped property names; JSON Pointers use RFC 6901 escaping. Tree children are generated on first access and cached, so rebuild the tree after structural changes to the mutable JSON model.

Node conversion is explicit: strings can become numbers or booleans only when their contents are valid JSON tokens; other scalars and containers can become strings containing their JSON text. Any value can become null or an empty object or array. Changing a nonempty object or array to a different type requires the caller to confirm the prepared conversion before applying it.

Window bounds, view mode, editor font size, indentation, word wrap, and up to ten recent file paths are stored in `%LocalAppData%/JsonEditor/settings.json`. The settings file does not contain document contents. Missing or invalid settings fall back to defaults, and unavailable recent files are removed.

If the settings file is invalid or cannot be read, the app reports the problem and leaves that file unchanged; fix or remove it to resume saving preferences. The app does not write JSON document contents to diagnostic logs.

Saving checks for external file changes before replacement. A concurrent writer can still change a file between that check and the replacement; avoid editing the same file in another application at the same time.

See [PERFORMANCE.md](PERFORMANCE.md) for measured 100 KiB–50 MiB results, the reproducible harness, cancellation behavior, and practical memory and feature limits.

See [the manual acceptance checklist](acceptance/MANUAL_ACCEPTANCE.md) and [fixture descriptions](acceptance/fixtures/README.md) for Windows desktop verification.

See [DISTRIBUTION.md](DISTRIBUTION.md) for self-contained x64/ARM64 publishing, deployment, command-line opening, and optional Windows file association.

## Build and test

Prerequisites: Windows and the .NET 10 SDK (or a newer SDK capable of targeting .NET 10).

From this directory, run:

```powershell
dotnet restore JsonEditor.sln
dotnet build JsonEditor.sln --no-restore
dotnet test JsonEditor.sln --no-build
```

To launch the desktop application, run `dotnet run --project JsonEditor.Desktop`.

## Keyboard shortcuts

| Action | Shortcut |
| --- | --- |
| New / Open | Ctrl+N / Ctrl+O |
| Save / Save As | Ctrl+S / Ctrl+Shift+S |
| Close document | Ctrl+W |
| Search / close search | Ctrl+F / Escape |
| Format JSON | Ctrl+Shift+F |
| Undo / Redo | Ctrl+Z / Ctrl+Y or Ctrl+Shift+Z |
| Validate JSON | F7 |

Validation reports its result in the status bar. The tree's context menu is also available from the keyboard using the standard Windows context-menu key or Shift+F10 when a node has focus.
