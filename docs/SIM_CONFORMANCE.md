# Lua simulator: conformance

`Runeforge.Sim` runs a panel's Lua against a model of the 3.3.5a frame API. This page says what is modelled, how it is checked, and what is still unverified.

## Stage 1 coverage

- **Lua base library**: `strsplit`, `strjoin`, `strtrim`, `wipe`, `tinsert`, `tremove`, `unpack`, `format`, the `str*` and math aliases, `bit`, `Mixin`, `CreateFromMixin`, `securecall`, `GetTime`, `GetScreenWidth/Height`, `print` (to the console).
- **Frames**: `Frame`, `Button`, `CheckButton`, `StatusBar`, `Slider`, `EditBox`, `ScrollFrame`, `Model`, `Cooldown`, `MessageFrame`, with regions `Texture` and `FontString`.
- **Methods**: names, parents, size, anchors (`SetPoint` in every argument form, `GetPoint`, `ClearAllPoints`, `SetAllPoints`), show/hide with `OnShow`/`OnHide`, visibility through the parent chain, alpha, strata, level, id, mouse flag, scripts (`SetScript`, `HookScript`, `GetScript`, `HasScript`), events (`RegisterEvent`, `FireEvent`), `OnUpdate` on a manual clock, layout getters (`GetLeft` .. `GetCenter`) from the shared Runeforge solver, texture, font string, button, status bar and edit box setters and getters.
- **Accuracy rule**: a method the 3.3.5a client does not have is not defined, so `SetSize`, `SetShown`, `SetEnabled` and similar fail with `attempt to call method 'X' (a nil value)` as in game. Regions cannot be reparented to nil.
- **Snapshot**: `SimWorld.Snapshot()` produces a Runeforge `Project` (hierarchy, resolved anchors, sizes, visibility, strata, level, texture, text, status bar values). The Lua exporter's output, run in a new simulator, rebuilds the same tree (`SnapshotTests`).

## Stage 2 coverage: the loader

- `LoadToc`, `LoadFile`, `LoadXml` read an addon from an `IFileSource` (in-memory, a folder, or `ClientFileSource` over a game client's loose and archived files). Lua files run in the shared environment, XML is instantiated as frames, `<Script file>`, inline `<Script>` and `<Include>` run relative to the XML file.
- FrameXML semantics: `virtual="true"` templates (registered from every loaded file, applied with the same expander the importer uses), `inherits` lists, `$parent` names, `parentKey`, `mixin`, `hidden`, `setAllPoints`, strata and level, `Size` and `Anchors` in both attribute and child forms, layers with textures (file, coordinates, colour) and font strings (text, justification, font object), button state textures, status bar values and textures, scroll children, and `<Scripts>` handlers in the inline, `function=` and `method=` forms with the client's parameter names. `OnLoad` runs after the frame's children exist. `CreateFrame(type, name, parent, template)` applies templates through the same path.
- Anchors to frames defined later in the file resolve after the file loads; one that never resolves is an error.
- Unknown `C_*` namespaces are absorbed (the call returns nil) and every call to an undefined global or namespaced function that fails is counted in `SimWorld.Missing` with the client's wording, for example `attempt to call global 'X' (a nil value)`. Unknown templates in `CreateFrame` are recorded in `MissingTemplates`.
- Engine faults (MoonSharp internal errors) are recorded as errors, not thrown.

Measured on the Ascension client: `Interface\GlueXML\GlueXML.toc` loads in about 3 seconds, builds about 1,480 frames and regions, and reports about 50 errors, all missing APIs or engine faults, which the Missing APIs list (stage 3) is for. `RealmList.xml` alone builds 994 objects in about 2.4 seconds.

## Stage 3 coverage: panels that run

What it took to run Ascension's RealmList and the CoA Enchanting window without panel errors:

- **Client environment.** The client's own SharedXML (with files that fail on load order retried after the rest has loaded), `GlobalStrings.lua`, `FrameXML.toc` or `GlueXML.toc`, so the Ascension widget extensions (`HookEvent`, `SetAtlas`, `SetNormalAtlas`, `ClearAndSetPoint`, `C_Hook`, `C_Logger`) come from the client, not from this simulator. A stock file an addon-style panel replaces is skipped.
- **Return values as the client gives them.** `IsShown`, `IsVisible`, `IsEnabled`, `IsMouseEnabled` and `GetChecked` return `1` or `nil`, not booleans; `GetTexCoord` returns the eight corner values; `GetTexture` is `nil` for a file the client does not have.
- **Template merging.** An instance's `Attributes`, `KeyValues` and script handlers merge with its template's entry by entry, the instance winning. Attributes are set before child scripts run.
- **Frames a template made.** `SimObject.TemplateOwner` records them (declared children, and objects the template's scripts create), so exporters leave them to the client.
- **Slash commands and addon messages.** `RunSlashCommand` matches `SLASH_KEYn` case-insensitively and calls `SlashCmdList[KEY]`; `DeliverAddonMessages` sends the mock data's `addonMessages` as `CHAT_MSG_ADDON` whispers from the player; `SendAddonMessage` calls are recorded in `SentAddonMessages`.
- **Items, bags and spells** come from the mock data's `items`, `bags`, `equipped` and `spells`; an entry it does not list is uncached (`GetItemInfo` returns nil).
- **Text sizes** are estimates: a font string with no size, anchored at one point, is as wide as its text (0.55 of the font height per visible character, 1.2 of it per line); colour and texture codes take no room.

## Known engine faults

MoonSharp raises an internal error (`Can't assign number to type String`) on a numeric `for` loop in some of the client's option-frame Lua. It is recorded and the rest of the panel loads. This is the evidence for moving to a native Lua 5.1 engine if panels that matter hit it.

## How it is checked

- `tests/Runeforge.Sim.Tests` runs Lua fixtures and asserts on the recorded tree, getters and event order.
- The round trip above runs the exporter's generated addon through the simulator.

## Not yet verified

- **Comparison with `wow-ui-sim`.** The reference simulator is not part of the build (it is a Rust program for retail, Forever and Mists). The plan is to run the same fixture addons there and diff the frame trees for the behaviour both define; until that is done, expectations come from the 3.3.5a API as documented and from the client's own Lua. Differences will be listed here, each marked fixed or intentional.
- **Text measurement.** `GetStringWidth` and the sizes derived from it are estimates (see stage 3) until real client font metrics are used.
- **Method coverage.** Methods that exist in 3.3.5a but are not modelled are either no-op stubs (`SetMovable`, `SetBackdrop`, ...) or absent; the Missing APIs list (stage 3) will report what panels need.
- **Engine.** MoonSharp is Lua 5.2-like; behaviours panels depend on are tested, and the engine is confined to `SimWorld` and `BaseLibrary`. The spec's `ILuaHost` abstraction is deferred until a second engine is actually needed.
