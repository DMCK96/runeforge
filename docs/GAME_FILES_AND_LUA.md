# Game files and Lua addon export

Runeforge can browse the UI files of a game client, import a panel from them, and export that panel as a plain 3.3.5a addon.

## Browsing and importing game files

`Game Files` in the toolbar (or the CLI below) scans a client folder, the one that contains `Data`. It does not need `Wow.exe`, so custom clients such as Ascension's work.

- Loose files: every `*.xml` under `Interface`.
- Archives: every `Interface\*.xml` name in the `(listfile)` of each MPQ under `Data`. Archives load in this order, later ones override earlier ones: files in `Data`, then archives in subfolders (`area-52`, `enUS`, ...), each sorted by name. Loose files override archives.

![Game Files browser](images/game-files.png)

```text
Runeforge --list-game-ui <client> [filter]
Runeforge --read-game-ui <client> <Interface/Path/File.xml> <output file>
Runeforge --import-game-ui <client> <Interface/Path/File.xml> <output.runeforge.json>
Runeforge --export-lua <project.runeforge.json> <directory>
```

The import goes through the normal FrameXML importer, so an imported panel is an ordinary project. The importer understands the retail style Ascension's own UI uses: `x`/`y` attributes on `<Anchor>`, `parentKey`, `<Layer level>` draw layers, and widgets such as `EditBox`, `ScrollFrame`, `Slider`, `CheckButton`, `DressUpModel` and `MessageFrame` (kept as the frame's `widgetType`). Templates are not applied; an element keeps the `inherits` name it declared, and `<Script>` / `<Scripts>` are reported, not run.

## The Wardrobe example

```text
Runeforge --list-game-ui "<Ascension client>" Appearance
Runeforge --import-game-ui "<Ascension client>" Interface/AddOns/Descension_AppearanceUI/AppearanceUI.xml Wardrobe.runeforge.json
Runeforge --export-lua Wardrobe.runeforge.json out
```

`AppearanceUI.xml` is the Wardrobe panel. It imports as 42 elements (the frame, its player model, buttons, regions) with their sizes, offsets, anchors and draw layers, and exports to `out/AppearanceUI/` as `AppearanceUI.toc`, `Layout.lua`, `Hooks.lua` and `Start.lua`.

## What the export writes

| File | Owner | Purpose |
| --- | --- | --- |
| `<Namespace>.toc` | generated | Interface number (default 30300), title, version, author, file list. |
| `Layout.lua` | generated, rewritten on every export | `NS.Build()` creates every frame in dependency order; `NS.ApplyHooks()` calls the hooks. |
| `Hooks.lua` | you | One empty `function NS.Hooks.<Name>(frame)` per hook; a re-export only appends stubs for hooks it does not find and never touches your code. |
| `Start.lua` | generated | Calls `NS.Build()` then `NS.ApplyHooks()`. |

Put the `<Namespace>` folder in `Interface/AddOns`. Frames are also stored in `<Namespace>.frames["Name"]`, and a frame with a `parentKey` is reachable as `parent.Key`, as in the original XML.

Behaviour is layout plus named hooks: set a frame's hook with the `SetHook` command (or the `hook` key in the project file) and write its code in `Hooks.lua`. Built-in show/hide, tabs and hover come in a later release.

Fidelity notes, all reported as export diagnostics where they apply:

- `inherits` templates are applied with a safe fallback: if the client does not have the template, the frame is created without it. The Wardrobe uses Ascension-only templates, so on a stock client those frames are plain.
- Texture and status-bar files are written as client paths and must exist in the client. Project-owned artwork is not packaged by the Lua export yet.
- Widget types 3.3.5a cannot create fall back to `Frame`; regions with no owner frame are skipped.
- If the addon namespace equals a frame's global name, the namespace gets an `_Addon` suffix.

## Testing

The generated Lua is run with MoonSharp against a recording mock of the 3.3.5a frame API (`tests/Runeforge.Core.Tests/Lua`). The mock has no `SetShown` or `SetSize` and rejects unknown frame types and templates, so code that would fail in game fails in the tests. `ImportedPanelAcceptanceTests` imports a retail-style Wardrobe fixture, exports it and checks the recorded tree. Set `RUNEFORGE_ACCEPTANCE_PROJECT` to a project file produced by `--import-game-ui` to run the same check on a real client panel.
