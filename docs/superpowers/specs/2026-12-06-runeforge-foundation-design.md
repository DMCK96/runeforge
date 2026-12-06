# Runeforge — Foundation (sub-project 1 of 5)

This spec lives temporarily in `wow-custom-ui` and moves into the Runeforge repository as its first commit. It supersedes the in-game builder direction of `2026-12-05-coa-ui-builder-design.md` for new work; the earlier plan's layout-model ideas (named layers, structure operations, anchor repair) are carried into this design.

## Intent

Runeforge is a desktop application for designing World of Warcraft 3.3.5a interface panels visually and exporting them as ordinary addons that load on any 3.3.5a client, with no server support required. It exposes everything the user can do through an MCP server so Claude (or any MCP client) can design alongside the user in the same open document, and it can return pictures of what it renders so a design can be checked against a reference image.

It is a one-time fork of `Hisha/FrameForge` (MIT, C# on .NET 10 and Avalonia 12): a GitHub fork under `DMCK96`, renamed, keeping upstream's history and MIT attribution, and not kept in sync afterwards. FrameForge already provides real WoW asset rendering (BLP and TGA read from a 3.3.5a client's MPQs), an anchor and geometry engine, a FrameXML importer, a FrameXML exporter, a BLP2/DXT5 encoder, the canvas, tree and inspector, and a headless screenshot smoke test. It has no undo, no command layer, no Lua export, no nine-slice, and no automation interface.

## Roadmap (each item gets its own spec, plan and build)

1. **Foundation** (this spec): the fork, the rename, a verified baseline, a document and command layer with undo and redo, and the project-format additions later work needs.
2. **Lua exporter**: a project becomes a plain addon (`.toc`, Lua, textures), tested by running the generated Lua against a mock of the WoW API.
3. **MCP server**: tools to read and edit the layer tree, list textures, export, and return PNGs of the canvas or a single layer.
4. **Widgets and nine-slice**: nine-slice and tiling, scroll lists with row templates, tabs, edit boxes, close buttons, model frames, preview states with sample data; acceptance is rebuilding the CoA Enchanting window against its mockup.
5. **FrameXML exporter**: the second export format on the same model, building on the exporter FrameForge already has.

Decisions already made for the whole product: behaviour is "layout plus named hooks" (the export contains a table of named frames and documented empty hook functions; show, hide, toggle, tab groups, hover and pressed states, and scroll lists are built in; a small built-in action vocabulary may come later); designs that have a server half are previewed with design-time sample data and states, not a live server.

## Goals of this sub-project

- A repository `DMCK96/runeforge` (local `E:\Repositories\runeforge`), forked from FrameForge with its history, `upstream` remote kept, MIT licence and copyright notice preserved, README and NOTICE crediting FrameForge.
- The solution, projects, namespaces, assembly names, window title, icons and documentation renamed from FrameForge to Runeforge, with project files still readable (see Project format).
- A baseline that is proven, not assumed: the solution builds, every upstream test passes, the headless smoke test passes, and the editor renders a real 3.3.5a client's art on this machine. The results are recorded in `docs/BASELINE.md`.
- A UI-free `Document` and command layer in `Runeforge.Core` through which every edit passes, with undo, redo and coalescing, usable from the UI today and from MCP tools tomorrow.
- Additive project-format keys for frame hooks and addon metadata, so the exporters have what they need.

## Non-goals

No exporter work (Lua or XML), no MCP, no new widget kinds, no nine-slice, no change to rendering. Those are sub-projects 2 to 5.

## Repository and rename

Created with `gh repo fork Hisha/FrameForge --fork-name runeforge --clone` into `E:\Repositories\runeforge` after this spec and the plan are approved. `origin` is `DMCK96/runeforge`, `upstream` is `Hisha/FrameForge` (read-only reference; never merged). Work happens on branches named `<type>/<short-name>` and reaches `main` through reviewed pull requests; nothing is pushed to `main` directly.

The rename covers solution and project names, root namespaces `FrameForge.*` to `Runeforge.*`, assembly name, window title, installer scripts, publish scripts, workflow names and documentation. `NOTICE` and the README state the origin and keep upstream's copyright line next to the MIT text. The rename is its own commit with no behaviour change, so it can be reviewed by its tests passing unchanged.

## Baseline (the first task, and a gate)

The machine has .NET SDKs 6, 8 and 11 and no 10; FrameForge targets .NET 10. The first task decides, with the user's approval of any install, between installing the .NET 10 SDK (preferred, since upstream targets it), or retargeting to an installed LTS if the code builds there unchanged. It then builds, runs the upstream tests and the smoke test, imports a real FrameXML file, and renders it against `E:\Games\World of Warcraft - Ascension` art, recording versions, test counts, timings and a screenshot path in `docs/BASELINE.md` (numbers produced by the commands, not typed by hand). If the baseline cannot be reached, or rendering is not faithful enough to build on, work stops and the decision to fork is revisited with the user.

## Document and command layer

Namespace `Runeforge.Core.Editing`, with no Avalonia or UI dependency, so it is testable and callable from another thread.

`Document` owns the current `Project`, an undo stack and a redo stack. Its surface:

- `Execute(ICommand) -> CommandResult`: validates, applies, records, raises `Changed`. A command that cannot apply returns a failure with a reason and changes nothing.
- `Undo()`, `Redo()`, `CanUndo`, `CanRedo`, `Version` (increases on every change), `Changed` event carrying a `ChangeSet` (frame names added, removed, changed, reordered; whether the selection-relevant structure changed).
- `BeginBatch(description)` and its disposal: commands executed inside become one undo step, for multi-step operations and later for MCP tools.
- Coalescing: a command may supply a coalesce key (a drag of one frame, typing in one field); consecutive commands with the same key, with no other command executed between them and outside any batch, merge into one undo step.
- Thread safety: `Execute`, `Undo`, `Redo` and reads of the current project are serialised, so the UI thread and an MCP thread can both use one document. `Changed` is raised on the calling thread; the UI marshals it.

Undo works by inverse patches, not whole-project snapshots: each command computes, before applying, the exact inverse (the prior state of every frame it touches, and the prior order and parent), and the history stores those patches. This keeps history small for large imports and gives each step an accurate description for menus and for MCP.

Commands (all in Core, all unit-tested, each applying to a named frame by name):

- Structure: `CreateFrame` (kind, name, parent, size, anchor), `DeleteFrame` (subtree; dependent anchors repaired), `RenameFrame` (updates every `parent` and `relativeTo` reference and any hook), `Reparent` (cycle refused; kinds that cannot hold children refused; offsets reset and anchors repaired), `Reorder` (forward, backward, to front, to back; the existing bring-forward semantics), `Duplicate` (subtree with unique names).
- Geometry: `SetAnchor`, `SetOffset`, `MoveBy`, `Resize`, plus the existing align and distribute operations routed through commands.
- Properties: `SetProperty` for text, texture, colour, font style, visibility and state membership, `SetHook`, `SetAddonMetadata`.

Rules enforced by commands, not by the UI: frame names are unique and match `[A-Za-z_][A-Za-z0-9_]*`; anchors always resolve (after any structural command, an anchor that is dangling or part of a cycle is re-anchored to its parent, as `FixAnchors` did in the in-game editor); imported and locked frames refuse edits with an explanation (upstream's lock and provenance behaviour is kept).

UI integration: the view models stop mutating `Project` directly and call the document. To make that impossible to regress, the mutable members of the model are `internal` to Core (with `InternalsVisibleTo` only for Core's tests), so a UI mutation does not compile. Ctrl+Z and Ctrl+Y and an Edit menu expose undo and redo with the step's description.

## Project format

`.fforge.json` version 1 is a flat `frames` array with `parent` by name and additive optional keys. Runeforge keeps that shape, so every upstream fixture still loads, and adds optional keys only: a per-frame `hook` (the base name of the hook functions the exporters will emit) and a project-level `addon` block (`title`, `version`, `author`, `interface`, `namespace`) used for the `.toc` and the Lua namespace. Writers omit default-valued keys, readers ignore unknown keys. New files are written with `format` `runeforge-project` and the file extension `.runeforge.json`; the reader accepts both format strings and both extensions, and a test round-trips every upstream fixture unchanged through load and save.

## Testing

- Every command: apply, then undo restores a byte-identical serialised project; redo reproduces the applied state byte for byte; a failing command changes nothing and leaves history untouched.
- Coalescing and batching: one undo step for a drag or a batch, separate steps otherwise.
- Rules: duplicate and invalid names refused; rename updates references; delete repairs dependent anchors; reparent refuses cycles and non-container kinds; locked and imported frames refuse edits.
- Concurrency: a stress test executing commands from two threads leaves a consistent document and a consistent history.
- Format: upstream fixtures load, new keys round-trip, unknown keys are ignored.
- Everything upstream already tests keeps passing unchanged, including the Desktop smoke test.
- The compile-time boundary (UI cannot mutate the model) is itself part of the test strategy; there is no runtime check to test.

## Acceptance

The solution builds on this machine; all upstream and new tests pass; the smoke test passes; a real FrameXML file imported, edited through the UI (move, resize, rename, reparent, reorder, delete, align) and then undone step by step returns to its original serialised form; and the baseline document records the numbers.

## Risks and open items

- Whether upstream's model is mutable or immutable is not known until the baseline task reads it; the inverse-patch design works for both, and the choice of internal setters versus records follows from what is found.
- .NET 10 is not installed here; the baseline task decides the install or retarget path with the user.
- A single maintainer's project may carry assumptions (import-first, locked Blizzard layers) that the authoring flows later need to relax; sub-project 1 only adds the command layer and does not change those behaviours.
- The repository's licence obligations are MIT only; keeping the copyright notice satisfies them, and a `NOTICE` file records the origin.
