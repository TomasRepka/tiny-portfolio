# JsonEditor manual acceptance checklist

Status: **not executed**. Every checkbox below requires a person to exercise the WPF application on a Windows desktop. Automated unit and integration tests provide additional coverage, but do not establish that the visual interactions below work on a particular desktop.

Tester: __________  Date: __________  Build/commit: __________  Windows version: __________  Display scale(s): __________

For each item, mark pass/fail, record any defect and keep the disposable files for investigation. Use copies: several scenarios intentionally modify or replace files. Do not use valuable documents.

## Setup

1. Install a .NET 10 SDK or a newer SDK capable of targeting .NET 10. From the solution directory, run `dotnet build JsonEditor.sln`, then `dotnet run --project JsonEditor.Desktop`.
2. Copy the contents of `acceptance/fixtures` to a new disposable working directory. Use that copy for every operation below. The files named `invalid-*` are intentionally invalid.
3. Optional for the large-file checks: from the solution directory in PowerShell, run `./acceptance/fixtures/generate-large.ps1 -OutputDirectory ./acceptance-large`. Use a new, empty output directory. The script creates approximately 100 KiB, 1 MiB, 10 MiB and 50 MiB files and refuses to overwrite an existing target. Ensure the drive has enough free space and the machine has enough memory. See [PERFORMANCE.md](../PERFORMANCE.md) for the measured workload and limits.
4. Unless a step says otherwise, reload a clean copy of `mixed.json`. Wait for source validation to finish after typing before checking the tree or saving.

## Opening and drag and drop

- [ ] Open `mixed.json` using File > Open or Ctrl+O. The filename appears in the title without `*`; the source and tree show the document, including `Zoë 山田` and the numeric tokens.
- [ ] Open `array-root.json`, `string-root.json`, and `null-root.json`. Each opens successfully and the root is shown as Array, String, and Null respectively. A null root is treated as an open document.
- [ ] Open `utf8-bom.json` and `depth-64.json`; both load successfully. Attempt to open `empty.json`, `unsupported-utf16.json`, and `invalid-depth-65.json`; each is rejected with a useful message and the previous document remains open.
- [ ] With a valid document open, attempt to open `invalid-malformed.json` and `invalid-duplicate.json`. A helpful error is shown for each; the previous document remains open and unchanged.
- [ ] Drag a single clean `mixed.json` from File Explorer into the window. It opens with the correct filename and contents. Drag a non-JSON file and multiple files; neither replaces the current document.

## Tree, layout and keyboard access

- [ ] In Split view, expand `profile`, `items`, and nested children. Object, Array, String, Number, Boolean, and Null entries are distinguishable; selecting a node updates the property editor.
- [ ] Select `special` > `a/b~c`. Its property editor shows the correct name and JSON path. The context menu's Copy JSON Pointer produces `/special/a~1b~0c`.
- [ ] Use Expand All and Collapse All, then expand individual nodes again. Switch among Tree, Source, and Split views; the intended panes are visible and the property editor remains available.
- [ ] Resize the window and both splitters. At the minimum window size, controls remain reachable; at a larger size, panes use the extra space. Repeat at 100% and 150% Windows display scaling if available, including moving the window between differently scaled monitors. Record the setup and any clipped or blurry controls.
- [ ] Navigate the menus, toolbar, search controls, tree and property editor using Tab/Shift+Tab and arrow keys. With a tree item focused, open its context menu with Shift+F10 or the context-menu key; commands inappropriate for that node are disabled.
- [ ] Check Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+Shift+S, Ctrl+W, Ctrl+F, Ctrl+Shift+F, Ctrl+Z, Ctrl+Y, Ctrl+Shift+Z and F7 against the shortcuts in [README.md](../README.md). Closing search with Escape returns focus to the prior usable control. Do not overwrite any non-test file.

## Source editing and validation

- [ ] In `mixed.json`, change `profile.name` in the source editor. After the debounce, the corresponding tree value and property editor update; the title gains `*`. Line numbers, syntax coloring, scrolling and word wrap work.
- [ ] Add a multiline object or array and check indentation, folding, and matching brackets. Change the indentation preference and use Ctrl+Shift+F; the formatted output uses the selected number of spaces. F7 reports a valid document in the status bar.
- [ ] Remove a closing bracket in the source. A validation message with line and byte position appears; the previous valid tree stays visible, structured-edit commands are disabled, and Save does not write the invalid text. Restore the bracket; the error clears and the tree updates.
- [ ] In source, introduce a duplicate property name, a trailing comma, and a comment one at a time. Each is rejected. Undo or repair each change and verify valid editing resumes.
- [ ] Type `null` as the complete source, then undo. The tree shows a Null root after validation and restores the previous document on undo.

## Property, object and array editing

