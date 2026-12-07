# CoA Enchanting window

The CoA Enchanting window (Workbench, Dissolve and Ledger tabs) is built in Lua by the `CoAItemProbe` addon of the CoA server (`client/Interface/FrameXML` on branch `feat/coa-effect-engine`). This folder is the Runeforge side of editing its layout.

## Files

- `data.json`: the mock data the window is run with. It was written by `Runeforge --mock-data enchanting data.json`; edit it and run again. Keys the window reads: `startup` (slash commands or Lua run after the addon loads), `tabs` (`id`, `name` and `startup` for each tab, which becomes one design state), `addonMessages` (the server's `COAAFX` and `COADIS` replies, delivered as `CHAT_MSG_ADDON`), `items`, `bags`, `equipped` and `spells` (what `GetItemInfo`, `GetContainerItemLink`, `GetInventoryItemLink` and `GetSpellInfo` answer), `player` and `globals`.
- `CoAEnchantingWindow.runeforge.json`: the window as the simulator built it, three tabs, 335 frames, 173 of them made by stock templates (locked in the editor, because the client recreates them).

## Run it

```
Runeforge --simulate-addon "<client folder>" "<folder with CoAItemProbe.toc and the Lua files>" CoAItemProbe.toc data.json out.runeforge.json
```

Use `-` for the client folder to run without the client's base UI (the window needs it), and `-` for the data file to use the built-in Enchanting data. In the editor, the **Addon** button asks for the addon folder and does the same with the built-in data.

## Edit it

1. Pick the **Design state** (Workbench, Dissolve, Ledger) to see that tab.
2. The window has no `parentKey`s yet: it keeps its parts in Lua tables (`frame.header`, `parts.list`). Give the frames the code needs a key with **Addon layout > Set parentKey**, and list the paths the code looks up (for example `CoAEnchantingFrame.Workbench.List`) under **Bindings**. Export refuses while a binding does not resolve.
3. Select an item row, an enchant card or a ledger line and use **Make template** (name it, and list the runtime copies of it to remove). The template is exported as a `virtual="true"` element, and the instance inherits it.

## Export it

**Export > WoW 3.3.5a - Addon layout** (or `Runeforge --export-framexml <project> <out folder> CoAItemProbe CoAEnchantingWindow.xml`) writes the XML, your art as BLP under `Art/`, and `toc-lines.txt`.

The exported XML must not be installed next to the current `CoAEnchantingWindow.lua`: that file still creates the same frames in code, so they would exist twice. The controllers have to be switched to look the frames up by `parentKey` first; that is a separate change in the CoA server repository.

## Estimates

Text sizes are estimated (the editor has no client font metrics), so tab widths and anything sized by text can differ from the game by a few pixels.
