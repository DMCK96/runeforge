# CoA Enchanting Window Layout Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Runeforge can run the CoA Enchanting window with mock server data, hold it as a project with virtual templates and bindings, and export it as FrameXML XML plus BLP art that the `CoAItemProbe` addon loads.

**Architecture:** The simulator gains the inputs the window needs (slash commands, addon messages, bags and items) and records which frames came from templates. The core model gains virtual frames, template provenance and a binding contract. A new FrameXML exporter writes templates and the window; the existing importer reads it back. The desktop app wires a local addon folder into a simulation session with one design state per tab, and adds the export.

**Tech Stack:** C# / .NET 10, Avalonia, MoonSharp, xUnit. Build and tests: `dotnet build Runeforge.slnx -c Release -m:2`, `dotnet test tests/<Project> -c Release`. Set `PATH` and `DOTNET_ROOT` to `~/.dotnet` first.

**Spec:** `docs/superpowers/specs/2026-12-06-coa-enchanting-window-layout-design.md`. This plan covers parts 1 to 3 of the spec. Part 4 (the coa-server controllers) is a separate plan in that repository once this ships.

**Deferred from the spec:** editing a frame that came from a template (writing it back as an override child keyed by `parentKey`) is not in this plan; such frames are shown greyed and locked (Task 11). Everything else in parts 1 to 3 has a task.

## Global Constraints

- One working branch: `feat/coa-enchanting-window`. Commit after each task.
- Comments and doc comments follow the repository's existing density (XML doc summaries on public types and non-obvious members).
- Version lives only in `Directory.Build.props`; a delivered Windows build gets a new version, never a reused one (`scripts/publish-win.ps1` refuses to rebuild an existing zip).
- The simulator behaves like the 3.3.5a client: predicates return `1` or `nil`; methods absent in the client stay undefined.
- Exported XML uses the FrameXML namespace `http://www.blizzard.com/wow/ui/` and only attributes the 3.3.5a/Ascension client reads. Ascension's own XML has no `atlas` attribute (checked 2026-12-06 with `--grep-game-ui ' atlas="'`: 0 hits), so atlases export as `file` plus `<TexCoords>`.
- Owner art exports as BLP2/DXT5 under `Interface\AddOns\CoAItemProbe\Art\` through the existing `Blp2Dxt5Converter`.
- The exporter writes only into a chosen output folder; it never writes into a client install or the coa-server checkout.

## Review Focus

- A mock `addonMessages` entry with a prefix nothing listens for: delivered without error, nothing changes (Task 1 test `MessagesForAnotherPrefixAreDeliveredAndIgnored`).
- A slash command typed in a different case (`/CoAWorkbench`): the client matches commands case-insensitively, so it runs (Task 2 test `SlashCommandsMatchCaseInsensitively`).
- A bag slot that names an entry missing from `items`: behaves like an uncached item, `GetItemInfo` returns nil and nothing throws (Task 3 test `AnItemMissingFromTheMockDataIsUncached`).
- A binding path whose middle segment is a frame without a `parentKey`: reported as missing, not silently matched by name (Task 6 test `BindingsFollowParentKeysOnly`).
- Two virtual templates with the same name, or a template name that is a client global such as `GameFontNormal`: export refuses with an error diagnostic (Task 8 test `ATemplateNameUsedTwiceOrTakenByTheClientIsRefused`).

---

### Task 1: Addon messages in the simulator

**Files:**
- Modify: `src/Runeforge.Sim/SimWorld.cs` (new public members), `src/Runeforge.Sim/ApiLibrary.cs` (`SendAddonMessage`)
- Test: `tests/Runeforge.Sim.Tests/AddonMessageTests.cs` (new)

**Interfaces:**
- Produces: `public sealed record SentAddonMessage(string Prefix, string Message, string Channel, string? Target);` in `Runeforge.Sim`
- Produces: `SimWorld.SentAddonMessages : List<SentAddonMessage>`
- Produces: `SimWorld.DeliverAddonMessages()`: delivers every `addonMessages` entry of `Data`, in order

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

public class AddonMessageTests
{
    private static SimWorld World(string json)
    {
        var world = new SimWorld(null, SimProfile.Ascension) { Data = MockData.FromJson(json) };
        Assert.True(world.Run("""
            GOT = ""
            local f = CreateFrame("Frame")
            f:RegisterEvent("CHAT_MSG_ADDON")
            f:SetScript("OnEvent", function(_, event, prefix, message, channel, sender)
              GOT = GOT .. prefix .. "|" .. message .. "|" .. channel .. "|" .. sender .. ";"
            end)
            """), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void MockMessagesAreDeliveredInOrderFromThePlayer()
    {
        var world = World("""
            {"player":{"name":"Fenwick"},
             "addonMessages":[{"prefix":"COAAFX","message":"BEGIN"},{"prefix":"COAAFX","message":"HOLD 12 3"}]}
            """);

        world.DeliverAddonMessages();

        Assert.Equal("COAAFX|BEGIN|WHISPER|Fenwick;COAAFX|HOLD 12 3|WHISPER|Fenwick;", world.GlobalString("GOT"));
    }

    [Fact]
    public void MessagesForAnotherPrefixAreDeliveredAndIgnored()
    {
        var world = World("""{"player":{"name":"A"},"addonMessages":[{"prefix":"OTHER","message":"x"}]}""");

        world.DeliverAddonMessages();

        Assert.Empty(world.Errors);
        Assert.Equal("OTHER|x|WHISPER|A;", world.GlobalString("GOT"));
    }

    [Fact]
    public void MessagesThePanelSendsAreRecorded()
    {
        var world = new SimWorld(null, SimProfile.Ascension);

        Assert.True(world.Run("""SendAddonMessage("COAAFX", "LIST", "WHISPER", UnitName("player"))"""), string.Join("; ", world.Errors));

        var sent = Assert.Single(world.SentAddonMessages);
        Assert.Equal(new SentAddonMessage("COAAFX", "LIST", "WHISPER", world.Data.GetString("player.name")), sent);
    }

    [Fact]
    public void NoMessagesIsNotAnError()
    {
        var world = World("""{"player":{"name":"A"}}""");

        world.DeliverAddonMessages();

        Assert.Empty(world.Errors);
        Assert.Equal("", world.GlobalString("GOT"));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release --filter AddonMessageTests`
Expected: build error, `SentAddonMessage` and `DeliverAddonMessages` do not exist.

- [ ] **Step 3: Implement**

`DeliverAddonMessages` reads `Data.GetArray("addonMessages")`; for each object with string `prefix` and `message` it calls `FireEvent("CHAT_MSG_ADDON", prefix, message, "WHISPER", <player name>)`, where the player name is `Data.GetString("player.name")` (the same value `UnitName("player")` returns). Entries missing either field are skipped. `SendAddonMessage(prefix, message, channel, target)` is a Lua global installed by `ApiLibrary` that appends a `SentAddonMessage` (target may be nil) and returns nothing; it does not echo the message back (the server answers, not the client).

