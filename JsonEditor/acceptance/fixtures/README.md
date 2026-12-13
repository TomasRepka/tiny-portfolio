# Acceptance fixtures

Use disposable copies when testing edits or saves.

| File | Purpose |
| --- | --- |
| `mixed.json` | Nested objects and arrays, all primitive types, Unicode, special property names, empty containers and precision-sensitive numbers. |
| `array-root.json`, `string-root.json`, `null-root.json` | Non-object root values. |
| `utf8-bom.json` | Valid UTF-8 JSON with a byte-order mark. |
| `depth-64.json` | Valid JSON at the supported nesting limit. |
| `invalid-malformed.json` | Intentionally missing a property value. |
| `invalid-duplicate.json` | Syntactically valid JSON with duplicate property names, which the editor rejects. |
| `invalid-depth-65.json` | Intentionally exceeds the supported nesting limit. |
| `empty.json` | Intentionally empty file. |
| `unsupported-utf16.json` | Intentionally unsupported UTF-16 little-endian file with a byte-order mark. |
| `generate-large.ps1` | Generates disposable 100 KiB, 1 MiB, 10 MiB and 50 MiB JSON files in an empty output directory. |

Generated large files are not part of this fixture set. The generator refuses to overwrite an existing target file.
