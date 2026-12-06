# CoA Enchanting window: Runeforge owns the layout

Design, 2026-12-06. Status: draft for review.

## Intent

The CoA Enchanting window (Workbench, Dissolve and Ledger tabs; `/coaworkbench`) works in game but is built by hand in Lua from stock templates and plain backdrops, and looks unlike Ascension's own panels. The owner wants to refine it and give it artwork in the style of Ascension's custom panels, editing it visually in Runeforge instead of in code.

- **Said by the owner:** the MVP is this window; realm cards come later. Runeforge becomes the layout owner (not only a previewer). The layout is exported as FrameXML XML with virtual templates.
- **Assumed:** the window's behaviour and its server protocol (`COAAFX`, `COADIS` addon messages) do not change. Art comes first from what the Ascension client already ships (atlases and frame kits), with new art only where nothing fits.
- **Success:** the window is a Runeforge project; its preview, with mock server data for each tab, shows the client's real art; export writes an XML layout and BLP art that the `CoAItemProbe` addon loads; the controllers keep only logic; in game the window matches the preview (checked by the owner; nothing here can be verified in game by the agent).

## Where things live

| Piece | Repository | Today |
| --- | --- | --- |
| Window and controllers | `fourtwentygames-coa-server`, branch `feat/coa-effect-engine`, `client/Interface/FrameXML/CoAEnchantingWindow.lua` (frame building, 840 lines), `CoAAffixWindow.lua` (Workbench logic, `COAAFX`), `CoADissolveWindow.lua` (Dissolve and Ledger logic, `COADIS`), `CoAEnchantFamilies.lua` | Installed as files listed in `Interface\AddOns\CoAItemProbe\CoAItemProbe.toc` by `tools/install_client_lua.py` |
| Tool | `runeforge`, branch `feat/sim-data-and-editor` | Lua simulator, editor, Lua addon exporter, BLP2/DXT5 texture export, FrameXML importer |

## Architecture

Four parts, each usable and testable on its own.

### 1. Simulating the window (Runeforge.Sim and the simulation session)

- **Local addon source.** A session can load an addon from a folder on disk (`CoAItemProbe` with its toc) on top of the client's base UI (FrameXML environment, as the RealmList run already does for GlueXML). Files in the folder win over the client's.
- **Opening the window.** Mock data gains `startup`: slash commands or Lua run after load (for this window `/coaworkbench`, then a tab switch). The simulator dispatches slash commands through `SlashCmdList` like the client.
- **Server messages.** Mock data gains `addonMessages`: a list of `{ prefix, message }` delivered as `CHAT_MSG_ADDON` with the player as sender, after startup. The generator writes a realistic set for both prefixes (`BEGIN/ITEM/HOLD/END/NAME`, `PREVIEW/LEDGER/TOTALS/MARK`). Messages the window sends (`SendAddonMessage`) are recorded and listed in the simulation window, so a missing reply is visible.
- **Bags and items.** Mock data gains `items` (entry, name, quality, icon, item level, required level) and `bags` (slots holding entries). `GetContainerNumSlots`, `GetContainerItemInfo`, `GetContainerItemLink`, `GetInventoryItemLink`, `GetItemInfo` and `GetItemIcon` read them. Unknown entries behave like an uncached item in the client (nil).
- **One preview per tab.** Each tab is a Runeforge design state: the session runs once per tab (startup selects it) and the editor's design-state picker shows Workbench, Dissolve or Ledger.

### 2. Templates in the project model (Runeforge.Core)

- `FrameDef` gains `Virtual` (a template, not drawn on its own unless previewed) and keeps `Inherits`. A virtual frame's subtree is its template body.
- **Template provenance.** Frames created by an inherited template (client or project) are marked `FromTemplate` in the snapshot (the simulator knows which children `CreateFrame(..., template)` and `inherits=` produced). The editor shows them greyed; the exporter does not write them, because the client recreates them from the template. Editing one creates an override on the instance, written as a child element keyed by `parentKey`.
- **Making a template.** "Make template from this frame" turns a selected subtree (an item row, an enchant card, a ledger line, a stat line) into a virtual frame named by the owner (for example `CoAEnchantingItemRowTemplate`) and removes the runtime copies of it from the window, keeping one preview instance.
- **Binding contract.** The project lists the names, `parentKey`s and template names the controllers look up (for example `CoAEnchantingFrame.Workbench.List`, `CoAEnchantingItemRowTemplate` with `.Icon`, `.Name`, `.Selected`). The editor flags a missing or renamed binding as an error before export, so a layout edit cannot silently break the Lua.

