# Lua simulator: run a panel's Lua inside Runeforge (sub-project 3)

## Intent

Ascension's interactive panels (realm list, wardrobe, talents, store) build most of their art, text and layout from Lua. Runeforge imports their XML but cannot run the scripts, so such panels import as outlines. This sub-project embeds a Lua engine in Runeforge that runs a panel the way the 3.3.5a client does, against mocked character, realm and item data, so the panel appears as it does in game and can then be edited and exported.

Success means: (1) the panel looks and behaves like the game's, within the API Runeforge implements; (2) it is an editing tool, so the result is a normal Runeforge project that can be moved, restyled and exported; (3) the data a panel needs comes from a window where you enter or generate it.

Acceptance for the first milestone: the Ascension `RealmList` panel is imported from the client's files, run with generated realm data, and shows its realm cards with art and text; the same project exports as a Lua addon.

## Decisions (from the user)

- Run the Lua inside Runeforge. `Osso/wow-ui-sim` (Rust, retail/Forever/Mists) and `wowless/wowless` (Lua, headless FrameXML interpreter, elune Lua 5.1) are references for API behaviour and for conformance tests, not dependencies.
- This is an editing tool but must be accurate in game: 3.3.5a semantics, and APIs the client lacks must fail the way the client does.
- Panels depend on character data, realm information and similar; a data window lets the user enter or generate mocked data.
- Target client: Ascension's 3.3.5a UI, which adds retail-style mixins, `parentKey`, `C_*` namespaces and its own APIs.

## Architecture

A new assembly `Runeforge.Sim` (references `Runeforge.Core`, no Avalonia) with these units, each testable alone:

1. **LuaHost** wraps the Lua engine behind `ILuaHost` so the engine can be swapped. The first engine is MoonSharp (managed, already used for the export tests); a native Lua 5.1 binding is the planned upgrade if MoonSharp's 5.2 semantics or speed cause trouble. LuaHost adds the 5.1 and WoW base library the game provides: `unpack`, `setfenv`/`getfenv`, `table.getn`, `wipe`, `tinsert`/`tremove`, `strsplit`/`strjoin`/`strtrim`, `format`, `bit.*`, `date`/`time`/`GetTime`, `Mixin`/`CreateFromMixin`, `securecall`, and an error handler that reports a Lua traceback to the console.
2. **Widget model** is the live object graph: `SimFrame` and its region types (Frame, Button, CheckButton, EditBox, ScrollFrame, Slider, StatusBar, Model, Texture, FontString, Cooldown, MessageFrame). Methods are data-driven from a catalogue (name, widget types, argument checks, return values, `existsIn3_3_5`), generated from the wowless and wow-ui-sim API data and corrected against the client. A method the 3.3.5a client does not have raises "attempt to call method 'X' (a nil value)", which is how accuracy is enforced.
3. **Layout** resolves `SetPoint`/`SetAllPoints`/size to rectangles using the existing Runeforge geometry engine, so the simulator and the editor share one solver.
4. **Loader** reads a `.toc`, then each file in order from a file source (the client catalogue, a loose folder, a project). XML is instantiated at run time with the template expander semantics already in Core (inherits, `$parent` names, `parentKey`, `<Scripts>` handlers, mixins); Lua files run in the shared global environment. The client catalogue is extended to list `.lua` and `.toc` files, not only XML.
5. **Events and time**: `RegisterEvent`/`OnEvent`, `OnUpdate`, `C_Timer`, `After`, driven by a manual clock the UI steps or runs, so behaviour is deterministic.
6. **API layer**: Unit/Player APIs, realm and glue APIs (`GetRealmName`, realm list calls), items, appearances, quests, currency, plus `C_*` namespaces, each reading from the mock data store. Anything undefined resolves through the **absorber**: the call returns nil, never throws (unless strict mode is on), and is recorded with its arguments and call count.
7. **Mock data store** holds JSON documents (`player`, `realms`, `inventory`, `appearances`, ...). The API layer reads it; the data window edits it. Generators produce coherent data from a seed (a character of a chosen class, a realm set with populations and types, an inventory) so a panel can be shown quickly and the same data reproduced.
8. **Snapshot** converts the live frame tree into a `Project` (names, hierarchy, resolved anchors, size, visibility, strata and level, texture file, coordinates and colour, text, font, status bar values). The existing renderer, inspector and Lua exporter work on the snapshot unchanged.
9. **Editor integration**: a Simulation pane with Run, Reset, Step, Fire Event, and click-through (click a button to run its `OnClick`). A Data window edits the mock store and re-runs the panel on change. A Missing APIs list shows what the absorber caught, with a one-click way to add a mocked return value. A console runs Lua against the live sim.

### Layout edits and export

Moving or resizing a frame in the editor records an override keyed by frame name (an offset or size delta on the resolved result). The snapshot applies overrides last, and the export writes final geometry plus hooks. Re-running the panel keeps the overrides; changing the panel's own Lua can orphan them, and orphans are reported.

## Fidelity and conformance

- API existence is checked per method against the 3.3.5a catalogue; an Ascension extension profile adds the APIs Ascension's client provides.
- A **conformance suite** keeps a set of small fixture addons (frames, anchors, mixins, scripts, events, text and texture setters). Each runs in Runeforge and is compared with the recorded frame tree from `wow-ui-sim` for the subset of behaviour both define; differences are listed in `docs/SIM_CONFORMANCE.md` and either fixed or recorded as intentional (3.3.5a versus retail).
- The Lua exporter's output is run in the simulator as a round-trip regression: export, run, snapshot, compare to the source project.
- Where Ascension's own Lua is available (the client files), it is the primary fixture: RealmList first, then the Wardrobe.

## Sub-projects, in order

1. **Host and widgets**: LuaHost, base library, widget model and method catalogue, layout, snapshot; Lua-only fixtures; first conformance fixtures.
2. **Loader**: toc and XML instantiation with scripts and mixins; the catalogue lists `.lua` and `.toc`; RealmList loads without errors with the absorber on.
3. **Mock data**: data store, API layer, absorber, generators, Data window, Missing APIs list; RealmList shows generated realms.
4. **Editor**: Simulation pane, interaction, layout overrides, export with overrides; Wardrobe as the second panel.
5. **Hardening**: API coverage driven by the panels used, conformance report, performance.

Each sub-project gets its own plan; this spec covers the whole.

## Non-goals

Combat, networking, a real game world, protected-frame and taint enforcement, sound, and rendering 3D models (a Model frame shows a placeholder).

## Risks

- **Engine accuracy**: MoonSharp is Lua 5.2-like; string, integer and `%` behaviour are close to 5.1 but not identical. Mitigation: the `ILuaHost` seam, tests for the behaviours panels use, and a native 5.1 binding if needed.
- **API breadth**: Ascension panels call many `C_*` and custom APIs. Mitigation: the absorber plus the Missing APIs list make gaps visible and fixable per panel instead of fatal.
- **Layout parity**: panels rely on scripts that read sizes (`GetWidth`, `GetStringWidth`). Mitigation: shared solver; text measurement comes from the client fonts where available and a documented approximation otherwise.
- **Scale**: RealmList is 978 elements; the sim must load it in about a second.