- [ ] **Step 4: Run the tests**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Sim/SimWorld.cs src/Runeforge.Sim/ApiLibrary.cs tests/Runeforge.Sim.Tests/AddonMessageTests.cs
git commit -m "feat(sim): mock addon messages are delivered and messages the panel sends are recorded"
```

### Task 2: Slash commands and startup actions

**Files:**
- Modify: `src/Runeforge.Sim/SimWorld.cs`
- Test: `tests/Runeforge.Sim.Tests/SlashCommandTests.cs` (new)

**Interfaces:**
- Produces: `bool SimWorld.RunSlashCommand(string line)`: true when a registered command ran
- Produces: `void SimWorld.RunStartup()`: runs every `startup` entry of `Data`

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

public class SlashCommandTests
{
    private static SimWorld WithCommand()
    {
        var world = new SimWorld(null, SimProfile.Ascension);
        Assert.True(world.Run("""
            SLASH_COAWORKBENCH1 = "/coaworkbench"
            SLASH_COAWORKBENCH2 = "/cwb"
            SlashCmdList = SlashCmdList or {}
            SlashCmdList["COAWORKBENCH"] = function(rest) RAN = (RAN or "") .. "[" .. rest .. "]" end
            """), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void ACommandRunsWithTheRestOfTheLine()
    {
        var world = WithCommand();

        Assert.True(world.RunSlashCommand("/coaworkbench dissolve now"));
        Assert.True(world.RunSlashCommand("/cwb"));

        Assert.Equal("[dissolve now][]", world.GlobalString("RAN"));
    }

    [Fact]
    public void SlashCommandsMatchCaseInsensitively()
    {
        var world = WithCommand();

        Assert.True(world.RunSlashCommand("/CoAWorkbench"));

        Assert.Equal("[]", world.GlobalString("RAN"));
    }

    [Fact]
    public void AnUnknownCommandIsReportedNotThrown()
    {
        var world = WithCommand();

        Assert.False(world.RunSlashCommand("/nothing"));

        Assert.Contains(world.Errors, e => e.Contains("/nothing"));
    }

    [Fact]
    public void StartupRunsSlashCommandsAndLuaInOrder()
    {
        var world = WithCommand();
        world.Data = MockData.FromJson("""{"startup":["/coaworkbench a","AFTER = RAN .. '!'"]}""");

        world.RunStartup();

        Assert.Equal("[a]!", world.GlobalString("AFTER"));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release --filter SlashCommandTests`
Expected: build error, `RunSlashCommand` does not exist.

- [ ] **Step 3: Implement**

`RunSlashCommand` splits the line at the first space into command and rest (rest trimmed, empty when absent). It scans Lua globals whose names match `SLASH_<KEY><digits>` and whose string value equals the command ignoring case; the first match's `KEY` selects `SlashCmdList[KEY]`, which is called with the rest. Errors from the handler are recorded like script errors (prefix `slash /command:`). With no match it records `unknown slash command <command>` and returns false. `RunStartup` reads `Data.GetArray("startup")`; strings starting with `/` go to `RunSlashCommand`, any other string goes to `Run(text, "startup")`.

- [ ] **Step 4: Run the tests**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Sim/SimWorld.cs tests/Runeforge.Sim.Tests/SlashCommandTests.cs
git commit -m "feat(sim): slash commands and startup actions from the mock data"
```

### Task 3: Bags, equipment, items and spells from mock data

**Files:**
- Modify: `src/Runeforge.Sim/ApiLibrary.cs`, `src/Runeforge.Sim/MockGenerators.cs`
- Test: `tests/Runeforge.Sim.Tests/ItemApiTests.cs` (new)

**Interfaces:**
- Produces Lua globals: `GetContainerNumSlots(bag)`, `GetContainerItemLink(bag, slot)`, `GetInventoryItemLink(unit, slot)`, `GetItemInfo(entryOrLink)`, `GetItemIcon(entry)`, `GetSpellInfo(id)`
- Produces: `MockGenerators.Enchanting(int seed = 1) : MockData`, a data set for the Enchanting window (items, bags, equipped, spells, `COAAFX`/`COADIS` messages, startup `/coaworkbench`)
- Mock data shape (verbatim keys): `items: [{ "entry", "name", "quality", "itemLevel", "requiredLevel", "icon", "equipLoc" }]`, `bags: { "0": [entry or 0 per slot], ... }`, `equipped: { "<slot>": entry }`, `spells: [{ "id", "name", "icon" }]`

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

public class ItemApiTests
{
    private const string Data = """
        {"items":[{"entry":100,"name":"Blade","quality":3,"itemLevel":60,"requiredLevel":55,"icon":"Interface\\Icons\\Sword","equipLoc":"INVTYPE_WEAPON"}],
         "bags":{"0":[0,100],"1":[]},
         "equipped":{"16":100},
         "spells":[{"id":14530100,"name":"Scroll","icon":"Interface\\Icons\\Scroll"}]}
        """;

    private static SimWorld World(string code)
    {
        var world = new SimWorld(null, SimProfile.Ascension) { Data = MockData.FromJson(Data) };
        Assert.True(world.Run(code), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void BagsReportTheirSlotsAndLinks()
    {
        var world = World("""
            N0, N1, N9 = GetContainerNumSlots(0), GetContainerNumSlots(1), GetContainerNumSlots(9)
            EMPTY = tostring(GetContainerItemLink(0, 1))
            LINK = GetContainerItemLink(0, 2)
            WORN = GetInventoryItemLink("player", 16)
            """);

        Assert.Equal("2", world.GlobalString("N0"));
        Assert.Equal("0", world.GlobalString("N1"));
        Assert.Equal("0", world.GlobalString("N9"));
        Assert.Equal("nil", world.GlobalString("EMPTY"));
        Assert.Equal("|cff0070dd|Hitem:100:0:0:0:0:0:0:0:0|h[Blade]|h|r", world.GlobalString("LINK"));
        Assert.Equal(world.GlobalString("LINK"), world.GlobalString("WORN"));
    }

    [Fact]
    public void ItemInfoReadsByEntryOrLink()
    {
        var world = World("""
            local name, link, quality, ilvl, req, _, _, _, equipLoc, icon = GetItemInfo(100)
            A = table.concat({ name, quality, ilvl, req, equipLoc, icon }, ",")
            B = (GetItemInfo(GetContainerItemLink(0, 2)))
            ICON = GetItemIcon(100)
            """);

        Assert.Equal(@"Blade,3,60,55,INVTYPE_WEAPON,Interface\Icons\Sword", world.GlobalString("A"));
        Assert.Equal("Blade", world.GlobalString("B"));
        Assert.Equal(@"Interface\Icons\Sword", world.GlobalString("ICON"));
    }

    [Fact]
    public void AnItemMissingFromTheMockDataIsUncached()
    {
        var world = World("""
            A = tostring(GetItemInfo(999))
            B = tostring(GetItemIcon(999))
            """);

        Assert.Equal("nil", world.GlobalString("A"));
        Assert.Equal("nil", world.GlobalString("B"));
        Assert.Empty(world.Errors);
    }

    [Fact]
    public void SpellInfoReturnsNameRankAndIcon()
    {
        var world = World("""
            local name, rank, icon = GetSpellInfo(14530100)
            S = name .. "|" .. rank .. "|" .. icon
            NONE = tostring(GetSpellInfo(1))
            """);

        Assert.Equal(@"Scroll||Interface\Icons\Scroll", world.GlobalString("S"));
        Assert.Equal("nil", world.GlobalString("NONE"));
    }

    [Fact]
    public void TheEnchantingDataSetOpensTheWorkbenchAndFillsBothPrefixes()
    {
        var data = MockGenerators.Enchanting();

        Assert.Equal("/coaworkbench", data.GetArray("startup")![0]!.GetValue<string>());
        var prefixes = data.GetArray("addonMessages")!.Select(m => m!["prefix"]!.GetValue<string>()).ToHashSet();
        Assert.Contains("COAAFX", prefixes);
        Assert.Contains("COADIS", prefixes);
        Assert.NotEmpty(data.GetArray("items")!);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release --filter ItemApiTests`
Expected: failures (the globals are missing; `MockGenerators.Enchanting` does not exist).

- [ ] **Step 3: Implement**

