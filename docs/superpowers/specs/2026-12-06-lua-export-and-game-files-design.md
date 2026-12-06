# Lua addon export and game-file import (sub-project 2)

## Intent

Runeforge exports a project as a plain 3.3.5a addon (`.toc`, generated Lua, textures) that needs no server support, and it can browse a game client's UI files, import a panel from them, and export that same panel. Acceptance: pick a panel from the Ascension client's files, import it, export it as an addon, and have the generated Lua create the same frame tree when run against a WoW API mock.

## Decisions (from the user)

- Behaviour is layout plus named hooks. Generated `Layout.lua` is rewritten on every export; `Hooks.lua` is user-owned: created once with empty named functions, and later exports only append stubs for new hooks and never touch existing code.
- Built-in show/hide/tabs/hover vocabulary is a later sub-project.
- The existing FrameXML exporter (`Wow335Export`) is unchanged.

## Design

### Lua exporter (`Runeforge.Core.Export.LuaAddonExporter`)

Works from `Project.Frames` directly, not from design objects, so imported panels export too. A pure builder returns a `LuaAddonPackage` (file name to text); a thin writer puts it on disk.

- `Layout.lua`: sets `_G[namespace]`, defines `NS.Build()` which creates every frame in dependency order (a frame's parent and anchor targets are created before it) with `CreateFrame(kind, name, parent, inherits)`, regions via `owner:CreateTexture` / `CreateFontString`, then size, anchors (`SetPoint`, `SetAllPoints`), strata/level, visibility, texture file/coords/colour/blend, text/justification/font template, status bar range/value/texture/colour, and registers each frame in `NS.frames[name]`. After building it calls `NS.Hooks[hook](frame)` for every frame with a hook, when defined. 3.3.5a rules: no `SetShown`, no `SetSize`, no `SetParent(nil)` on regions, no varargs namespace table.
- `Hooks.lua`: `NS.Hooks = NS.Hooks or {}` plus `function NS.Hooks.<Hook>(frame) end` stubs. Merging keeps the existing file and appends only missing stubs.
- `<Title>.toc`: Interface from `addon.interface` (default 30300), Title, Version, Author, files `Layout.lua` then `Hooks.lua`. `Layout.lua` defines `Build` and ends by calling `NS.Build()`; hooks defined in `Hooks.lua` are therefore applied by a second call, `NS.ApplyHooks()`, which `Hooks.lua` ends with.
- Addon identity comes from `project.Addon`; without it the title is the project name and the namespace a valid identifier derived from it.
- Textures: client-path references (`Interface\...`) are emitted unchanged; they live in the client. Project-owned artwork is out of scope here and reported as a warning diagnostic.
- Names: frame names are used as global names unless they are anonymous imported frames, which get `nil`.
- Diagnostics: warnings for unsupported kinds or project-owned art; errors only for unusable names.

### Testing

Generated Lua is executed with MoonSharp (managed Lua interpreter) against a mock `CreateFrame` that records frames, regions, anchors and calls and raises on API that 3.3.5a lacks. Golden checks assert the recorded tree equals the project: names, parents, sizes, anchors, textures, text. Hooks.lua merge is tested for preservation and appending.

### Game files

`GameUiCatalog` (Desktop.Assets) lists UI XML files of a client: loose `Interface/**/*.xml` and, for MPQs, `(listfile)` entries under `Interface\` that end in `.xml`, with their holder archive; later archives override earlier ones. Reading an entry returns bytes from the loose file or the highest-priority archive. `GameUiImporter` reads the entry and runs the existing `FrameXmlImporter`; the result is a normal project that carries its source reference. The desktop gets a Browse Game Files dialog (filter box, list, Import), and the CLI gets `--list-game-ui`, `--import-game-ui` and `--export-lua`.

## Non-goals

Executing Lua in the editor, project-owned texture conversion in the Lua export, XML `<Script>` handling, FrameXML export of imported panels.

## Risks

Imported Blizzard XML inherits templates and uses features the importer reports as partial; the export carries what the project holds and the report says what was lost. The Ascension client has no `Wow.exe`, so game-file reading must not require the existing client validator.
