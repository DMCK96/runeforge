# Lua export and game-file import: plan

Spec: docs/superpowers/specs/2026-12-06-lua-export-and-game-files-design.md. Executed natively; tests are written first in each task (the spec fixes the behaviour; test code lives in the task's commit).

1. **Lua package builder**: `LuaAddonExporter.Build(Project)` returns `LuaAddonPackage`; `Layout.lua` with dependency-ordered creation. Tests run the Lua under MoonSharp with a recording WoW mock (`tests/Runeforge.Core.Tests/Lua/`).
2. **Hooks and TOC**: `Hooks.lua` stubs and merge, `.toc`, addon identity defaults, name/identifier rules, diagnostics.
3. **Disk writer and entry points**: `LuaAddonExporter.Export(project, dir)` (preserves `Hooks.lua`), CLI `--export-lua`, Export menu item.
4. **Game UI catalog**: `GameUiCatalog.Scan(clientRoot)` over loose files and MPQ listfiles; `ReadEntry`.
5. **Game UI import**: `GameUiImporter` plus CLI `--list-game-ui`, `--import-game-ui`.
6. **Desktop browser**: Browse Game Files dialog wired to import.
7. **Acceptance**: run list, import and export on the Ascension client, run the exported Lua in the mock, document, screenshot, PR.