Read data at call time (as the other APIs do). Item link format verbatim: `|cff<rrggbb>|Hitem:<entry>:0:0:0:0:0:0:0:0|h[<name>]|h|r`, with quality colours 0 `9d9d9d`, 1 `ffffff`, 2 `1eff00`, 3 `0070dd`, 4 `a335ee`, 5 `ff8000`, 6 and 7 `e6cc80`. `GetItemInfo` accepts a number, a numeric string or a link (entry parsed from `item:<entry>`); returns name, link, quality, itemLevel, requiredLevel, type `""`, subtype `""`, stack `1`, equipLoc, icon, sell price `0`; nil when the entry is not in `items`. Bag slots holding `0` or a missing entry return nil links. `GetContainerNumSlots` of an absent bag is 0. `GetInventoryItemLink` reads `equipped["<slot>"]` and only for unit `player`. `GetSpellInfo` returns name, rank `""`, icon, then `0, 0, 0` for cost, funnel and power type; nil for unknown ids. `MockGenerators.Enchanting(seed)` builds: player (as `Default`), six items of qualities 2 to 4 with enchant-like names, a backpack holding four of them, two equipped, the Aether Dust (14520000) and Enchanting Vellum (14520002) items, three spells in the 14530100 range, startup `["/coaworkbench"]`, and addon messages: `COAAFX` `BEGIN`, two `ITEM <ref> <entry> <max> <lines> <name>` lines, `HOLD <dust> <vellum>`, `END`, `NAME` lines for each enchant id used; `COADIS` `LEDGER_RESET`, a `LEDGER` line, `TOTALS`, one `PREVIEW`. Message bodies follow the parsers in coa-server `client/Interface/FrameXML/CoAAffixWindow.lua` and `CoADissolveWindow.lua` (branch `feat/coa-effect-engine`); read them there and copy the formats exactly, including the `<lines>` encoding `parseLines` expects.

- [ ] **Step 4: Run the tests**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Sim/ApiLibrary.cs src/Runeforge.Sim/MockGenerators.cs tests/Runeforge.Sim.Tests/ItemApiTests.cs
git commit -m "feat(sim): bag, equipment, item and spell APIs from mock data, and an Enchanting window data set"
```

### Task 4: Virtual frames and template provenance in the model

**Files:**
- Modify: `src/Runeforge.Core/Models/FrameDef.cs`, `src/Runeforge.Core/Serialization/ProjectCodec.cs`
- Test: `tests/Runeforge.Core.Tests/SerializationTests.cs` (add tests)

**Interfaces:**
- Produces: `FrameDef.Virtual : bool` (a template definition, not part of the drawn window)
- Produces: `FrameDef.FromTemplate : bool` (created by an inherited template; the client recreates it)

- [ ] **Step 1: Write the failing tests** (append to `SerializationTests`)

```csharp
    [Fact]
    public void VirtualAndTemplateFlagsRoundTripAndAreOmittedWhenFalse()
    {
        var project = new Project
        {
            Name = "t",
            Frames =
            [
                new FrameDef { Name = "RowTemplate", Virtual = true },
                new FrameDef { Name = "RowTemplate.Icon", Parent = "RowTemplate", ParentKey = "Icon", Kind = FrameKind.TEXTURE },
                new FrameDef { Name = "Row1", Inherits = "RowTemplate" },
                new FrameDef { Name = "Row1.Icon", Parent = "Row1", ParentKey = "Icon", Kind = FrameKind.TEXTURE, FromTemplate = true },
            ],
        };

        var text = ProjectCodec.Serialize(project);
        var parsed = ProjectCodec.Parse(text);

        Assert.True(parsed.Project!.Find("RowTemplate")!.Virtual);
        Assert.True(parsed.Project.Find("Row1.Icon")!.FromTemplate);
        Assert.False(parsed.Project.Find("Row1")!.Virtual);
        Assert.Equal(project, parsed.Project);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "\"virtual\""));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "\"fromTemplate\""));
    }
```

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter VirtualAndTemplateFlags`
Expected: build error, `Virtual` is not a member of `FrameDef`.

- [ ] **Step 3: Implement**

Add both init-only properties (default false) with doc summaries. The codec writes `"virtual": true` and `"fromTemplate": true` only when true and reads them as optional booleans (absent = false); the project format version stays 1 because older files simply lack the keys. Layout and rendering ignore virtual frames and their descendants: `LayoutResolver.Resolve` excludes them from `Rects` and `PaintOrder` (add that behaviour and a test `VirtualFramesAreNotLaidOutOrPainted` in `GeometryTests` asserting a virtual frame and its child are absent from `ComputePaintOrder` and `Resolve(...).Rects`).

- [ ] **Step 4: Run the Core tests**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Models/FrameDef.cs src/Runeforge.Core/Serialization/ProjectCodec.cs src/Runeforge.Core/Geometry/LayoutResolver.cs tests/Runeforge.Core.Tests/SerializationTests.cs tests/Runeforge.Core.Tests/GeometryTests.cs
git commit -m "feat(core): virtual frames and template provenance in the project model"
```

### Task 5: The simulator records which frames a template made

**Files:**
- Modify: `src/Runeforge.Core/Import/TemplateExpander.cs` (optional marking of merged elements), `src/Runeforge.Sim/SimObject.cs`, `src/Runeforge.Sim/SimWorld.Loader.cs`, `src/Runeforge.Sim/SimWorld.cs`, `src/Runeforge.Sim/Snapshot.cs`
- Test: `tests/Runeforge.Sim.Tests/TemplateProvenanceTests.cs` (new)

**Interfaces:**
- Consumes: `FrameDef.FromTemplate` (Task 4)
- Produces: `SimObject.TemplateOwner : SimObject?`, the instance whose inherited template created this object (null for frames written in the instance itself or created by the panel's own code)
- Produces: `TemplateExpander.Expand(XElement root, Func<string, XElement?>? external, bool markInherited)`; with `markInherited` true every element copied from a template body carries attribute `runeforgeTemplate="<template name>"`; the existing two-argument overload keeps today's behaviour

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Sim.Tests;

public class TemplateProvenanceTests
{
    private const string Ui = "<Ui xmlns=\"http://www.blizzard.com/wow/ui/\">";

    private static SimWorld Load(string xml)
    {
        var world = new SimWorld { Files = new DictionaryFileSource().Add("P.xml", Ui + xml + "</Ui>") };
        Assert.True(world.LoadFile("P.xml"), string.Join("; ", world.Errors));
        return world;
    }

    [Fact]
    public void ChildrenFromAnInheritedTemplateAreMarkedAndTheInstancesOwnAreNot()
    {
        var world = Load("""
            <Button name="RowTemplate" virtual="true">
              <Layers><Layer><Texture parentKey="Icon"/></Layer></Layers>
              <Scripts><OnLoad>self.Made = self:CreateTexture()</OnLoad></Scripts>
            </Button>
            <Button name="Row" inherits="RowTemplate" parent="UIParent">
              <Layers><Layer><FontString parentKey="Extra"/></Layer></Layers>
            </Button>
            """);
        Assert.True(world.Run("ICON, MADE, EXTRA = Row.Icon, Row.Made, Row.Extra"));

        var row = world.Find("Row")!;
        Assert.Null(row.TemplateOwner);
        Assert.Same(row, world.Resolve(world.Global("ICON")).TemplateOwner);
        Assert.Same(row, world.Resolve(world.Global("MADE")).TemplateOwner);
        Assert.Null(world.Resolve(world.Global("EXTRA")).TemplateOwner);
    }

    [Fact]
    public void CreateFrameWithATemplateMarksWhatTheTemplateMade()
    {
        var world = Load("""<Frame name="CardTemplate" virtual="true"><Frames><Button parentKey="Go"/></Frames></Frame>""");

        Assert.True(world.Run("""
            CARD = CreateFrame("Frame", "Card", UIParent, "CardTemplate")
            GO = CARD.Go
            MINE = CARD:CreateTexture()
            """), string.Join("; ", world.Errors));

        var card = world.Find("Card")!;
        Assert.Same(card, world.Resolve(world.Global("GO")).TemplateOwner);
        Assert.Null(world.Resolve(world.Global("MINE")).TemplateOwner);
    }

    [Fact]
    public void TheSnapshotCarriesFromTemplate()
    {
        var world = Load("""
            <Frame name="T" virtual="true"><Layers><Layer><Texture parentKey="Bg"/></Layer></Layers></Frame>
            <Frame name="Inst" inherits="T" parent="UIParent"><Size x="10" y="10"/></Frame>
            """);

        var project = world.Snapshot(0);

        Assert.False(project.Find("Inst")!.FromTemplate);
        Assert.Contains(project.Frames, f => f.Parent == "Inst" && f.FromTemplate);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release --filter TemplateProvenanceTests`
