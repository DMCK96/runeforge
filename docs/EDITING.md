# Editing layer

Every change to a project goes through `Runeforge.Core.Editing.Document`. The editor UI uses it today; the MCP server (a later sub-project) will use the same types.

## Types

- `Document` holds the current immutable `Project`, an undo stack and a redo stack. History stores whole `Project` snapshots, which share every unchanged frame, and is capped at `Document.MaxHistory` (200) steps. All members are thread safe; `Changed` is raised on the calling thread after the lock is released.
- `ProjectCommand` is a record with a `Description`, an optional `CoalesceKey` and a pure `Apply(Project) -> Project`. A command that must refuse throws `CommandRejectedException` with the reason; `Document.Execute` turns that into a failed `CommandResult` and changes nothing.
- `Document.Execute(description, change, coalesceKey)` runs an ad-hoc change, which is how the view model records its edits.
- Consecutive executions with the same coalesce key, with nothing else executed between them and outside a batch, become one undo step (a drag, typing in one field).
- `Document.BeginBatch(description)` groups everything executed until it is disposed into one undo step. Undo and redo are refused while a batch is open.
- `Document.Reset(project)` replaces the project and clears history; a load does this, so undo never crosses a load.
- `ChangeSet` reports which frame names were added, removed, changed or reordered, and whether project metadata changed.

## Rules the commands enforce

- Frame names match `[A-Za-z_][A-Za-z0-9_]*` and are unique.
- Anchors always resolve: after a structural command, an anchor that points at a missing frame or forms a cycle is re-anchored to the frame's parent (`AnchorRepair`).
- Locked frames refuse edits; frames that use `SetAllPoints` refuse anchor, move and resize.
- `TEXTURE` and `FONTSTRING` frames cannot hold children.

## Commands

`CreateFrame`, `DeleteFrame` (subtree, or only the frame with `KeepChildren`), `RenameFrame` (rewrites every reference), `ReparentFrame`, `ReorderFrame`, `DuplicateFrame`, `SetAnchor`, `MoveFrameBy`, `ResizeFrame`, `SetVisible`, `SetTextureFile`, `SetTextLiteral`, `SetHook`, `SetAddonMetadata`.

## In the editor

`MainWindowViewModel` changes its project in exactly one method, `SetProject`. A non-null description records an undo step; null applies a project the document already holds (load, undo, redo). `ProjectFunnelAuditTests` scans the view model source and fails if any other method assigns `Project`, so a new edit cannot bypass undo.
