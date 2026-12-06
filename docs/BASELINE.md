# Baseline

Recorded 2026-12-06 on the machine that builds Runeforge. Numbers come from the commands, not from memory.

- SDK: `dotnet --version` 10.0.404 (installed per user with the dotnet-install script into `~/.dotnet`; winget is unavailable here).
- Upstream commit forked from: `1ccb52244c0a` ("Moved to v0.3.2", `git log -1` on the fork's `main`).
- Build: `dotnet build FrameForge.slnx -c Release -m:2` succeeded with 0 warnings and 0 errors in 91 s.
- `BASELINE_CORE_TESTS` = 357 passed, 0 failed (`FrameForge.Core.Tests`).
- `BASELINE_DESKTOP_TESTS` = 219 passed, 0 failed (`FrameForge.Desktop.Tests`).
- Smoke test (`--smoke`, `FRAMEFORGE_SMOKE_OUT` set to a file path): `SMOKE_PASS` with 180 `SMOKE_OK` lines; the screenshot shows the wireframe canvas rendering.
- Real-client art: not yet confirmed by the user against `E:\Games\World of Warcraft - Ascension` (needs eyes on the running window).

## Finding fixed on the way

`TheEmbeddedFixtureIsStillTheRealFile` failed at first because `core.autocrlf=true` rewrote the fixture to CRLF and changed its SHA-256. A `.gitattributes` with `-text` for fixtures and examples fixes it; the first run had 356 of 357 passing.

## After the foundation

Recorded 2026-12-06 at the end of the foundation work: `dotnet build Runeforge.slnx -c Release -m:2` has 0 warnings; `Runeforge.Core.Tests` 497 passed (from 357); `Runeforge.Desktop.Tests` 236 passed (from 219); the smoke test passes (`SMOKE_PASS`).
