# Lua simulator, stage 1: host and widgets

Spec: docs/superpowers/specs/2026-12-06-lua-simulator-design.md (approved). Executed natively; tests first.

1. **Host and base library**: `Runeforge.Sim` assembly, `ILuaHost` + MoonSharp host, WoW base library (strsplit, strjoin, strtrim, wipe, tinsert, tremove, unpack, format, bit, Mixin, CreateFromMixin, GetTime), error capture with tracebacks.
2. **Widget model**: `SimWorld`, `SimObject`, frames and regions as Lua tables backed by C# objects; `CreateFrame`, `_G` names, parent/child, `CreateTexture`, `CreateFontString`, `parentKey`-style table fields, `UIParent`.
3. **Geometry methods and layout**: size, `SetPoint`/`ClearAllPoints`/`SetAllPoints`/`GetPoint`, show/hide, alpha, strata, level, `GetLeft`/`GetWidth`/... from the shared layout solver.
4. **Region and widget methods**: texture, fontstring, button, statusbar, editbox basics with a method catalogue; methods 3.3.5a lacks (`SetSize`, `SetShown`, ...) stay undefined.
5. **Scripts, events, time**: `SetScript`/`HookScript`/`GetScript`, `RegisterEvent`/`FireEvent`, `OnShow`/`OnHide`/`OnUpdate`, manual clock.
6. **Snapshot**: `SimWorld.Snapshot()` returns a `Project`; the Lua exporter round trip.
7. **Conformance fixtures** and docs (`docs/SIM_CONFORMANCE.md`).