Expected: build error, `TemplateOwner` does not exist.

- [ ] **Step 3: Implement**

The loader expands with `markInherited: true`; when instantiating an element whose `runeforgeTemplate` attribute is set, the new object's `TemplateOwner` is the nearest instance that inherits that template (walk up the created parents to the first object whose inherits list names it, falling back to the nearest ancestor with any `inherits`). While a templated instance runs its template's `OnLoad`, `OnAttributeChanged` or mixin `OnLoad`, objects created then (Lua `CreateFrame`, `CreateTexture`, `CreateFontString` with that instance or its template children as parent) get `TemplateOwner` = that instance; keep a stack of "instance being initialised" pushed around those calls in `Instantiate` and `CreateWithTemplate`. Objects the panel creates afterwards are not marked. `Snapshot` sets `FromTemplate = item.TemplateOwner is not null`. Strip the `runeforgeTemplate` attribute nowhere else (it never reaches exported XML because the exporter writes from the model, not from expanded elements).

- [ ] **Step 4: Run the Sim and Core tests**

Run: `dotnet test tests/Runeforge.Sim.Tests -c Release; dotnet test tests/Runeforge.Core.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Import/TemplateExpander.cs src/Runeforge.Sim tests/Runeforge.Sim.Tests/TemplateProvenanceTests.cs
git commit -m "feat(sim): record which frames an inherited template created"
```

### Task 6: Binding contract and its validation

**Files:**
- Modify: `src/Runeforge.Core/Models/EditorMetadata.cs` (`Bindings`), `src/Runeforge.Core/Serialization/ProjectCodec.cs`
- Create: `src/Runeforge.Core/Export/BindingValidator.cs`
- Test: `tests/Runeforge.Core.Tests/BindingValidatorTests.cs` (new)

**Interfaces:**
- Produces: `EditorMetadata.Bindings : IReadOnlyList<string>`, paths such as `CoAEnchantingFrame.Workbench.List` or `CoAEnchantingItemRowTemplate.Icon`
- Produces: `public static IReadOnlyList<ExportDiagnostic> BindingValidator.Validate(Project project)`; one `ExportDiagnostic(ExportSeverity.Error, "binding-missing", ...)` per path that does not resolve

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

public class BindingValidatorTests
{
    private static Project With(string[] bindings, params FrameDef[] frames) =>
        new() { Name = "p", Frames = frames, Editor = new EditorMetadata { Bindings = bindings } };

    [Fact]
    public void PathsResolveThroughNamesThenParentKeys()
    {
        var project = With(["Win.Workbench.List", "RowTemplate.Icon"],
            new FrameDef { Name = "Win" },
            new FrameDef { Name = "Win.Workbench", Parent = "Win", ParentKey = "Workbench" },
            new FrameDef { Name = "Win.Workbench.List", Parent = "Win.Workbench", ParentKey = "List" },
            new FrameDef { Name = "RowTemplate", Virtual = true },
            new FrameDef { Name = "RowTemplate.Icon", Parent = "RowTemplate", ParentKey = "Icon", Kind = FrameKind.TEXTURE });

        Assert.Empty(BindingValidator.Validate(project));
    }

    [Fact]
    public void AMissingPathIsAnErrorNamingThePath()
    {
        var project = With(["Win.Ledger"], new FrameDef { Name = "Win" });

        var diagnostic = Assert.Single(BindingValidator.Validate(project));
        Assert.Equal(ExportSeverity.Error, diagnostic.Severity);
        Assert.Equal("binding-missing", diagnostic.Code);
        Assert.Contains("Win.Ledger", diagnostic.Message);
    }

    [Fact]
    public void BindingsFollowParentKeysOnly()
    {
        var project = With(["Win.Panel.Button"],
            new FrameDef { Name = "Win" },
            new FrameDef { Name = "Win.Panel", Parent = "Win" },
            new FrameDef { Name = "Win.Panel.Button", Parent = "Win.Panel", ParentKey = "Button" });

        Assert.Single(BindingValidator.Validate(project));
    }