- [ ] Select `profile.name`, edit the string in the property editor and choose Apply value. The source and tree both reflect the new string, and unrelated values remain unchanged.
- [ ] Edit `numbers.preciseDecimal` to `9.87654321098765432109876543210987654321e-9999`. The value remains a JSON number with all digits and exponent intact. Try `not-a-number`; an error appears and the document stays unchanged.
- [ ] Select `profile.active` and change the Boolean using its control. Select `profile.nickname` and verify the Null value is displayed. The selected name, path and type are correct for each.
- [ ] On `emptyObject`, add a property with a JSON null value. Rename it, duplicate it, replace its value, and delete it. Existing property order is preserved where applicable. Attempt a duplicate name; it is rejected without changing the document.
- [ ] On `emptyArray`, append a null and another value. On an item, insert before, duplicate, move up/down and delete. The order and displayed indexes/paths match the source. Move-up on the first item and move-down on the last are disabled.
- [ ] Convert a nonempty object or array to another type. Decline the destructive confirmation and verify no change; repeat and confirm to verify the conversion. Attempt an invalid conversion, such as a nonnumeric string to Number, and verify it is unavailable or rejected.

## Save, Save As and external changes

- [ ] Modify a disposable copy of `mixed.json` and save with Ctrl+S. The asterisk disappears. Reopen the file and verify the new content and the full precision of untouched large numbers.
- [ ] Use Save As to a **new** filename. The title changes to the new filename, the original remains unchanged, and the new file opens successfully. Attempt Save As over a different existing file; the app refuses to overwrite it and retains the current edits.
- [ ] Make a disposable opened file read-only in File Explorer, modify it in JsonEditor, and try Save. A useful error is shown, the original bytes remain unchanged, and the document remains modified. Restore the file attribute afterward.
- [ ] Open a disposable file, edit it in JsonEditor, then change and save that same file in a second editor before saving in JsonEditor. JsonEditor reports the external change, preserves the external file, and keeps its unsaved edits. Repeat after deleting the disposable original: it is not silently recreated.

## Undo and redo

- [ ] Make consecutive source edits, a primitive edit, an object edit, an array edit, a conversion, Format, and Minify. Undo through the sequence and redo it; tree, source and property editor stay consistent. Continuous typing is grouped into a logical undo entry.
- [ ] Undo an edit, make a different edit, and verify Redo is no longer available. Save a document, edit it, then undo back to the saved revision; the title's `*` clears.
- [ ] Undo an invalid source edit and redo it. The valid state returns on undo; redo restores the invalid source while retaining the last valid tree.

## Search and clipboard

- [ ] Press Ctrl+F and search values for `needle`. The match count shows two results; Next and Previous wrap, expand the relevant ancestors, select the tree node, and highlight its source token. Clear removes the query and results; Escape closes search.
- [ ] Verify Exact and Match case using `Beta`/`beta`, search property names for `profile`, search Unicode values for `山田`, and search paths for `items`. Turn each Names, Values, and Paths option off to verify it limits results.
- [ ] Copy a property name, scalar value, JSON subtree, JSON path, JSON Pointer, and complete document using the menus. Paste into a disposable text editor and check the text; the copied subtree is valid JSON and the modified indicator does not change merely from copying.

## Recent files and settings

- [ ] Open several disposable JSON files, exit, relaunch, and use File > Recent files. The most recently opened path is first and reopens correctly. Open more than ten different files and confirm the list contains at most ten.
- [ ] Delete or move one disposable recent file outside JsonEditor, then select it from Recent files. A message appears, the missing entry is removed, and the current document remains open. Relaunch and verify unavailable paths are pruned.
- [ ] Change the window size/position, view mode, font size, indentation, and word wrap. Exit and relaunch; the preferences are restored. Confirm `%LocalAppData%/JsonEditor/settings.json` contains preferences and recent paths, not JSON document contents.

## Large documents

- [ ] Open each generated 100 KiB, 1 MiB, 10 MiB, and 50 MiB file in turn. Record file size, open time, perceived responsiveness, and process memory in Task Manager. Expand a small branch, search for `0` with Exact and Values selected and Names/Paths unselected, and record the search time. Do not assume the same timing or memory use as the synthetic Core benchmark.
- [ ] For source larger than 5,000,000 characters, confirm the editor displays the notice that folding and bracket matching are disabled. Verify that search and ordinary viewing still work within the machine's resources.
- [ ] On large inputs, check Undo availability rather than assuming it: the bounded snapshot history may not retain large documents. Avoid Expand All on a large tree. If the machine cannot load a case, record the failure and resource conditions; do not infer unlimited-size support.

## Unsaved changes protection

- [ ] With a modified disposable document, try New, Open, drag-and-drop Open, Close, and Exit. For each transition choose Cancel once; the current document and edits remain. Repeat with Discard; the requested transition occurs without changing the original file.
- [ ] Repeat each transition with Save, using a writable destination. The current edit is saved before the transition. Repeat with a read-only or externally changed file, or cancel the Save As dialog for an untitled document; the transition is cancelled and edits remain available.
- [ ] With invalid unsaved source, choose Save when prompted during a transition. Saving is blocked, the original file remains unchanged, and the document stays open. Choose Discard only for the disposable test file.

## Result record

- Passed: ____  Failed: ____  Blocked/not run: ____
- Defect links or notes: ______________________________________________________
- Large-file observations and display configurations: ___________________________