### 3. FrameXML export with virtual templates (Runeforge.Core.Export)

- New exporter: one `CoAEnchantingWindow.xml` per project: virtual templates first, then the window frame tree. Names, `parentKey`, `inherits`, size, anchors (relative to names or `$parent`), layers, textures, font strings, `<Scripts>` that call the controllers (`OnLoad`, `OnShow`), and state textures for buttons.
- **Atlases.** A texture using a client atlas keeps working outside Ascension's Lua: it is written as `file` plus `<TexCoords>` resolved from `AtlasInfo`, and the atlas name is kept in the project so a later export can switch to an `atlas` attribute if the client supports it in XML (to check during implementation against Ascension's own XML).
- **Owner art.** PNGs added in the editor are exported as BLP2/DXT5 (existing pipeline) under `Interface\AddOns\CoAItemProbe\Art\`, referenced by those paths.
- **Output.** Writes the XML and art into an output folder plus a toc line to add; it never edits the coa-server repository by itself.
- **Round trip.** Re-importing the exported XML with the existing FrameXML importer gives back the same project (names, templates, anchors, visuals). This is a test, not only a goal.

### 4. Controllers become logic-only (coa-server, `client/`)

- `CoAEnchantingWindow.lua` stops building frames. On load it finds `CoAEnchantingFrame` and its `parentKey` children, and creates rows and cards with `CreateFrame(type, nil, parent, "<Template>")`. Everything it looks up is in the binding contract.
- The window's tabs, list scrolling, search and confirm flow stay in Lua; only frame creation moves.
- `tools/install_client_lua.py` installs the XML and art and adds them to the toc before the Lua files.
- The existing Python tests in `client/` (`test_enchanting_window.py` and the others) are updated to load the XML-created frames; they keep testing behaviour, not pixels.
- This part follows coa-server's own workflow (branch from `origin/main`, its verification rules, PR) and is done after parts 1 to 3.

## Art direction

Built on the kits Ascension's Descension panels use most (counted over `Interface\AddOns\Descension*` on 2026-12-06 with `--inherits-game-ui`): `NineSlicePanelTemplate2` for the frame and insets, `SharedButtonTemplate` / `StandardButtonTemplate` for buttons, `BorderIconTemplate` for item and enchant icons, `SearchBoxTemplate`, and the `StandardProportionalScrollListTemplate` / `ScrollListItemTemplate` lists. The garbled strip at the bottom of today's window comes from `ButtonFrameTemplate`'s button bar; the new frame does not inherit it. New art (a header crest, tab art, a dust/vellum currency strip) is drawn only where no client art fits, and is listed in the project as owner art.

## Data flow

Mock data (JSON, edited in the simulation window) → simulator runs the client's FrameXML environment plus the local addon, delivers startup commands, addon messages and bag contents → snapshot per tab → Runeforge project (templates, bindings, design states) → owner edits → FrameXML exporter → XML plus BLP art → installed into `CoAItemProbe` → controllers bind by name and `parentKey`.

## Error handling

- Simulation: Lua errors, missing APIs and messages sent without a reply are listed per tab, as for the RealmList.
- Export refuses (error diagnostic) when a binding is missing, a template name is reused, a name collides with a client global, or owner art is missing; warnings for atlases that could not be resolved.
- The exporter never overwrites the client or the coa-server checkout; it writes to the chosen output folder.

## Testing

- Sim: unit tests for addon messages, slash commands, bag APIs, local addon loading, template provenance.
- Core: virtual frames in the model and codec; XML export golden files; export then import round trip; binding validation.
- Desktop: design state per tab; "make template" command with undo.
- coa-server: the existing `client/test_*.py` suites pass against the XML layout; `tools/install_client_lua.py` dry run lists the new files.
- In game: the owner opens `/coaworkbench` and compares each tab with the preview.

## Out of scope for the MVP

Realm cards and the RealmList (findings kept in `coa-research/docs/client/realm-list-panel.md`); patch MPQ writing; changes to the server protocol; generic Lua-to-XML conversion of other panels.

## Open points for implementation

- Whether Ascension's XML accepts an `atlas` attribute on textures (check Descension XML; fall back to file plus coordinates).
- How the simulator marks template provenance for frames created by Lua mixins inside templates (the ThreeSlice button's `Controller` child, for example).
