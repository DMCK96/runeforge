# Lua simulator: conformance

`Runeforge.Sim` runs a panel's Lua against a model of the 3.3.5a frame API. This page says what is modelled, how it is checked, and what is still unverified.

## Stage 1 coverage

- **Lua base library**: `strsplit`, `strjoin`, `strtrim`, `wipe`, `tinsert`, `tremove`, `unpack`, `format`, the `str*` and math aliases, `bit`, `Mixin`, `CreateFromMixin`, `securecall`, `GetTime`, `GetScreenWidth/Height`, `print` (to the console).
- **Frames**: `Frame`, `Button`, `CheckButton`, `StatusBar`, `Slider`, `EditBox`, `ScrollFrame`, `Model`, `Cooldown`, `MessageFrame`, with regions `Texture` and `FontString`.
- **Methods**: names, parents, size, anchors (`SetPoint` in every argument form, `GetPoint`, `ClearAllPoints`, `SetAllPoints`), show/hide with `OnShow`/`OnHide`, visibility through the parent chain, alpha, strata, level, id, mouse flag, scripts (`SetScript`, `HookScript`, `GetScript`, `HasScript`), events (`RegisterEvent`, `FireEvent`), `OnUpdate` on a manual clock, layout getters (`GetLeft` .. `GetCenter`) from the shared Runeforge solver, texture, font string, button, status bar and edit box setters and getters.
- **Accuracy rule**: a method the 3.3.5a client does not have is not defined, so `SetSize`, `SetShown`, `SetEnabled` and similar fail with `attempt to call method 'X' (a nil value)` as in game. Regions cannot be reparented to nil.
- **Snapshot**: `SimWorld.Snapshot()` produces a Runeforge `Project` (hierarchy, resolved anchors, sizes, visibility, strata, level, texture, text, status bar values). The Lua exporter's output, run in a new simulator, rebuilds the same tree (`SnapshotTests`).

## How it is checked

- `tests/Runeforge.Sim.Tests` runs Lua fixtures and asserts on the recorded tree, getters and event order.
- The round trip above runs the exporter's generated addon through the simulator.

## Not yet verified

- **Comparison with `wow-ui-sim`.** The reference simulator is not part of the build (it is a Rust program for retail, Forever and Mists). The plan is to run the same fixture addons there and diff the frame trees for the behaviour both define; until that is done, expectations come from the 3.3.5a API as documented and from the client's own Lua. Differences will be listed here, each marked fixed or intentional.
- **Text measurement.** `GetStringWidth` is an approximation (half the font size per character) until real client font metrics are used.
- **Method coverage.** Methods that exist in 3.3.5a but are not modelled are either no-op stubs (`SetMovable`, `SetBackdrop`, ...) or absent; the Missing APIs list (stage 3) will report what panels need.
- **Engine.** MoonSharp is Lua 5.2-like; behaviours panels depend on are tested, and the engine is confined to `SimWorld` and `BaseLibrary`. The spec's `ILuaHost` abstraction is deferred until a second engine is actually needed.