    [Fact]
    public void BindingsRoundTripThroughTheCodec()
    {
        var project = With(["A.B"], new FrameDef { Name = "A" });

        var parsed = Runeforge.Core.Serialization.ProjectCodec.Parse(Runeforge.Core.Serialization.ProjectCodec.Serialize(project));

        Assert.Equal(["A.B"], parsed.Project!.Editor.Bindings);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter BindingValidatorTests`
Expected: build error.

- [ ] **Step 3: Implement**

A path's first segment is a frame `Name` (any frame, virtual or not); each following segment is the `ParentKey` of a direct child (frame or region) of the frame reached so far. A frame's `Name` that merely looks like the path never counts. `Bindings` defaults to empty, is written by the codec under the editor block only when non-empty, and takes part in `Project` equality and hashing alongside the other editor fields.

- [ ] **Step 4: Run the Core tests**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Models/EditorMetadata.cs src/Runeforge.Core/Models/Project.cs src/Runeforge.Core/Serialization/ProjectCodec.cs src/Runeforge.Core/Export/BindingValidator.cs tests/Runeforge.Core.Tests/BindingValidatorTests.cs
git commit -m "feat(core): binding contract the controllers rely on, validated before export"
```

### Task 7: Make template command

**Files:**
- Create: `src/Runeforge.Core/Editing/MakeTemplate.cs`
- Test: `tests/Runeforge.Core.Tests/MakeTemplateTests.cs` (new)

**Interfaces:**
- Consumes: `FrameDef.Virtual`, `FrameDef.FromTemplate` (Task 4)
- Produces: `public sealed record MakeTemplate(string Source, string TemplateName, IReadOnlyList<string> Copies) : ProjectCommand`

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

public class MakeTemplateTests
{
    private static Project Rows() => new()
    {
        Name = "p",
        Frames =
        [
            new FrameDef { Name = "List" },
            new FrameDef { Name = "Row1", Parent = "List", Width = 200, Height = 30, OffsetY = 0 },
            new FrameDef { Name = "Row1Icon", Parent = "Row1", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24 },
            new FrameDef { Name = "Row2", Parent = "List", Width = 200, Height = 30, OffsetY = -30 },
            new FrameDef { Name = "Row2Icon", Parent = "Row2", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24 },
        ],
    };

    [Fact]
    public void TheSubtreeBecomesAVirtualTemplateAndTheSourceAnInstance()
    {
        var result = new MakeTemplate("Row1", "CoARowTemplate", ["Row2"]).Apply(Rows());

        var template = result.Find("CoARowTemplate")!;
        Assert.True(template.Virtual);
        Assert.Null(template.Parent);
        Assert.Equal(200, template.Width);
        Assert.Contains(result.Frames, f => f.Parent == "CoARowTemplate" && f.ParentKey == "Icon" && f.Width == 24);

        var instance = result.Find("Row1")!;
        Assert.Equal("CoARowTemplate", instance.Inherits);
        Assert.True(result.Find("Row1Icon")!.FromTemplate);
        Assert.False(result.Contains("Row2"));
        Assert.False(result.Contains("Row2Icon"));
    }

    [Fact]
    public void ANameInUseOrAMissingSourceIsRejected()
    {
        Assert.Throws<CommandRejectedException>(() => new MakeTemplate("Row1", "Row2", []).Apply(Rows()));
        Assert.Throws<CommandRejectedException>(() => new MakeTemplate("Nope", "T", []).Apply(Rows()));
    }

    [Fact]
    public void ItIsOneUndoStep()
    {
        var document = new Document(Rows());

        document.Execute(new MakeTemplate("Row1", "CoARowTemplate", ["Row2"]));
        Assert.True(document.Undo());

        Assert.Equal(Rows(), document.Project);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter MakeTemplateTests`
Expected: build error.

- [ ] **Step 3: Implement**

`Apply` rejects (via `CommandRejectedException`, using `CommandGuards` like other commands) a missing source, a `TemplateName` already used by a frame, an invalid frame name (reuse `FrameNames` rules), or a copy that is not a frame. It adds a virtual frame named `TemplateName` with the source's own properties except `Name`, `Parent`, anchors (`Point`/`RelativeTo`/`RelativePoint`/offsets reset to defaults, `ExtraAnchors` empty), `Inherits` (kept as the source's own inherits so templates can stack) and `Visible` (true). Each descendant of the source is copied under the template: name `<TemplateName>.<path of parentKeys>` (a descendant without a `ParentKey` gets `<TemplateName>.<index>` by order), parent remapped, anchors remapped from source names to template names. The source keeps its place and anchors, gets `Inherits = TemplateName` (prepended to any existing inherits, comma separated), and its descendants get `FromTemplate = true`. Every copy and its descendants are deleted (use the existing delete logic so anchors to them are repaired as `DeleteFrame` does). `Description` is `Make template <TemplateName> from <Source>`.

- [ ] **Step 4: Run the Core tests**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Editing/MakeTemplate.cs tests/Runeforge.Core.Tests/MakeTemplateTests.cs
git commit -m "feat(core): make a virtual template from a frame and drop its runtime copies"
```

### Task 8: FrameXML exporter

**Files:**
- Create: `src/Runeforge.Core/Export/FrameXmlExporter.cs`
- Test: `tests/Runeforge.Core.Tests/FrameXmlExportTests.cs` (new)

**Interfaces:**
- Consumes: `FrameDef.Virtual`, `FrameDef.FromTemplate`, `BindingValidator.Validate`
- Produces: `public sealed record FrameXmlExport(string Xml, IReadOnlyList<ExportDiagnostic> Diagnostics, IReadOnlyList<string> ArtFiles);`
- Produces: `public static FrameXmlExport FrameXmlExporter.Build(Project project, FrameXmlExportOptions options)` and `public sealed record FrameXmlExportOptions(string ArtFolder, Func<string, bool>? IsClientGlobal = null);` where `ArtFolder` is the client path prefix for owner art (for this window `Interface\AddOns\CoAItemProbe\Art`)
- When any diagnostic is an error, `Xml` is empty.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Xml.Linq;
using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

public class FrameXmlExportTests
{
    private static readonly XNamespace Ui = "http://www.blizzard.com/wow/ui/";
    private static readonly FrameXmlExportOptions Options = new(@"Interface\AddOns\CoAItemProbe\Art");

    private static Project Window() => new()
    {
        Name = "Win",
        Frames =
        [
            new FrameDef { Name = "RowTemplate", Kind = FrameKind.BUTTON, Virtual = true, Width = 200, Height = 30 },
            new FrameDef { Name = "RowTemplate.Icon", Parent = "RowTemplate", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24,
                Point = AnchorPoint.LEFT, RelativePoint = AnchorPoint.LEFT, OffsetX = 4,
                Visual = new FrameVisual { DrawLayer = "ARTWORK", Texture = new TextureVisual(@"Interface\Icons\Sword", new TexCoords(0.1, 0.9, 0.1, 0.9), null, null, null, null) } },
            new FrameDef { Name = "CoAEnchantingFrame", Width = 600, Height = 450, Point = AnchorPoint.CENTER, RelativePoint = AnchorPoint.CENTER,
                Inherits = "NineSlicePanelTemplate2" },
            new FrameDef { Name = "CoAEnchantingFrame.Title", Parent = "CoAEnchantingFrame", ParentKey = "Title", Kind = FrameKind.FONTSTRING,
                Point = AnchorPoint.TOP, RelativePoint = AnchorPoint.TOP, OffsetY = -8,
                Visual = new FrameVisual { DrawLayer = "OVERLAY", Text = new TextVisual("Enchanting", null, null, "GameFontNormal") } },
            new FrameDef { Name = "CoAEnchantingFrame.NineSlice", Parent = "CoAEnchantingFrame", ParentKey = "NineSlice", FromTemplate = true },
            new FrameDef { Name = "CoAEnchantingFrameRow1", Parent = "CoAEnchantingFrame", Kind = FrameKind.BUTTON, Inherits = "RowTemplate",
                RelativeTo = "CoAEnchantingFrame.Title", Point = AnchorPoint.TOP, RelativePoint = AnchorPoint.BOTTOM, OffsetY = -10 },
        ],
    };

    private static XElement Root(FrameXmlExport export)
    {
        Assert.DoesNotContain(export.Diagnostics, d => d.Severity == ExportSeverity.Error);
        return XDocument.Parse(export.Xml).Root!;
    }

    [Fact]
    public void TemplatesComeFirstAndAreVirtual()
    {
        var root = Root(FrameXmlExporter.Build(Window(), Options));

        var first = root.Elements().First();
        Assert.Equal(Ui + "Button", first.Name);
        Assert.Equal("RowTemplate", (string?)first.Attribute("name"));
        Assert.Equal("true", (string?)first.Attribute("virtual"));
        var icon = first.Descendants(Ui + "Texture").Single();
        Assert.Equal("Icon", (string?)icon.Attribute("parentKey"));
        Assert.Null(icon.Attribute("name"));
        Assert.Equal(@"Interface\Icons\Sword", (string?)icon.Attribute("file"));
        Assert.Equal("0.1", (string?)icon.Element(Ui + "TexCoords")!.Attribute("left"));
    }

    [Fact]
    public void TheWindowKeepsInheritsParentKeysAnchorsAndFontsButNotTemplateChildren()
    {
        var root = Root(FrameXmlExporter.Build(Window(), Options));

        var window = root.Elements(Ui + "Frame").Single(e => (string?)e.Attribute("name") == "CoAEnchantingFrame");
        Assert.Equal("NineSlicePanelTemplate2", (string?)window.Attribute("inherits"));
        Assert.Equal("UIParent", (string?)window.Attribute("parent"));
        Assert.DoesNotContain(window.Descendants(), e => (string?)e.Attribute("parentKey") == "NineSlice");

        var title = window.Descendants(Ui + "FontString").Single();
        Assert.Equal("Title", (string?)title.Attribute("parentKey"));
        Assert.Equal("GameFontNormal", (string?)title.Attribute("inherits"));
        Assert.Equal("Enchanting", (string?)title.Attribute("text"));
        Assert.Equal("OVERLAY", (string?)title.Parent!.Attribute("level"));

        var row = window.Descendants(Ui + "Button").Single(e => (string?)e.Attribute("name") == "$parentRow1");
        Assert.Equal("RowTemplate", (string?)row.Attribute("inherits"));
        var anchor = row.Element(Ui + "Anchors")!.Element(Ui + "Anchor")!;
        Assert.Equal("$parent.Title", (string?)anchor.Attribute("relativeKey") ?? (string?)anchor.Attribute("relativeTo"));
    }

    [Fact]
    public void ATemplateNameUsedTwiceOrTakenByTheClientIsRefused()
    {
        var duplicate = Window() with { Frames = [.. Window().Frames, new FrameDef { Name = "RowTemplate2", Virtual = true }] };
        duplicate = duplicate with { Frames = [.. duplicate.Frames.Select(f => f.Name == "RowTemplate2" ? f with { Name = "RowTemplate" } : f)] };
        var taken = Window() with { Frames = [.. Window().Frames, new FrameDef { Name = "GameFontNormal", Virtual = true }] };

        var first = FrameXmlExporter.Build(duplicate, Options);
        var second = FrameXmlExporter.Build(taken, Options with { IsClientGlobal = name => name == "GameFontNormal" });

        Assert.Contains(first.Diagnostics, d => d.Severity == ExportSeverity.Error && d.Code == "template-duplicate");
        Assert.Contains(second.Diagnostics, d => d.Severity == ExportSeverity.Error && d.Code == "name-taken");
        Assert.Equal(string.Empty, first.Xml);
    }

    [Fact]
    public void AMissingBindingStopsTheExport()
    {
        var project = Window() with { Editor = new EditorMetadata { Bindings = ["CoAEnchantingFrame.Ledger"] } };

        var export = FrameXmlExporter.Build(project, Options);

        Assert.Contains(export.Diagnostics, d => d.Code == "binding-missing");
        Assert.Equal(string.Empty, export.Xml);
    }

    [Fact]
    public void OwnerArtIsReferencedFromTheArtFolder()
    {
        var project = Window() with
        {
            Frames = [.. Window().Frames, new FrameDef { Name = "CoAEnchantingFrame.Crest", Parent = "CoAEnchantingFrame", ParentKey = "Crest", Kind = FrameKind.TEXTURE }],
            Editor = new EditorMetadata { DesignObjects = [new DesignObjectMetadata { FrameName = "CoAEnchantingFrame.Crest", DesignAsset = "art/crest.png" }] },
        };

        var export = FrameXmlExporter.Build(project, Options);

        var crest = Root(export).Descendants(Ui + "Texture").Single(e => (string?)e.Attribute("parentKey") == "Crest");
        Assert.Equal(@"Interface\AddOns\CoAItemProbe\Art\crest", (string?)crest.Attribute("file"));
        Assert.Equal(["art/crest.png"], export.ArtFiles);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FrameXmlExportTests`
Expected: build error, `FrameXmlExporter` does not exist.

- [ ] **Step 3: Implement**

Output: `<Ui xmlns="http://www.blizzard.com/wow/ui/">`, virtual frames (roots with `Virtual`) first in project order, then top-level non-virtual frames, each written recursively. Element names come from `WidgetType` when set, else from `Kind` (`FRAME`→`Frame`, `BUTTON`→`Button`, `TEXTURE`→`Texture`, `FONTSTRING`→`FontString`, `STATUSBAR`→`StatusBar`). Frames with `FromTemplate` and their descendants are not written. Top-level non-virtual frames get `parent="UIParent"`. Names: a top-level or virtual frame writes its `Name`; a child whose name starts with its parent's written name writes `$parent<rest>` (for `CoAEnchantingFrameRow1` under `CoAEnchantingFrame` that is `$parentRow1`); a child whose name contains a `.` (editor-made names) or is `Anonymous` writes no `name`. `parentKey`, `inherits` and `hidden="true"` (when not visible) are written when set. `<Size x y>` when width or height is non-zero and the frame is not `SetAllPoints`; `setAllPoints="true"` otherwise. `<Anchors>` from the primary and extra anchors; offsets in `<Offset><AbsDimension x y/></Offset>`; a target that is the parent is omitted, a target that is a sibling or descendant reached by parentKey is written as `relativeKey="$parent.<Key>"`, any other target as `relativeTo="<written name>"`. Regions (textures, font strings) are grouped by `Visual.DrawLayer` (default `ARTWORK`) into `<Layers><Layer level="...">` in BACKGROUND, BORDER, ARTWORK, OVERLAY, HIGHLIGHT order. Textures: `file` (owner art becomes `<ArtFolder>\<file name without extension>` and is listed in `ArtFiles`; owner art is a `DesignObjectMetadata.DesignAsset`), `<TexCoords left right top bottom/>` when not full, `<Color r g b a/>` when the visual has a colour and no file, `alphaMode` from the blend mode. Font strings: `inherits` from `Text.FontTemplate`, `text`, `justifyH`, `justifyV`. Numbers use invariant culture with up to four decimals and no trailing zeros. Diagnostics: `template-duplicate` (two virtual frames share a name), `name-taken` (a written global name for which `IsClientGlobal` returns true), every `BindingValidator` result; any error empties `Xml`.

- [ ] **Step 4: Run the Core tests**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Export/FrameXmlExporter.cs tests/Runeforge.Core.Tests/FrameXmlExportTests.cs
git commit -m "feat(core): FrameXML export with virtual templates first"
```

### Task 9: Export then import gives the same project

**Files:**
- Modify: `src/Runeforge.Core/Import/FrameXmlImportResult.cs` (`KeepTemplates` option), `src/Runeforge.Core/Import/FrameXmlImporter.cs`
- Test: `tests/Runeforge.Core.Tests/FrameXmlRoundTripTests.cs` (new)

**Interfaces:**
- Consumes: `FrameXmlExporter.Build`
- Produces: `FrameXmlImportOptions.KeepTemplates : bool` (default false: today's behaviour). When true, virtual elements are imported as `Virtual` frames and instances are not expanded; children an instance would get from its template are not created.

- [ ] **Step 1: Write the failing test**

```csharp
using Runeforge.Core.Export;
using Runeforge.Core.Import;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

public class FrameXmlRoundTripTests
{
    [Fact]
    public void ExportThenImportKeepsNamesTemplatesAnchorsAndVisuals()
    {
        var project = new Project
        {
            Name = "Win",
            Frames =
            [
                new FrameDef { Name = "RowTemplate", Kind = FrameKind.BUTTON, Virtual = true, Width = 200, Height = 30 },
                new FrameDef { Name = "RowTemplate.Icon", Parent = "RowTemplate", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24,
                    Point = AnchorPoint.LEFT, RelativePoint = AnchorPoint.LEFT, OffsetX = 4,
                    Visual = new FrameVisual { DrawLayer = "ARTWORK", Texture = new TextureVisual(@"Interface\Icons\Sword", TexCoords.Full, null, null, null, null) } },
                new FrameDef { Name = "Win", Width = 600, Height = 450, Point = AnchorPoint.CENTER, RelativePoint = AnchorPoint.CENTER },
                new FrameDef { Name = "WinRow1", Parent = "Win", Kind = FrameKind.BUTTON, Inherits = "RowTemplate", Width = 200, Height = 30, OffsetX = 10, OffsetY = -40 },
            ],
        };

        var xml = FrameXmlExporter.Build(project, new FrameXmlExportOptions(@"Interface\AddOns\X\Art")).Xml;
        var imported = FrameXmlImporter.Import(xml, "Win.xml", new FrameXmlImportOptions { KeepTemplates = true }).Project!;

        Assert.True(imported.Find("RowTemplate")!.Virtual);
        var icon = Assert.Single(imported.Frames, f => f.Parent == "RowTemplate");
        Assert.Equal(("Icon", 24.0, 4.0, AnchorPoint.LEFT), (icon.ParentKey, icon.Width, icon.OffsetX, icon.Point));
        Assert.Equal(@"Interface\Icons\Sword", icon.Visual!.Texture!.File);
        var row = imported.Find("WinRow1")!;
        Assert.Equal(("Win", "RowTemplate", 10.0, -40.0), (row.Parent, row.Inherits, row.OffsetX, row.OffsetY));
        Assert.DoesNotContain(imported.Frames, f => f.Parent == "WinRow1");
    }
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FrameXmlRoundTripTests`
Expected: build error, `KeepTemplates` does not exist.

- [ ] **Step 3: Implement**

With `KeepTemplates`, the importer does not call the template expander; it imports each `virtual="true"` element as a frame with `Virtual = true` (its children named `<Template>.<parentKey or index>` like `MakeTemplate`), and imports instances as written, keeping `inherits`. `relativeKey="$parent.<Key>"` anchors resolve to the sibling with that parentKey. Without the option nothing changes (all existing importer tests must still pass).

- [ ] **Step 4: Run the Core tests**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Import tests/Runeforge.Core.Tests/FrameXmlRoundTripTests.cs
git commit -m "feat(core): import FrameXML with its templates kept, so exported layouts read back"
```

### Task 10: Simulating a local addon with one design state per tab

**Files:**
- Modify: `src/Runeforge.Desktop/Assets/SimulationSession.cs`, `src/Runeforge.Desktop/Assets/SimulationSession.Shared.cs`
- Create: `src/Runeforge.Desktop/Assets/AddonSimulation.cs`
- Test: `tests/Runeforge.Desktop.Tests/AddonSimulationTests.cs` (new)

**Interfaces:**
- Consumes: `SimWorld.RunStartup`, `SimWorld.DeliverAddonMessages`, `SimWorld.RunSlashCommand` (Tasks 1 to 3)
- Produces: `public sealed record AddonTab(string Id, string Name, IReadOnlyList<string> Startup);`
- Produces: `public static Project AddonSimulation.Run(string addonFolder, string tocFile, MockData data, IReadOnlyList<AddonTab> tabs, IFileSource? client, out IReadOnlyList<string> errors)`: loads the client environment (when `client` is given), then the addon toc from the folder, runs each tab (fresh world per tab: startup = the data's `startup` followed by the tab's `Startup`, then `DeliverAddonMessages`), snapshots each tab, and merges them into one project with one `DesignState` per tab

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Core.Models;
using Runeforge.Desktop.Assets;
using Runeforge.Sim;
using Xunit;

namespace Runeforge.Desktop.Tests;

public sealed class AddonSimulationTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("runeforge-addon-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_folder, name), text);

    private void TabbedPanel()
    {
        Write("Demo.toc", "## Interface: 30300\nDemo.lua\n");
        Write("Demo.lua", """
            local f = CreateFrame("Frame", "DemoFrame", UIParent)
            f:SetSize(300, 200) f:SetPoint("CENTER")
            f.A = CreateFrame("Frame", "DemoFrameA", f) f.A:SetAllPoints()
            f.B = CreateFrame("Frame", "DemoFrameB", f) f.B:SetAllPoints()
            f.Count = f:CreateFontString("DemoFrameCount", "OVERLAY")
            f.Count:SetPoint("TOP")
            f:Hide()
            SLASH_DEMO1 = "/demo"
            SlashCmdList["DEMO"] = function(tab)
              f:Show() f.A:SetShown(tab ~= "b") f.B:SetShown(tab == "b")
            end
            f:RegisterEvent("CHAT_MSG_ADDON")
            f:SetScript("OnEvent", function(_, _, prefix, message) if prefix == "DEMO" then f.Count:SetText(message) end end)
            """);
    }

    private static readonly AddonTab[] Tabs = [new("a", "Tab A", ["/demo a"]), new("b", "Tab B", ["/demo b"])];

    [Fact]
    public void EachTabIsADesignStateShowingOnlyItsContent()
    {
        TabbedPanel();
        var data = MockData.FromJson("""{"player":{"name":"P"},"addonMessages":[{"prefix":"DEMO","message":"7 items"}]}""");

        var project = AddonSimulation.Run(_folder, "Demo.toc", data, Tabs, null, out var errors);

        Assert.Empty(errors);
        Assert.Equal(["a", "b"], project.Editor.DesignStates.Select(s => s.Id));
        Assert.Equal(["a"], project.Editor.DesignObjectFor("DemoFrameA")!.StateIds);
        Assert.Equal(["b"], project.Editor.DesignObjectFor("DemoFrameB")!.StateIds);
        Assert.True(project.Find("DemoFrame")!.Visible);
        Assert.Equal("7 items", project.Find("DemoFrameCount")!.Visual!.Text!.Text);
    }

    [Fact]
    public void FramesShownInEveryTabHaveNoStateRestriction()
    {
        TabbedPanel();

        var project = AddonSimulation.Run(_folder, "Demo.toc", MockData.FromJson("""{"player":{"name":"P"}}"""), Tabs, null, out _);

        Assert.True(project.Editor.DesignObjectFor("DemoFrame") is null or { StateIds.Count: 0 });
    }

    [Fact]
    public void AMissingTocIsAnErrorNotACrash()
    {
        var project = AddonSimulation.Run(_folder, "Nope.toc", new MockData(), Tabs, null, out var errors);

        Assert.Empty(project.Frames);
        Assert.Contains(errors, e => e.Contains("Nope.toc"));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Desktop.Tests -c Release --filter AddonSimulationTests`
Expected: build error.

- [ ] **Step 3: Implement**

Files are read through a source that tries the addon folder first (paths relative to the toc, as the client resolves toc entries) and then `client`. With a client source, load the FrameXML environment the way `SimulationSession` does for FrameXML panels (shared files with deferral, `GlobalStrings.lua`, `FrameXML.toc`); reuse that code by extracting it into a method both use instead of duplicating it. Each tab gets a fresh `SimWorld` (profile Ascension, the given data) so tabs do not leak state into each other. Snapshot only the objects the addon created (serial taken before the toc loads). Merge: frames from the first tab's snapshot in order, then frames that appear only in later tabs; a frame visible in every tab has no state restriction; a frame visible in some tabs is marked visible and gets a `DesignObjectMetadata` with exactly those tabs' ids; geometry and visuals come from the first tab in which the frame is visible. Errors from every tab are returned, each prefixed `[<tab name>] `. `ActiveDesignStateId` is the first tab's id.

- [ ] **Step 4: Run the Desktop tests**

Run: `dotnet test tests/Runeforge.Desktop.Tests -c Release`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Desktop/Assets tests/Runeforge.Desktop.Tests/AddonSimulationTests.cs
git commit -m "feat(desktop): simulate a local addon with one design state per tab"
```

### Task 11: Desktop wiring: open an addon, make templates, bindings, FrameXML export

**Files:**
- Modify: `src/Runeforge.Desktop/Views/MainWindow.axaml`, `src/Runeforge.Desktop/Views/MainWindow.axaml.cs`, `src/Runeforge.Desktop/ViewModels/MainWindowViewModel.cs`, `src/Runeforge.Desktop/Program.cs`
- Create: `src/Runeforge.Desktop/Assets/FrameXmlPackage.cs`
- Test: `tests/Runeforge.Desktop.Tests/FrameXmlPackageTests.cs` (new)

**Interfaces:**
- Consumes: `AddonSimulation.Run`, `MakeTemplate`, `FrameXmlExporter.Build`, `Blp2Dxt5Converter`
- Produces: `public static IReadOnlyList<ExportDiagnostic> FrameXmlPackage.Write(Project project, string projectFolder, string outputFolder, string addonName, string xmlFileName)`: writes `<xmlFileName>`, converts each art file to `Art\<name>.blp`, and writes `toc-lines.txt` listing `<xmlFileName>` (the line to add to the addon toc before the Lua files)
- CLI: `--simulate-addon <client> <addonFolder> <toc> <tabs json> <out.runeforge.json>` and `--export-framexml <project> <outFolder> <addonName> <xmlFileName>`

- [ ] **Step 1: Write the failing tests**

```csharp
using Runeforge.Core.Models;
using Runeforge.Desktop.Assets;
using Xunit;

namespace Runeforge.Desktop.Tests;

public sealed class FrameXmlPackageTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("runeforge-fxml-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static Project Window(string? art) => new()
    {
        Name = "Win",
        Frames =
        [
            new FrameDef { Name = "CoAEnchantingFrame", Width = 600, Height = 450 },
            new FrameDef { Name = "CoAEnchantingFrame.Crest", Parent = "CoAEnchantingFrame", ParentKey = "Crest", Kind = FrameKind.TEXTURE, Width = 64, Height = 64 },
        ],
        Editor = art is null ? new EditorMetadata() : new EditorMetadata { DesignObjects = [new DesignObjectMetadata { FrameName = "CoAEnchantingFrame.Crest", DesignAsset = art }] },
    };

    [Fact]
    public void WritesTheXmlTheArtAsBlpAndTheTocLine()
    {
        var projectFolder = Path.Combine(_root, "project");
        Directory.CreateDirectory(Path.Combine(projectFolder, "art"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestAssets", "crest.png"), Path.Combine(projectFolder, "art", "crest.png"));
        var output = Path.Combine(_root, "out");

        var diagnostics = FrameXmlPackage.Write(Window("art/crest.png"), projectFolder, output, "CoAItemProbe", "CoAEnchantingWindow.xml");

        Assert.DoesNotContain(diagnostics, d => d.Severity == Runeforge.Core.Export.ExportSeverity.Error);
        Assert.Contains("CoAEnchantingFrame", File.ReadAllText(Path.Combine(output, "CoAEnchantingWindow.xml")));
        Assert.Equal("BLP2", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(output, "Art", "crest.blp")), 0, 4));
        Assert.Equal("CoAEnchantingWindow.xml", File.ReadAllText(Path.Combine(output, "toc-lines.txt")).Trim());
    }

    [Fact]
    public void MissingArtIsAnErrorAndNothingIsWritten()
    {
        var output = Path.Combine(_root, "out2");

        var diagnostics = FrameXmlPackage.Write(Window("art/none.png"), _root, output, "CoAItemProbe", "W.xml");

        Assert.Contains(diagnostics, d => d.Code == "art-missing");
        Assert.False(File.Exists(Path.Combine(output, "W.xml")));
    }
}
```

Add a small `TestAssets/crest.png` (64x64, any opaque image) to `tests/Runeforge.Desktop.Tests`, copied to output (`<None Update="TestAssets\**" CopyToOutputDirectory="PreserveNewest" />`).

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Runeforge.Desktop.Tests -c Release --filter FrameXmlPackageTests`
Expected: build error.

- [ ] **Step 3: Implement**

`Write` builds with `FrameXmlExporter` (art folder `Interface\AddOns\<addonName>\Art`), returns its diagnostics plus `art-missing` errors for art files absent under `projectFolder`, and writes nothing when any error exists. Art conversion uses `Blp2Dxt5Converter.CreateLayout` and `Convert` with the existing texel policy. UI: a "Simulate addon..." command in the Game Files flow (pick the addon folder; the toc is the folder's `<FolderName>.toc`; tabs default to the panel's tabs read from mock data `tabs: [{ id, name, startup }]`, which `MockGenerators.Enchanting` fills with Workbench, Dissolve and Ledger); a "Make template..." context action on a selected frame (asks for the template name and which sibling frames are copies; executes `MakeTemplate`); a Bindings list in the inspector (add/remove paths; shows validator errors); an "Export > FrameXML addon layout..." menu item calling `FrameXmlPackage.Write` and showing its diagnostics; frames with `FromTemplate` are drawn greyed in the tree and added to `EditorMetadata.LockedElements` when the simulation result is loaded, so they cannot be edited; and the simulation window lists every `SentAddonMessage` of the run under its errors as `sent <prefix> <message>`. The CLI flags mirror the two operations for automation and screenshots.

- [ ] **Step 4: Run all suites and a smoke run**

Run: `dotnet build Runeforge.slnx -c Release -m:2` then the three `dotnet test` suites, then
`dotnet run --project src/Runeforge.Desktop -c Release --no-build -- --simulate-addon "E:/Games/World of Warcraft - Ascension" "<coa-server>/client/Interface/FrameXML" CoAItemProbe.toc tabs.json E:/tmp/enchanting.runeforge.json`, where the folder is a copy of the coa-server `feat/coa-effect-engine` `client/Interface/FrameXML` files plus the installer's toc.
Expected: builds and tests pass; the run reports three design states and lists its errors (some are expected until part 4 lands).

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Desktop tests/Runeforge.Desktop.Tests
git commit -m "feat(desktop): open an addon in the simulator, make templates, edit bindings and export a FrameXML layout"
```

### Task 12: Seed the Enchanting window project and document the workflow

**Files:**
- Create: `examples/coa-enchanting/README.md`, `examples/coa-enchanting/tabs.json`, `examples/coa-enchanting/CoAEnchantingWindow.runeforge.json`
- Modify: `docs/SIM_CONFORMANCE.md`, `docs/GAME_FILES_AND_LUA.md`, `README.md` (screenshot of the Workbench tab), `Directory.Build.props` (version bump)

- [ ] **Step 1: Produce the seed project**

Run the Task 11 smoke command for the real window; in the editor, make templates for the item row, enchant card, ledger line and stat line (names `CoAEnchantingItemRowTemplate`, `CoAEnchantingEnchantCardTemplate`, `CoAEnchantingLedgerLineTemplate`, `CoAEnchantingStatLineTemplate`), and add the bindings the current controllers use: every `frame.<key>` and `parts.<key>` that `CoAEnchantingWindow.lua` reads (list them by reading that file on branch `feat/coa-effect-engine`). Save as `examples/coa-enchanting/CoAEnchantingWindow.runeforge.json`.

- [ ] **Step 2: Verify the seed exports and reads back**

Run: `dotnet run --project src/Runeforge.Desktop -c Release --no-build -- --export-framexml examples/coa-enchanting/CoAEnchantingWindow.runeforge.json E:/tmp/enchanting-export CoAItemProbe CoAEnchantingWindow.xml`
Expected: no error diagnostics; `CoAEnchantingWindow.xml` re-imports with `KeepTemplates` without errors (add this as test `TheEnchantingSeedExportsAndReimports` in `tests/Runeforge.Desktop.Tests/FrameXmlPackageTests.cs`, reading the example file from the repository).

- [ ] **Step 3: Document**

`examples/coa-enchanting/README.md`: how to simulate the window, the mock data keys (`startup`, `addonMessages`, `items`, `bags`, `equipped`, `spells`, `tabs`), how to make templates and bindings, how to export, and that the coa-server controllers must be switched to the XML layout (part 4) before the export is installed. Update `docs/SIM_CONFORMANCE.md` with the new APIs and their client-faithful return values, and add a Workbench tab screenshot (taken with `--screenshot ... --project examples/coa-enchanting/CoAEnchantingWindow.runeforge.json`) to the README. Bump the version in `Directory.Build.props` to the next patch version.

- [ ] **Step 4: Run everything**

Run: build and all three test suites.
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add examples/coa-enchanting docs README.md Directory.Build.props tests/Runeforge.Desktop.Tests/FrameXmlPackageTests.cs
git commit -m "docs: the CoA Enchanting window seed project and the addon layout workflow"
```
