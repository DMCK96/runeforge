# Runeforge Foundation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fork FrameForge into Runeforge, prove a working baseline, rename it, and add a UI-free document and command layer with undo and redo that the editor UI uses today and MCP tools will use later.

**Architecture:** A GitHub fork of `Hisha/FrameForge` (history and MIT attribution kept, one-time fork). FrameForge's model is already immutable records (`Project`, `FrameDef`, value equality, `with` copies), so a `Document` holds the current `Project` plus undo and redo stacks of whole immutable `Project` snapshots (unchanged frames are shared, so history is cheap). Typed `ProjectCommand` records (pure `Project -> Project` functions that throw `CommandRejectedException` for refusals) are the editing vocabulary for MCP; the existing view-model edit paths route through the same `Document` via a single funnel so every UI edit is undoable.

**Tech Stack:** C# on .NET 10, Avalonia 12.1.2, CommunityToolkit.Mvvm 8.4.2, xUnit 2.9.3, `dotnet` CLI, `gh` CLI.

**Spec:** `E:\Repositories\wow-custom-ui\docs\superpowers\specs\2026-12-06-runeforge-foundation-design.md` (moves into the Runeforge repo as `docs/superpowers/specs/` in Task 1). Two deliberate refinements of the spec, made after reading the real model: undo stores immutable `Project` snapshots instead of inverse patches (the model is immutable records), and the "UI cannot mutate the model" boundary is a single view-model funnel enforced by a source-scan audit test instead of `internal` setters (the model has no setters to hide).

## Global Constraints

- Repository: `DMCK96/runeforge`, local path `E:\Repositories\runeforge`, `origin` = `https://github.com/DMCK96/runeforge.git`, `upstream` = `https://github.com/Hisha/FrameForge.git` (read-only, never merged).
- Branch: all work on `feat/foundation` cut from `main`; nothing is pushed to `main` directly; the plan ends with a pull request.
- Licence: MIT; upstream's copyright line in `LICENSE` stays untouched, a second line `Copyright (c) 2026 DMCK96` is added below it; `NOTICE.md` credits FrameForge by Hisha.
- Build settings come from `Directory.Build.props`: `TargetFramework` `net10.0`, `Nullable` enable, `ImplicitUsings` enable, `TreatWarningsAsErrors` true. New code must build with zero warnings.
- Namespaces after the rename: `Runeforge.Core.*`, `Runeforge.Desktop.*`; the new layer is `Runeforge.Core.Editing`; tests are xUnit `[Fact]`/`[Theory]` in `Runeforge.Core.Tests` and `Runeforge.Desktop.Tests`, with a `/// <summary>` on each test class.
- Frame names created or renamed by commands match `[A-Za-z_][A-Za-z0-9_]*` and are unique within a project (imported names are not revalidated).
- Anchor model: `AnchorPoint` has `TOPLEFT, TOP, TOPRIGHT, LEFT, CENTER, RIGHT, BOTTOMLEFT, BOTTOM, BOTTOMRIGHT`; offsets are +X right, +Y up; a frame's anchor target is `RelativeTo ?? Parent`.
- Kinds that cannot hold child frames: `FrameKind.TEXTURE` and `FrameKind.FONTSTRING`.
- Project format after Task 10: `Project.FormatId` is `runeforge-project`, `Project.FormatVersion` stays `1`, files are written as `.runeforge.json`; the reader accepts both `runeforge-project` and `frameforge-project` ids and both `.runeforge.json` and `.fforge.json` extensions; new keys are optional and omitted when default (`hook` per frame, `addon` object at project level with keys `title`, `version`, `author`, `interface`, `namespace`).
- Undo history is capped at 200 steps (`Document.MaxHistory = 200`); the oldest step is dropped first.
- Lowercase `frameforge` strings (the legacy format id, export file names such as `frameforge-manifest.json`, the icon file name) are not renamed in Task 3; the format id and extension change in Task 10, export file names belong to later sub-projects.
- Heavy work: builds and test runs on this machine use the `dotnet` defaults; do not set parallelism above 2 (`-m:2` for builds, `--maxcpucount 2`) without asking the user.
- Everything written to the repository (code, commits, branch names, PR text, docs) is English; commit messages follow Conventional Commits.

## Review Focus

- Renaming a frame to an invalid or already used name, or to its own name (Task 7).
- Deleting or renaming a frame that other frames reference through `RelativeTo`, extra anchors, `Parent`, groups, design objects or design order (Task 7).
- Undo or redo crossing a document load: `Undo` right after `Reset` must do nothing (Task 6).
- A command or change function that throws something unexpected must leave the document and its history untouched (Task 6).
- Two threads executing commands at once must produce a consistent document and a consistent, capped history (Task 6).
- Loading an upstream `frameforge-project` file after the format id changes, and saving it back (Task 10).
- Edits to locked frames (Tasks 7 to 10) and to frames that use `SetAllPoints` (Task 9) refuse with a reason instead of silently doing nothing.

---

### Task 1: Create the fork and the working branch

**Files:**
- Create: `E:\Repositories\runeforge` (a clone of the new fork)
- Create: `docs/superpowers/specs/2026-12-06-runeforge-foundation-design.md` and `docs/superpowers/plans/2026-12-06-runeforge-foundation.md` (copied in)

**Interfaces:**
- Produces: a local repository at `E:\Repositories\runeforge` with remotes `origin` and `upstream`, branch `feat/foundation`, and a decision recorded about the .NET SDK.

- [ ] **Step 1: Check the tools**

Run: `gh auth status` and `git --version`
Expected: `gh` reports `Logged in to github.com account DMCK96`; git prints a version.

- [ ] **Step 2: Decide the .NET SDK (stop and ask the user)**

Run: `dotnet --list-sdks`
Expected today: SDKs 6.0.x, 8.0.x and 11.0.x and no 10.0.x. Upstream targets `net10.0`. Ask the user to choose: (a) install the .NET 10 SDK with `winget install --id Microsoft.DotNet.SDK.10 -e` (preferred), or (b) if they decline, stop and agree a retarget to an installed LTS before continuing. Do not install anything without their answer. After an install, run `dotnet --list-sdks` again.
Expected: a `10.0.x` line is present.

- [ ] **Step 3: Fork and clone**

Run: `gh repo fork Hisha/FrameForge --fork-name runeforge --clone=false`
Then: `git clone https://github.com/DMCK96/runeforge.git E:/Repositories/runeforge`
Then in `E:/Repositories/runeforge`: `git remote add upstream https://github.com/Hisha/FrameForge.git`
Expected: `git remote -v` lists `origin` as `DMCK96/runeforge` and `upstream` as `Hisha/FrameForge`; `git log --oneline | wc -l` is at least 39 (upstream's history is present).

- [ ] **Step 3b: Never push upstream**

Run: `git remote set-url --push upstream DISABLED`
Expected: `git remote -v` shows `upstream` push URL `DISABLED`.

- [ ] **Step 4: Branch and bring the design documents in**

Run in `E:/Repositories/runeforge`: `git switch -c feat/foundation`
Copy the spec and this plan from `E:\Repositories\wow-custom-ui\docs\superpowers\` into the same relative paths under the new repository, then `git add docs/superpowers` and commit with message `docs: add the Runeforge foundation spec and plan`.
Expected: `git status` clean; `git log -1 --stat` shows the two files.

---

### Task 2: Prove the baseline

**Files:**
- Create: `docs/BASELINE.md`

**Interfaces:**
- Consumes: Task 1's clone and SDK decision.
- Produces: `docs/BASELINE.md` containing the exact test totals later tasks must not regress (`BASELINE_CORE_TESTS`, `BASELINE_DESKTOP_TESTS` are the passed counts it records).

- [ ] **Step 1: Build**

Run: `dotnet build FrameForge.slnx -c Release -m:2`
Expected: `Build succeeded.` with `0 Warning(s)` and `0 Error(s)`.

- [ ] **Step 2: Run the upstream tests**

Run: `dotnet test FrameForge.slnx -c Release --no-build`
Expected: both test projects report `Passed!` with `Failed: 0`. Note each project's `Passed:` count.

- [ ] **Step 3: Run the headless smoke test**

Set the environment variable `FRAMEFORGE_SMOKE_OUT` to `E:/tmp/runeforge-smoke`, then run: `dotnet run --project src/FrameForge.Desktop -c Release --no-build -- --smoke`
Expected: output contains `SMOKE_PASS` and the process exits 0; PNG screenshots exist in the output folder. Open one screenshot with an image viewer and confirm it shows rendered frames, not a blank canvas.

- [ ] **Step 4: Check rendering against the real client art**

Read `docs/WOW_CLIENT_ASSETS.md` to learn how the app is pointed at a 3.3.5a client, point it at `E:\Games\World of Warcraft - Ascension`, run the app (`dotnet run --project src/FrameForge.Desktop -c Release --no-build`), import `tests/FrameForge.Core.Tests/Fixtures/NativeHuntsFrame.xml`, and ask the user to confirm the stock Blizzard art draws (not stand-in rectangles). Record their answer.
Expected: the user confirms art renders. If it does not, or any earlier step fails, stop and report to the user: the decision to fork is revisited, not worked around.

- [ ] **Step 5: Write `docs/BASELINE.md`**

Record, copied from the command output and not typed by hand: the date, `dotnet --version`, the upstream commit hash (`git rev-parse upstream/main`), the build line, each test project's `Passed:` count and duration, the smoke result line and the screenshot folder, and the user's rendering answer. Name the two counts `BASELINE_CORE_TESTS` and `BASELINE_DESKTOP_TESTS`.
Run: `git add docs/BASELINE.md && git commit -m "docs: record the verified FrameForge baseline"`
Expected: commit succeeds.

---

### Task 3: Rename FrameForge to Runeforge and add attribution

**Files:**
- Create: `NOTICE.md`, `docs/UPSTREAM.md`, `tests/FrameForge.Core.Tests/BrandingTests.cs` (renamed to `tests/Runeforge.Core.Tests/BrandingTests.cs` by this task)
- Modify: `LICENSE`, `README.md`, `Directory.Build.props` (`Version` becomes `0.1.0`), every tracked text file containing the capitalised word `FrameForge`, `.github/workflows/*.yml`, `scripts/*`, `installer/**`
- Rename: `FrameForge.slnx` to `Runeforge.slnx`, `src/FrameForge.Core` to `src/Runeforge.Core`, `src/FrameForge.Desktop` to `src/Runeforge.Desktop`, `tests/FrameForge.Core.Tests` to `tests/Runeforge.Core.Tests`, `tests/FrameForge.Desktop.Tests` to `tests/Runeforge.Desktop.Tests`, and each `.csproj` inside them

**Interfaces:**
- Produces: the `Runeforge` namespaces and assembly names every later task uses; `BrandingTests` guards against stray `FrameForge` references.

- [ ] **Step 1: Write the failing branding test**

Create `tests/FrameForge.Core.Tests/BrandingTests.cs`:

```csharp
using Xunit;

namespace FrameForge.Core.Tests;

/// <summary>The product is Runeforge: the old name survives only where attribution requires it.</summary>
public class BrandingTests
{
    private static readonly string[] Allowed =
    [
        "LICENSE", "NOTICE.md", "README.md", "docs/UPSTREAM.md", "docs/BASELINE.md",
        "docs/superpowers/specs/2026-12-06-runeforge-foundation-design.md",
        "docs/superpowers/plans/2026-12-06-runeforge-foundation.md",
    ];

    private static readonly string[] TextExtensions =
    [
        ".cs", ".csproj", ".slnx", ".axaml", ".props", ".yml", ".yaml", ".ps1", ".sh", ".iss", ".md", ".json", ".xml",
    ];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void TheOldNameAppearsOnlyInTheFilesThatCreditIt()
    {
        var root = RepoRoot();
        var offenders = new List<string>();
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (relative.StartsWith(".git/") || relative.Contains("/bin/") || relative.Contains("/obj/")
                || relative.StartsWith("third_party/") || relative.StartsWith("assets/")
                || !TextExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
                || Array.IndexOf(Allowed, relative) >= 0
                || relative.EndsWith("BrandingTests.cs"))
            {
                continue;
            }

            var text = File.ReadAllText(path);
            if (text.Contains("FrameForge", StringComparison.Ordinal) || relative.Contains("FrameForge", StringComparison.Ordinal))
            {
                offenders.Add(relative);
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheAttributionFilesNameTheUpstreamProject()
    {
        var root = RepoRoot();
        var notice = File.ReadAllText(Path.Combine(root, "NOTICE.md"));
        Assert.Contains("FrameForge", notice);
        Assert.Contains("Hisha", notice);
        Assert.Contains("MIT", notice);

        var licence = File.ReadAllText(Path.Combine(root, "LICENSE"));
        Assert.Contains("Copyright (c) 2026 DMCK96", licence);
        Assert.Contains("Hisha", licence);
    }
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test tests/FrameForge.Core.Tests -c Release --filter FullyQualifiedName~BrandingTests`
Expected: FAIL; the first test lists many offending files and the second cannot find `NOTICE.md`.

- [ ] **Step 3: Rename and attribute**

Behaviour: use `git mv` for every path whose name contains `FrameForge` (solution, projects, folders, test files, installer and script files) so history follows; in every tracked text file replace the capitalised word `FrameForge` with `Runeforge` and the upper-case `FRAMEFORGE_` environment-variable prefix with `RUNEFORGE_` (the smoke-test output variable); leave lowercase `frameforge` strings untouched (format id, export file names, icon file name). Set `Version` in `Directory.Build.props` to `0.1.0`. Create `NOTICE.md` stating that Runeforge is a fork of FrameForge by Hisha (`https://github.com/Hisha/FrameForge`, MIT) and that upstream's licence applies to the inherited code; create `docs/UPSTREAM.md` with the upstream URL, the upstream commit hash the fork was taken from (from `docs/BASELINE.md`), and the statement that the fork is one-time and is not synchronised. In `LICENSE` keep every existing copyright line exactly as it is and add the line `Copyright (c) 2026 DMCK96` directly below the last one. Rewrite the top of `README.md` to introduce Runeforge and keep one paragraph crediting FrameForge. After the rename the test file and its namespace are `Runeforge.Core.Tests`; update the `namespace` line and the allowlist's references accordingly (the test continues to ignore its own file).

- [ ] **Step 4: Run the whole suite**

Run: `dotnet build Runeforge.slnx -c Release -m:2` then `dotnet test Runeforge.slnx -c Release --no-build`
Expected: `0 Warning(s)`; both projects pass with counts equal to `BASELINE_CORE_TESTS` plus 2 and `BASELINE_DESKTOP_TESTS`.

- [ ] **Step 5: Run the smoke test again**

Run (with `RUNEFORGE_SMOKE_OUT` set): `dotnet run --project src/Runeforge.Desktop -c Release --no-build -- --smoke`
Expected: `SMOKE_PASS`.

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "chore: rename FrameForge to Runeforge and add attribution"
```

---

### Task 4: Test fixtures and the change set

**Files:**
- Create: `tests/Runeforge.Core.Tests/Editing/Fx.cs`, `tests/Runeforge.Core.Tests/Editing/ChangeSetTests.cs`, `src/Runeforge.Core/Editing/ChangeSet.cs`

**Interfaces:**
- Produces (`Runeforge.Core.Editing`):
  - `public sealed record ChangeSet(IReadOnlyList<string> Added, IReadOnlyList<string> Removed, IReadOnlyList<string> Changed, bool OrderChanged, bool MetadataChanged)` with `public bool IsEmpty { get; }` and `public static ChangeSet Empty { get; }` and `public static ChangeSet Between(Project before, Project after)`.
- Produces (tests, `Runeforge.Core.Tests.Editing`, `internal static class Fx`): `Frame(string name, string? parent = null, FrameKind kind = FrameKind.FRAME, double width = 100, double height = 100, string? relativeTo = null, double offsetX = 0, double offsetY = 0, bool setAllPoints = false) : FrameDef`; `Proj(params FrameDef[] frames) : Project`; `Locked(Project project, params string[] names) : Project`; `Names(Project project) : string[]`; `Offset(Project project, string name, double dx) : Project`; `Resolves(Project project) : bool`.

- [ ] **Step 1: Write the fixtures and the failing tests**

Create `tests/Runeforge.Core.Tests/Editing/Fx.cs`:

```csharp
using Runeforge.Core.Models;

namespace Runeforge.Core.Tests.Editing;

internal static class Fx
{
    public static FrameDef Frame(
        string name,
        string? parent = null,
        FrameKind kind = FrameKind.FRAME,
        double width = 100,
        double height = 100,
        string? relativeTo = null,
        double offsetX = 0,
        double offsetY = 0,
        bool setAllPoints = false) => new()
        {
            Name = name,
            Parent = parent,
            Kind = kind,
            Width = width,
            Height = height,
            Point = AnchorPoint.TOPLEFT,
            RelativeTo = relativeTo,
            RelativePoint = AnchorPoint.TOPLEFT,
            OffsetX = offsetX,
            OffsetY = offsetY,
            SetAllPoints = setAllPoints,
        };

    public static Project Proj(params FrameDef[] frames) => new() { Name = "t", Frames = frames };

    public static Project Locked(Project project, params string[] names) =>
        project with { Editor = project.Editor with { LockedElements = names } };

    public static string[] Names(Project project) => project.Frames.Select(f => f.Name).ToArray();

    public static Project Offset(Project project, string name, double dx) =>
        project with
        {
            Frames = project.Frames.Select(f => f.Name == name ? f with { OffsetX = f.OffsetX + dx } : f).ToArray(),
        };

    public static bool Resolves(Project project)
    {
        foreach (var frame in project.Frames)
        {
            var at = frame;
            var steps = 0;
            while (true)
            {
                var target = at.RelativeTo ?? at.Parent;
                if (target is null)
                {
                    break;
                }

                var next = project.Find(target);
                if (next is null || ++steps > project.Frames.Count)
                {
                    return false;
                }

                at = next;
            }
        }

        return true;
    }
}
```

Create `tests/Runeforge.Core.Tests/Editing/ChangeSetTests.cs`:

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>What changed between two projects, by frame name.</summary>
public class ChangeSetTests
{
    [Fact]
    public void IdenticalProjectsHaveAnEmptyChangeSet()
    {
        var project = Fx.Proj(Fx.Frame("A"));

        Assert.True(ChangeSet.Between(project, project).IsEmpty);
        Assert.True(ChangeSet.Empty.IsEmpty);
    }

    [Fact]
    public void AddedAndRemovedFramesAreReportedByName()
    {
        var before = Fx.Proj(Fx.Frame("A"), Fx.Frame("B"));
        var after = Fx.Proj(Fx.Frame("B"), Fx.Frame("C"));

        var changes = ChangeSet.Between(before, after);

        Assert.Equal(["C"], changes.Added);
        Assert.Equal(["A"], changes.Removed);
        Assert.Empty(changes.Changed);
        Assert.False(changes.IsEmpty);
    }

    [Fact]
    public void ChangedFramesAreReported()
    {
        var before = Fx.Proj(Fx.Frame("A"), Fx.Frame("B"));
        var after = before with { Frames = [before.Frames[0] with { OffsetX = 5 }, before.Frames[1]] };

        var changes = ChangeSet.Between(before, after);

        Assert.Equal(["A"], changes.Changed);
        Assert.Empty(changes.Added);
        Assert.Empty(changes.Removed);
        Assert.False(changes.OrderChanged);
    }

    [Fact]
    public void ReorderingReportsOrderChangedAndNothingElse()
    {
        var before = Fx.Proj(Fx.Frame("A"), Fx.Frame("B"), Fx.Frame("C"));
        var after = before with { Frames = [before.Frames[2], before.Frames[0], before.Frames[1]] };

        var changes = ChangeSet.Between(before, after);

        Assert.True(changes.OrderChanged);
        Assert.Empty(changes.Changed);
        Assert.Empty(changes.Added);
        Assert.Empty(changes.Removed);
    }

    [Fact]
    public void EditorMetadataChangesAreReported()
    {
        var before = Fx.Proj(Fx.Frame("A"));
        var after = before with { Editor = before.Editor with { Workspace = "other" } };

        var changes = ChangeSet.Between(before, after);

        Assert.True(changes.MetadataChanged);
        Assert.Empty(changes.Changed);
    }

    [Fact]
    public void ProjectNameAndScreenChangesCountAsMetadata()
    {
        var before = Fx.Proj(Fx.Frame("A"));

        Assert.True(ChangeSet.Between(before, before with { Name = "other" }).MetadataChanged);
        Assert.True(ChangeSet.Between(before, before with { Screen = new Screen(800, 600) }).MetadataChanged);
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~ChangeSetTests`
Expected: FAIL to compile (`ChangeSet` is not defined).

- [ ] **Step 3: Implement `ChangeSet`**

Behaviour: `Added` is the frame names present in `after` and not in `before`, in `after`'s order; `Removed` is the names in `before` and not in `after`, in `before`'s order; `Changed` is the names present in both whose `FrameDef` values are not equal (record equality), in `before`'s order; `OrderChanged` is true when the sequence of names common to both differs between the two lists; `MetadataChanged` is true when `Editor`, `Name` or `Screen` differ (a later task adds `Addon`). `IsEmpty` is true when all four lists are empty and both flags are false. `Empty` is the instance with empty lists and false flags. `Between` is a pure function of its arguments.

- [ ] **Step 4: Run to verify they pass**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~ChangeSetTests`
Expected: 6 tests pass, 0 warnings.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Editing tests/Runeforge.Core.Tests/Editing
git commit -m "feat(core): add a name-based change set between projects"
```

---

### Task 5: Frame names and anchor repair

**Files:**
- Create: `src/Runeforge.Core/Editing/FrameNames.cs`, `src/Runeforge.Core/Editing/AnchorGraph.cs`, `src/Runeforge.Core/Editing/AnchorRepair.cs`, `tests/Runeforge.Core.Tests/Editing/NamesAndAnchorsTests.cs`

**Interfaces:**
- Consumes: `Fx` (Task 4).
- Produces (`Runeforge.Core.Editing`): `public static class FrameNames { public static bool IsValid(string? name); public static string Unique(Project project, string baseName); }`; `public static class AnchorGraph { public static string? Target(FrameDef frame); public static bool WouldCycle(Project project, string frame, string? newTarget); }`; `public static class AnchorRepair { public static Project Fix(Project project); }`.

- [ ] **Step 1: Write the failing tests**

Create `tests/Runeforge.Core.Tests/Editing/NamesAndAnchorsTests.cs`:

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Name rules, anchor dependency checks and anchor repair.</summary>
public class NamesAndAnchorsTests
{
    [Theory]
    [InlineData("A", true)]
    [InlineData("_x1", true)]
    [InlineData("Main_Panel2", true)]
    [InlineData("", false)]
    [InlineData("1A", false)]
    [InlineData("A B", false)]
    [InlineData("A-B", false)]
    [InlineData("A$parent", false)]
    public void ValidatesIdentifiers(string name, bool expected)
    {
        Assert.Equal(expected, FrameNames.IsValid(name));
    }

    [Fact]
    public void NullIsNotAValidName()
    {
        Assert.False(FrameNames.IsValid(null));
    }

    [Fact]
    public void UniqueReturnsTheBaseNameWhenItIsFree()
    {
        Assert.Equal("Panel", FrameNames.Unique(Fx.Proj(Fx.Frame("Other")), "Panel"));
    }

    [Fact]
    public void UniqueAppendsACounterStartingAtTwo()
    {
        var project = Fx.Proj(Fx.Frame("Panel"));
        Assert.Equal("Panel2", FrameNames.Unique(project, "Panel"));

        var crowded = Fx.Proj(Fx.Frame("Panel"), Fx.Frame("Panel2"));
        Assert.Equal("Panel3", FrameNames.Unique(crowded, "Panel"));
    }

    [Fact]
    public void TheAnchorTargetIsRelativeToOtherwiseTheParent()
    {
        Assert.Equal("R", AnchorGraph.Target(Fx.Frame("A", parent: "P", relativeTo: "R")));
        Assert.Equal("P", AnchorGraph.Target(Fx.Frame("A", parent: "P")));
        Assert.Null(AnchorGraph.Target(Fx.Frame("A")));
    }

    [Fact]
    public void WouldCycleFollowsTheTargetChain()
    {
        var project = Fx.Proj(
            Fx.Frame("A"),
            Fx.Frame("B", relativeTo: "A"),
            Fx.Frame("C", relativeTo: "B"));

        Assert.True(AnchorGraph.WouldCycle(project, "A", "C"));
        Assert.True(AnchorGraph.WouldCycle(project, "A", "B"));
        Assert.True(AnchorGraph.WouldCycle(project, "A", "A"));
        Assert.False(AnchorGraph.WouldCycle(project, "C", "A"));
        Assert.False(AnchorGraph.WouldCycle(project, "A", null));
        Assert.False(AnchorGraph.WouldCycle(project, "A", "Missing"));
    }

    [Fact]
    public void AFrameDependsOnItsParentWhenItHasNoExplicitTarget()
    {
        var project = Fx.Proj(Fx.Frame("P"), Fx.Frame("K", parent: "P"));

        Assert.True(AnchorGraph.WouldCycle(project, "P", "K"));
    }

    [Fact]
    public void RepairPointsADanglingAnchorAtTheParent()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B", parent: "A", relativeTo: "Gone"));

        var fixedProject = AnchorRepair.Fix(project);

        Assert.Equal("A", fixedProject.Find("B")!.RelativeTo);
        Assert.True(Fx.Resolves(fixedProject));
    }

    [Fact]
    public void RepairClearsADanglingAnchorOnARootFrame()
    {
        var fixedProject = AnchorRepair.Fix(Fx.Proj(Fx.Frame("A", relativeTo: "Gone")));

        Assert.Null(fixedProject.Find("A")!.RelativeTo);
    }

    [Fact]
    public void RepairBreaksAnAnchorCycle()
    {
        var project = Fx.Proj(Fx.Frame("A", relativeTo: "B"), Fx.Frame("B", relativeTo: "A"));

        Assert.True(Fx.Resolves(AnchorRepair.Fix(project)));
    }

    [Fact]
    public void RepairFixesExtraAnchorsThatPointAtMissingFrames()
    {
        var frame = Fx.Frame("A") with
        {
            ExtraAnchors = [FrameAnchor.Create(AnchorPoint.RIGHT, "Gone", AnchorPoint.LEFT)],
        };

        var fixedProject = AnchorRepair.Fix(Fx.Proj(frame));

        Assert.Null(fixedProject.Find("A")!.ExtraAnchors[0].RelativeTo);
    }

    [Fact]
    public void RepairReturnsTheSameInstanceWhenNothingIsWrong()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B", parent: "A"));

        Assert.Same(project, AnchorRepair.Fix(project));
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~NamesAndAnchorsTests`
Expected: FAIL to compile (`FrameNames`, `AnchorGraph`, `AnchorRepair` are not defined).

- [ ] **Step 3: Implement**

Behaviour:
- `FrameNames.IsValid`: true only for a non-null string matching `[A-Za-z_][A-Za-z0-9_]*`. `FrameNames.Unique(project, baseName)`: `baseName` when no frame has it; otherwise `baseName` followed by 2, 3, 4 and so on, the first one no frame has.
- `AnchorGraph.Target(frame)`: `frame.RelativeTo ?? frame.Parent`. `AnchorGraph.WouldCycle(project, frame, newTarget)`: false when `newTarget` is null or names no frame; otherwise follow `Target` from `newTarget` (using the project's current frames) and return true if the walk reaches `frame` (including `newTarget == frame`); the walk stops at a null target, a missing frame or after `Frames.Count + 1` steps.
- `AnchorRepair.Fix(project)`: for each frame in list order, working on the progressively repaired project, if its `RelativeTo` is non-null and names a missing frame, or following `Target` from the frame returns to the frame, set `RelativeTo` to the frame's `Parent` (null for a root); do the same for every entry of `ExtraAnchors` whose `RelativeTo` names a missing frame (set it to the frame's `Parent`). Return the input instance unchanged when no frame needed repair; otherwise a new project sharing every untouched `FrameDef`.

- [ ] **Step 4: Run to verify they pass**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~NamesAndAnchorsTests`
Expected: all tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Editing tests/Runeforge.Core.Tests/Editing
git commit -m "feat(core): add frame name rules, anchor dependency checks and anchor repair"
```

---

### Task 6: The document, history and command base

**Files:**
- Create: `src/Runeforge.Core/Editing/ProjectCommand.cs`, `src/Runeforge.Core/Editing/CommandResult.cs`, `src/Runeforge.Core/Editing/Document.cs`, `tests/Runeforge.Core.Tests/Editing/DocumentTests.cs`

**Interfaces:**
- Consumes: `ChangeSet` (Task 4), `Fx` (Task 4).
- Produces (`Runeforge.Core.Editing`):
  - `public sealed class CommandRejectedException : Exception { public CommandRejectedException(string reason); }`
  - `public abstract record ProjectCommand { public abstract string Description { get; } public virtual string? CoalesceKey => null; public abstract Project Apply(Project project); }`
  - `public sealed record CommandResult(bool Ok, string Description, string? Error, ChangeSet Changes) { public static CommandResult Failure(string description, string error); }`
  - `public enum DocumentChangeKind { Executed, Undone, Redone, Reset }`
  - `public sealed class DocumentChangedEventArgs : EventArgs { public DocumentChangedEventArgs(DocumentChangeKind kind, ChangeSet changes, Project project, int version); public DocumentChangeKind Kind { get; } public ChangeSet Changes { get; } public Project Project { get; } public int Version { get; } }`
  - `public sealed class Document { public const int MaxHistory = 200; public Document(Project initial); public Project Project { get; } public int Version { get; } public bool CanUndo { get; } public bool CanRedo { get; } public string? UndoDescription { get; } public string? RedoDescription { get; } public event EventHandler<DocumentChangedEventArgs>? Changed; public CommandResult Execute(ProjectCommand command); public CommandResult Execute(string description, Func<Project, Project> change, string? coalesceKey = null); public bool Undo(); public bool Redo(); public IDisposable BeginBatch(string description); public void Reset(Project project); }`

- [ ] **Step 1: Write the failing tests**

Create `tests/Runeforge.Core.Tests/Editing/DocumentTests.cs`:

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>History, undo and redo, coalescing, batches and thread safety of the document.</summary>
public class DocumentTests
{
    private sealed record Reject(string Reason) : ProjectCommand
    {
        public override string Description => "Reject";

        public override Project Apply(Project project) => throw new CommandRejectedException(Reason);
    }

    private static Document Doc() => new(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

    [Fact]
    public void StartsCleanAtVersionZero()
    {
        var doc = Doc();

        Assert.False(doc.CanUndo);
        Assert.False(doc.CanRedo);
        Assert.Null(doc.UndoDescription);
        Assert.Null(doc.RedoDescription);
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void ExecuteAppliesTheChangeAndRecordsAnUndoStep()
    {
        var doc = Doc();
        var before = doc.Project;

        var result = doc.Execute("Nudge A", p => Fx.Offset(p, "A", 5));

        Assert.True(result.Ok);
        Assert.Equal("Nudge A", result.Description);
        Assert.Equal(["A"], result.Changes.Changed);
        Assert.Equal(5, doc.Project.Find("A")!.OffsetX);
        Assert.True(doc.CanUndo);
        Assert.Equal("Nudge A", doc.UndoDescription);
        Assert.Equal(1, doc.Version);
        Assert.NotEqual(before, doc.Project);
    }

    [Fact]
    public void UndoAndRedoRestoreTheExactProjects()
    {
        var doc = Doc();
        var before = doc.Project;
        doc.Execute("Nudge A", p => Fx.Offset(p, "A", 5));
        var after = doc.Project;

        Assert.True(doc.Undo());
        Assert.Equal(before, doc.Project);
        Assert.True(doc.CanRedo);
        Assert.Equal("Nudge A", doc.RedoDescription);
        Assert.False(doc.CanUndo);

        Assert.True(doc.Redo());
        Assert.Equal(after, doc.Project);
        Assert.Equal(3, doc.Version);
    }

    [Fact]
    public void UndoAndRedoDoNothingWhenThereIsNothingToDo()
    {
        var doc = Doc();

        Assert.False(doc.Undo());
        Assert.False(doc.Redo());
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void ANewCommandClearsTheRedoStack()
    {
        var doc = Doc();
        doc.Execute("One", p => Fx.Offset(p, "A", 1));
        doc.Undo();

        doc.Execute("Two", p => Fx.Offset(p, "B", 1));

        Assert.False(doc.CanRedo);
    }

    [Fact]
    public void ARejectedCommandChangesNothing()
    {
        var doc = Doc();

        var result = doc.Execute(new Reject("not allowed"));

        Assert.False(result.Ok);
        Assert.Equal("not allowed", result.Error);
        Assert.Equal(0, doc.Version);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void AChangeThatReturnsTheSameProjectIsANoOp()
    {
        var doc = Doc();

        var result = doc.Execute("Nothing", p => p);

        Assert.True(result.Ok);
        Assert.True(result.Changes.IsEmpty);
        Assert.False(doc.CanUndo);
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void AChangeThatReturnsAnEqualProjectIsANoOp()
    {
        var doc = Doc();

        var result = doc.Execute("Same again", p => p with { Name = p.Name });

        Assert.True(result.Ok);
        Assert.False(doc.CanUndo);
        Assert.Equal(0, doc.Version);
    }

    [Fact]
    public void AnUnexpectedExceptionPropagatesAndLeavesTheDocumentIntact()
    {
        var doc = Doc();
        doc.Execute("One", p => Fx.Offset(p, "A", 1));
        var project = doc.Project;
        var version = doc.Version;

        Assert.Throws<InvalidOperationException>(() =>
            doc.Execute("Boom", _ => throw new InvalidOperationException("bug")));

        Assert.Equal(project, doc.Project);
        Assert.Equal(version, doc.Version);
        Assert.Equal("One", doc.UndoDescription);
        Assert.True(doc.Execute("Still works", p => Fx.Offset(p, "A", 1)).Ok);
    }

    [Fact]
    public void ChangedIsRaisedForEveryKindOfChange()
    {
        var doc = Doc();
        var other = Fx.Proj(Fx.Frame("Z"));
        var events = new List<DocumentChangedEventArgs>();
        doc.Changed += (_, e) => events.Add(e);

        doc.Execute("Nudge", p => Fx.Offset(p, "A", 1));
        doc.Undo();
        doc.Redo();
        doc.Reset(other);

        Assert.Equal(
            [DocumentChangeKind.Executed, DocumentChangeKind.Undone, DocumentChangeKind.Redone, DocumentChangeKind.Reset],
            events.Select(e => e.Kind));
        Assert.Equal([1, 2, 3, 4], events.Select(e => e.Version));
        Assert.Equal(["A"], events[0].Changes.Changed);
        Assert.Equal(["A"], events[1].Changes.Changed);
        Assert.Equal(other, events[3].Project);
        Assert.Equal(["Z"], events[3].Changes.Added);
    }

    [Fact]
    public void ResetReplacesTheProjectAndClearsHistory()
    {
        var doc = Doc();
        doc.Execute("Nudge", p => Fx.Offset(p, "A", 1));
        doc.Undo();
        var other = Fx.Proj(Fx.Frame("Z"));

        doc.Reset(other);

        Assert.Equal(other, doc.Project);
        Assert.False(doc.CanUndo);
        Assert.False(doc.CanRedo);
    }

    [Fact]
    public void UndoStopsAtTheLoadedBoundary()
    {
        var doc = Doc();
        doc.Execute("Nudge", p => Fx.Offset(p, "A", 1));
        var other = Fx.Proj(Fx.Frame("Z"));
        doc.Reset(other);

        Assert.False(doc.Undo());
        Assert.Equal(other, doc.Project);
    }

    [Fact]
    public void ConsecutiveCommandsWithTheSameKeyBecomeOneUndoStep()
    {
        var doc = Doc();
        var start = doc.Project;

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Move A", p => Fx.Offset(p, "A", 2), "move:A");
        doc.Execute("Move A", p => Fx.Offset(p, "A", 3), "move:A");

        Assert.Equal(6, doc.Project.Find("A")!.OffsetX);
        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void DifferentKeysStaySeparateSteps()
    {
        var doc = Doc();

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Move B", p => Fx.Offset(p, "B", 1), "move:B");

        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void AnotherCommandBetweenBreaksTheRun()
    {
        var doc = Doc();

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Rename", p => p with { Name = "renamed" });
        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");

        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ACoalescedStepKeepsTheFirstDescriptionAndStillRaisesChanged()
    {
        var doc = Doc();
        var raised = 0;
        doc.Changed += (_, _) => raised++;

        doc.Execute("Move A", p => Fx.Offset(p, "A", 1), "move:A");
        doc.Execute("Move A again", p => Fx.Offset(p, "A", 1), "move:A");

        Assert.Equal("Move A", doc.UndoDescription);
        Assert.Equal(2, raised);
    }

    [Fact]
    public void ABatchGroupsCommandsIntoOneUndoStep()
    {
        var doc = Doc();
        var start = doc.Project;

        using (doc.BeginBatch("Build panel"))
        {
            doc.Execute("One", p => Fx.Offset(p, "A", 1));
            doc.Execute("Two", p => Fx.Offset(p, "B", 1));
        }

        Assert.Equal("Build panel", doc.UndoDescription);
        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void NestedBatchesOnlyCountTheOutermost()
    {
        var doc = Doc();

        using (doc.BeginBatch("Outer"))
        {
            using (doc.BeginBatch("Inner"))
            {
                doc.Execute("One", p => Fx.Offset(p, "A", 1));
            }

            doc.Execute("Two", p => Fx.Offset(p, "B", 1));
        }

        Assert.Equal("Outer", doc.UndoDescription);
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void AnEmptyBatchRecordsNothing()
    {
        var doc = Doc();

        using (doc.BeginBatch("Nothing"))
        {
        }

        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void UndoIsRefusedInsideABatch()
    {
        var doc = Doc();
        doc.Execute("Before", p => Fx.Offset(p, "A", 1));

        using (doc.BeginBatch("Work"))
        {
            Assert.False(doc.Undo());
        }
    }

    [Fact]
    public void ARejectionInsideABatchKeepsTheEarlierWork()
    {
        var doc = Doc();

        using (doc.BeginBatch("Work"))
        {
            doc.Execute("One", p => Fx.Offset(p, "A", 1));
            Assert.False(doc.Execute(new Reject("no")).Ok);
        }

        Assert.Equal(1, doc.Project.Find("A")!.OffsetX);
        Assert.True(doc.Undo());
        Assert.Equal(0, doc.Project.Find("A")!.OffsetX);
    }

    [Fact]
    public void HistoryIsCappedAtTwoHundredSteps()
    {
        var doc = Doc();

        for (var i = 0; i < 250; i++)
        {
            doc.Execute("Step", p => Fx.Offset(p, "A", 1));
        }

        var undone = 0;
        while (doc.Undo())
        {
            undone++;
        }

        Assert.Equal(Document.MaxHistory, undone);
        Assert.Equal(50, doc.Project.Find("A")!.OffsetX);
    }

    [Fact]
    public void HandlersMayReadTheDocumentWithoutDeadlock()
    {
        var doc = Doc();
        var observed = 0.0;
        doc.Changed += (_, _) =>
        {
            observed = doc.Project.Find("A")!.OffsetX;
            _ = doc.CanUndo;
            _ = doc.Version;
        };

        var finished = Task.Run(() => doc.Execute("Nudge", p => Fx.Offset(p, "A", 7))).Wait(TimeSpan.FromSeconds(5));

        Assert.True(finished);
        Assert.Equal(7, observed);
    }

    [Fact]
    public void ConcurrentExecutionsAllLandAndHistoryStaysConsistent()
    {
        var doc = Doc();

        var tasks = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                doc.Execute("Add", p => Fx.Offset(p, "A", 1));
            }
        })).ToArray();
        Task.WaitAll(tasks);

        Assert.Equal(400, doc.Project.Find("A")!.OffsetX);
        Assert.Equal(400, doc.Version);

        var undone = 0;
        while (doc.Undo())
        {
            undone++;
        }

        Assert.Equal(Document.MaxHistory, undone);
        Assert.Equal(200, doc.Project.Find("A")!.OffsetX);
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~DocumentTests`
Expected: FAIL to compile (`Document` and the command types are not defined).

- [ ] **Step 3: Implement**

Behaviour:
- `CommandRejectedException` carries the reason as its `Message`. `ProjectCommand.CoalesceKey` defaults to null. `CommandResult.Failure(description, error)` has `Ok` false, the given `Error`, and `ChangeSet.Empty`.
- `Document` keeps the current `Project`, an undo stack and a redo stack of entries `(Project Before, Project After, string Description, string? CoalesceKey)`, a version counter and one lock object. Every public member takes the lock; `Changed` handlers are invoked after the lock is released, on the calling thread.
- `Execute(string description, Func<Project, Project> change, string? coalesceKey)`: under the lock, call `change(current)`. If it throws `CommandRejectedException`, return `CommandResult.Failure(description, exception.Message)` with nothing changed. Any other exception propagates and leaves every field untouched (compute the new state before assigning anything). If the result is the same instance as the current project or equal to it (`Project` value equality), return success with `ChangeSet.Empty` and change nothing, not even the version. Otherwise compute `ChangeSet.Between(old, new)`, set the current project, increment the version, clear the redo stack, and record history: inside a batch no entry is created; outside a batch, if `coalesceKey` is non-null and equals the key of the entry on top of the undo stack, replace that entry's `After` with the new project and keep its `Before` and `Description`; otherwise push a new entry and, when the stack exceeds `MaxHistory`, drop the oldest entry. Raise `Changed` with kind `Executed` in every success case that changed the project.
- `Execute(ProjectCommand)`: delegates with `command.Description`, `command.Apply` and `command.CoalesceKey`.
- `Undo`: false when the stack is empty or a batch is open; otherwise pop the entry, set the current project to `Before`, push the entry onto the redo stack, increment the version, raise `Changed` with kind `Undone` and `ChangeSet.Between(entry.After, entry.Before)`. `Redo` mirrors it with kind `Redone` and `ChangeSet.Between(entry.Before, entry.After)`. `UndoDescription` and `RedoDescription` are the top entries' descriptions or null.
- `BeginBatch(description)`: increments a depth counter and remembers the project at the outermost start; disposing the returned object decrements the counter, and when it reaches zero pushes one entry `(startProject, current, description, null)` if the project changed (applying the cap), clearing the redo stack. Disposing twice is harmless.
- `Reset(project)`: replace the current project, clear both stacks and any open batch state, increment the version, raise `Changed` with kind `Reset` and `ChangeSet.Between(old, new)`.

- [ ] **Step 4: Run to verify they pass**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~DocumentTests`
Expected: all tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Editing tests/Runeforge.Core.Tests/Editing
git commit -m "feat(core): add the document with undo, redo, coalescing and batches"
```

---

### Task 7: Create, delete and rename commands

**Files:**
- Create: `src/Runeforge.Core/Editing/CreateFrame.cs`, `src/Runeforge.Core/Editing/DeleteFrame.cs`, `src/Runeforge.Core/Editing/RenameFrame.cs`, `tests/Runeforge.Core.Tests/Editing/CreateDeleteRenameTests.cs`

**Interfaces:**
- Consumes: `Document`, `ProjectCommand`, `CommandRejectedException` (Task 6); `FrameNames`, `AnchorGraph`, `AnchorRepair` (Task 5); `FrameHierarchy` (existing, `Runeforge.Core.Geometry`); `Fx` (Task 4).
- Produces: `public sealed record CreateFrame(string Name, string? Parent, FrameKind Kind = FrameKind.FRAME, double Width = 100, double Height = 100) : ProjectCommand`; `public sealed record DeleteFrame(string Name, bool KeepChildren = false) : ProjectCommand`; `public sealed record RenameFrame(string Name, string NewName) : ProjectCommand`.

- [ ] **Step 1: Write the failing tests**

Create `tests/Runeforge.Core.Tests/Editing/CreateDeleteRenameTests.cs`:

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Creating, deleting and renaming frames keeps names, parents, anchors and editor metadata consistent.</summary>
public class CreateDeleteRenameTests
{
    private static Document Doc(Project project) => new(project);

    [Fact]
    public void CreateAddsAChildAnchoredToItsParentsCorner()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        var result = doc.Execute(new CreateFrame("Child", "Main", FrameKind.BUTTON, 80, 20));

        Assert.True(result.Ok);
        var child = doc.Project.Find("Child")!;
        Assert.Equal("Main", child.Parent);
        Assert.Equal(FrameKind.BUTTON, child.Kind);
        Assert.Equal(80, child.Width);
        Assert.Equal(20, child.Height);
        Assert.Equal(AnchorPoint.TOPLEFT, child.Point);
        Assert.Equal("Main", child.RelativeTo);
        Assert.Equal(AnchorPoint.TOPLEFT, child.RelativePoint);
        Assert.Equal(0, child.OffsetX);
        Assert.Equal(0, child.OffsetY);
        Assert.Equal(["Child"], result.Changes.Added);
        Assert.Equal(["Main", "Child"], Fx.Names(doc.Project));
    }

    [Fact]
    public void CreateAtTheRootHasNoParentAndNoAnchorTarget()
    {
        var doc = Doc(Fx.Proj());

        Assert.True(doc.Execute(new CreateFrame("Top", null)).Ok);

        var top = doc.Project.Find("Top")!;
        Assert.Null(top.Parent);
        Assert.Null(top.RelativeTo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1x")]
    [InlineData("a b")]
    public void CreateRefusesInvalidNames(string name)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        var result = doc.Execute(new CreateFrame(name, "Main"));

        Assert.False(result.Ok);
        Assert.Contains("name", result.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void CreateRefusesAnExistingName()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        var result = doc.Execute(new CreateFrame("Main", null));

        Assert.False(result.Ok);
        Assert.Contains("exists", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CreateRefusesAMissingParent()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));

        Assert.False(doc.Execute(new CreateFrame("Child", "Nope")).Ok);
    }

    [Theory]
    [InlineData(FrameKind.TEXTURE)]
    [InlineData(FrameKind.FONTSTRING)]
    public void CreateRefusesAParentThatCannotHoldFrames(FrameKind parentKind)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Leaf", kind: parentKind)));

        var result = doc.Execute(new CreateFrame("Child", "Leaf"));

        Assert.False(result.Ok);
        Assert.Contains("cannot hold", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CreateCanBeUndone()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main")));
        var before = doc.Project;
        doc.Execute(new CreateFrame("Child", "Main"));

        Assert.True(doc.Undo());

        Assert.Equal(before, doc.Project);
    }

    [Fact]
    public void DeleteRemovesTheWholeSubtree()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "A"),
            Fx.Frame("C", parent: "Main")));

        var result = doc.Execute(new DeleteFrame("A"));

        Assert.True(result.Ok);
        Assert.Equal(["Main", "C"], Fx.Names(doc.Project));
        Assert.Equal(["A", "B"], result.Changes.Removed);
    }

    [Fact]
    public void DeleteKeepingChildrenReparentsThemToTheDeletedFramesParent()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "A"),
            Fx.Frame("C", parent: "Main")));

        Assert.True(doc.Execute(new DeleteFrame("A", KeepChildren: true)).Ok);

        Assert.Equal(["Main", "B", "C"], Fx.Names(doc.Project));
        Assert.Equal("Main", doc.Project.Find("B")!.Parent);
        Assert.Equal("Main", AnchorGraph.Target(doc.Project.Find("B")!));
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void DeleteRepairsAnchorsThatPointedAtRemovedFrames()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "Main", relativeTo: "A")));

        Assert.True(doc.Execute(new DeleteFrame("A")).Ok);

        Assert.Equal("Main", AnchorGraph.Target(doc.Project.Find("B")!));
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void DeleteRepairsExtraAnchorsThatPointedAtRemovedFrames()
    {
        var x = Fx.Frame("X", parent: "Main") with
        {
            ExtraAnchors = [FrameAnchor.Create(AnchorPoint.RIGHT, "A", AnchorPoint.LEFT)],
        };
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main"), x));

        Assert.True(doc.Execute(new DeleteFrame("A")).Ok);

        Assert.NotEqual("A", doc.Project.Find("X")!.ExtraAnchors[0].RelativeTo);
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void DeleteCleansEditorMetadata()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B")) with
        {
            Editor = new EditorMetadata
            {
                DesignObjects = [new DesignObjectMetadata { FrameName = "A" }, new DesignObjectMetadata { FrameName = "B" }],
                Groups = [new EditorGroup { Name = "g", Members = ["A", "B"] }],
                DesignOrder = ["A", "B"],
            },
        };
        var doc = Doc(project);

        Assert.True(doc.Execute(new DeleteFrame("A")).Ok);

        Assert.Equal(["B"], doc.Project.Editor.DesignObjects.Select(d => d.FrameName));
        Assert.Equal(["B"], doc.Project.Editor.Groups[0].Members);
        Assert.Equal(["B"], doc.Project.Editor.DesignOrder);
    }

    [Fact]
    public void DeleteRefusesALockedFrameAndALockedDescendant()
    {
        var project = Fx.Locked(
            Fx.Proj(Fx.Frame("A"), Fx.Frame("B", parent: "A")),
            "B");
        var doc = Doc(project);

        var result = doc.Execute(new DeleteFrame("A"));

        Assert.False(result.Ok);
        Assert.Contains("locked", result.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["A", "B"], Fx.Names(doc.Project));
    }

    [Fact]
    public void DeleteRefusesAMissingFrame()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.False(doc.Execute(new DeleteFrame("Nope")).Ok);
    }

    [Fact]
    public void RenameUpdatesEveryReferenceToTheFrame()
    {
        var b = Fx.Frame("B", parent: "A", relativeTo: "A") with
        {
            ExtraAnchors = [FrameAnchor.Create(AnchorPoint.RIGHT, "A", AnchorPoint.LEFT)],
        };
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main"), b));

        var result = doc.Execute(new RenameFrame("A", "Panel"));

        Assert.True(result.Ok);
        Assert.Null(doc.Project.Find("A"));
        Assert.Equal("Main", doc.Project.Find("Panel")!.Parent);
        var renamed = doc.Project.Find("B")!;
        Assert.Equal("Panel", renamed.Parent);
        Assert.Equal("Panel", renamed.RelativeTo);
        Assert.Equal("Panel", renamed.ExtraAnchors[0].RelativeTo);
        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void RenameUpdatesEditorMetadata()
    {
        var project = Fx.Proj(Fx.Frame("A"), Fx.Frame("B")) with
        {
            Editor = new EditorMetadata
            {
                DesignObjects = [new DesignObjectMetadata { FrameName = "A" }],
                Groups = [new EditorGroup { Name = "g", Members = ["A", "B"] }],
                DesignOrder = ["A", "B"],
            },
        };
        var doc = Doc(project);

        Assert.True(doc.Execute(new RenameFrame("A", "Panel")).Ok);

        Assert.Equal(["Panel"], doc.Project.Editor.DesignObjects.Select(d => d.FrameName));
        Assert.Equal(["Panel", "B"], doc.Project.Editor.Groups[0].Members);
        Assert.Equal(["Panel", "B"], doc.Project.Editor.DesignOrder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("9lives")]
    [InlineData("has space")]
    public void RenameRefusesInvalidNames(string newName)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        var result = doc.Execute(new RenameFrame("A", newName));

        Assert.False(result.Ok);
        Assert.NotNull(doc.Project.Find("A"));
    }

    [Fact]
    public void RenameRefusesAnExistingName()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        var result = doc.Execute(new RenameFrame("A", "B"));

        Assert.False(result.Ok);
        Assert.Contains("exists", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RenameToTheSameNameIsANoOp()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        var result = doc.Execute(new RenameFrame("A", "A"));

        Assert.True(result.Ok);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void RenameRefusesALockedFrameAndAMissingFrame()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        Assert.False(doc.Execute(new RenameFrame("A", "B")).Ok);
        Assert.False(doc.Execute(new RenameFrame("Nope", "B")).Ok);
    }

    [Fact]
    public void RenameKeepsTheImportedSourceName()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A") with { SourceName = "OriginalName" }));

        Assert.True(doc.Execute(new RenameFrame("A", "Panel")).Ok);

        Assert.Equal("OriginalName", doc.Project.Find("Panel")!.SourceName);
    }

    [Fact]
    public void RenameKeepsTheFramesPositionInTheList()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B"), Fx.Frame("C")));

        Assert.True(doc.Execute(new RenameFrame("B", "Middle")).Ok);

        Assert.Equal(["A", "Middle", "C"], Fx.Names(doc.Project));
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~CreateDeleteRenameTests`
Expected: FAIL to compile (`CreateFrame`, `DeleteFrame`, `RenameFrame` are not defined).

- [ ] **Step 3: Implement**

Behaviour (every refusal throws `CommandRejectedException` with a message containing the quoted word):
- `CreateFrame`: description `Create <Name>`. Refuse with a message containing "name" when `FrameNames.IsValid(Name)` is false; with "exists" when a frame already has that name; when `Parent` is non-null and names no frame (message containing "not found"); when the parent's kind is `TEXTURE` or `FONTSTRING` (message containing "cannot hold"). Otherwise append a new `FrameDef` at the end of the list with `Name`, `Parent`, `Kind`, `Width`, `Height`, `Point = TOPLEFT`, `RelativeTo = Parent`, `RelativePoint = TOPLEFT`, offsets 0 (for a root frame `RelativeTo` is null).
- `DeleteFrame`: description `Delete <Name>`. Refuse when the frame is missing, or when it or any frame in its subtree (`FrameHierarchy.Subtree`) is locked (`project.Editor.IsLocked`, message containing "locked"). With `KeepChildren` false remove the whole subtree; with `KeepChildren` true remove only the frame and set each direct child's `Parent` to the deleted frame's `Parent`. In both cases remove the removed names from `Editor.DesignObjects` (by `FrameName`), from every `Editor.Groups[*].Members`, from `Editor.LockedElements` and from `Editor.DesignOrder`, then run `AnchorRepair.Fix` so anchors that targeted removed frames resolve to the frame's parent.
- `RenameFrame`: description `Rename <Name> to <NewName>`. A `NewName` equal to `Name` returns the project unchanged. Refuse: missing frame; locked frame ("locked"); invalid `NewName` ("name"); `NewName` already used by another frame ("exists"). Rename in place (same list position) and rewrite every `Parent`, `RelativeTo` and `ExtraAnchors[*].RelativeTo` equal to the old name, plus `Editor.DesignObjects[*].FrameName`, `Editor.Groups[*].Members`, `Editor.LockedElements` and `Editor.DesignOrder`. `SourceName` is untouched.

- [ ] **Step 4: Run to verify they pass**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~CreateDeleteRenameTests`
Expected: all tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Editing tests/Runeforge.Core.Tests/Editing
git commit -m "feat(core): add create, delete and rename commands"
```

---

### Task 8: Reparent, reorder and duplicate commands

**Files:**
- Create: `src/Runeforge.Core/Editing/ReparentFrame.cs`, `src/Runeforge.Core/Editing/ReorderFrame.cs`, `src/Runeforge.Core/Editing/DuplicateFrame.cs`, `tests/Runeforge.Core.Tests/Editing/ReparentReorderDuplicateTests.cs`

**Interfaces:**
- Consumes: Tasks 4 to 7.
- Produces: `public sealed record ReparentFrame(string Name, string? NewParent) : ProjectCommand`; `public enum ReorderMode { Forward, Backward, ToFront, ToBack }`; `public sealed record ReorderFrame(string Name, ReorderMode Mode) : ProjectCommand`; `public sealed record DuplicateFrame(string Name, string? NewName = null) : ProjectCommand`.

- [ ] **Step 1: Write the failing tests**

Create `tests/Runeforge.Core.Tests/Editing/ReparentReorderDuplicateTests.cs`:

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Geometry;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Moving frames in the hierarchy, changing draw order and copying subtrees.</summary>
public class ReparentReorderDuplicateTests
{
    private static Document Doc(Project project) => new(project);

    private static string[] Siblings(Project project, string? parent) =>
        FrameHierarchy.Children(project, parent).Select(f => f.Name).ToArray();

    [Fact]
    public void ReparentMovesTheFrameAndParksItAtTheNewParentsCorner()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main", relativeTo: "Main", offsetX: 40, offsetY: -20),
            Fx.Frame("B", parent: "Main")));

        var result = doc.Execute(new ReparentFrame("A", "B"));

        Assert.True(result.Ok);
        var a = doc.Project.Find("A")!;
        Assert.Equal("B", a.Parent);
        Assert.Equal("B", a.RelativeTo);
        Assert.Equal(AnchorPoint.TOPLEFT, a.Point);
        Assert.Equal(AnchorPoint.TOPLEFT, a.RelativePoint);
        Assert.Equal(0, a.OffsetX);
        Assert.Equal(0, a.OffsetY);
        Assert.Equal(["A"], Siblings(doc.Project, "B"));
    }

    [Fact]
    public void ReparentToTheRootClearsTheParentAndAnchorTarget()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main", relativeTo: "Main")));

        Assert.True(doc.Execute(new ReparentFrame("A", null)).Ok);

        Assert.Null(doc.Project.Find("A")!.Parent);
        Assert.Null(doc.Project.Find("A")!.RelativeTo);
    }

    [Fact]
    public void ReparentPutsTheFrameLastAmongItsNewSiblings()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "Main"),
            Fx.Frame("C", parent: "B")));

        Assert.True(doc.Execute(new ReparentFrame("A", "B")).Ok);

        Assert.Equal(["C", "A"], Siblings(doc.Project, "B"));
    }

    [Fact]
    public void ReparentKeepsTheFramesDescendantsAttachedToIt()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("A1", parent: "A"),
            Fx.Frame("B", parent: "Main")));

        Assert.True(doc.Execute(new ReparentFrame("A", "B")).Ok);

        Assert.Equal("A", doc.Project.Find("A1")!.Parent);
    }

    [Fact]
    public void ReparentRefusesCyclesAndSelf()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main")));

        Assert.False(doc.Execute(new ReparentFrame("Main", "A")).Ok);
        Assert.False(doc.Execute(new ReparentFrame("A", "A")).Ok);
        Assert.False(doc.CanUndo);
    }

    [Theory]
    [InlineData(FrameKind.TEXTURE)]
    [InlineData(FrameKind.FONTSTRING)]
    public void ReparentRefusesAParentThatCannotHoldFrames(FrameKind kind)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("Leaf", kind: kind)));

        var result = doc.Execute(new ReparentFrame("A", "Leaf"));

        Assert.False(result.Ok);
        Assert.Contains("cannot hold", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReparentRefusesLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")), "A"));

        Assert.False(doc.Execute(new ReparentFrame("A", "B")).Ok);
        Assert.False(doc.Execute(new ReparentFrame("Nope", "B")).Ok);
        Assert.False(doc.Execute(new ReparentFrame("B", "Nope")).Ok);
    }

    [Fact]
    public void ReparentToTheCurrentParentIsANoOp()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main", offsetX: 9)));

        var result = doc.Execute(new ReparentFrame("A", "Main"));

        Assert.True(result.Ok);
        Assert.False(doc.CanUndo);
        Assert.Equal(9, doc.Project.Find("A")!.OffsetX);
    }

    [Fact]
    public void ReparentNeverLeavesAnAnchorCycleBehind()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("B", parent: "Main", relativeTo: "A")));

        Assert.True(doc.Execute(new ReparentFrame("A", "B")).Ok);

        Assert.True(Fx.Resolves(doc.Project));
    }

    [Fact]
    public void ReorderMovesAFrameOnePlaceAmongItsSiblings()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", "Main"), Fx.Frame("B", "Main"), Fx.Frame("C", "Main")));

        Assert.True(doc.Execute(new ReorderFrame("A", ReorderMode.Forward)).Ok);
        Assert.Equal(["B", "A", "C"], Siblings(doc.Project, "Main"));

        Assert.True(doc.Execute(new ReorderFrame("C", ReorderMode.Backward)).Ok);
        Assert.Equal(["B", "C", "A"], Siblings(doc.Project, "Main"));
    }

    [Fact]
    public void ReorderCanSendToTheExtremes()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", "Main"), Fx.Frame("B", "Main"), Fx.Frame("C", "Main")));

        Assert.True(doc.Execute(new ReorderFrame("A", ReorderMode.ToFront)).Ok);
        Assert.Equal(["B", "C", "A"], Siblings(doc.Project, "Main"));

        Assert.True(doc.Execute(new ReorderFrame("C", ReorderMode.ToBack)).Ok);
        Assert.Equal(["C", "B", "A"], Siblings(doc.Project, "Main"));
    }

    [Fact]
    public void ReorderOnlyChangesTheOrderOfSiblingsNotTheirDescendants()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("X", parent: "A"), Fx.Frame("B")));

        Assert.True(doc.Execute(new ReorderFrame("A", ReorderMode.Forward)).Ok);

        Assert.Equal(["B", "A"], Siblings(doc.Project, null));
        Assert.Equal("A", doc.Project.Find("X")!.Parent);
    }

    [Fact]
    public void ReorderRefusesAtTheBoundaries()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        var front = doc.Execute(new ReorderFrame("B", ReorderMode.Forward));
        var back = doc.Execute(new ReorderFrame("A", ReorderMode.Backward));

        Assert.False(front.Ok);
        Assert.Contains("front", front.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(back.Ok);
        Assert.Contains("back", back.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ReorderRefusesLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")), "A"));

        Assert.False(doc.Execute(new ReorderFrame("A", ReorderMode.Forward)).Ok);
        Assert.False(doc.Execute(new ReorderFrame("Nope", ReorderMode.Forward)).Ok);
    }

    [Fact]
    public void DuplicateCopiesTheSubtreeWithUniqueNames()
    {
        var doc = Doc(Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("A", parent: "Main"),
            Fx.Frame("A1", parent: "A", relativeTo: "A", offsetX: 5)));

        var result = doc.Execute(new DuplicateFrame("A"));

        Assert.True(result.Ok);
        Assert.Equal(["Main", "A", "A1", "A_copy", "A1_copy"], Fx.Names(doc.Project));
        var root = doc.Project.Find("A_copy")!;
        var child = doc.Project.Find("A1_copy")!;
        Assert.Equal("Main", root.Parent);
        Assert.Equal("A_copy", child.Parent);
        Assert.Equal("A_copy", child.RelativeTo);
        Assert.Equal(5, child.OffsetX);
    }

    [Fact]
    public void DuplicateUsesAnExplicitNameForTheRootOnly()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("A1", parent: "A")));

        Assert.True(doc.Execute(new DuplicateFrame("A", "Panel")).Ok);

        Assert.Equal(["A", "A1", "Panel", "A1_copy"], Fx.Names(doc.Project));
        Assert.Equal("Panel", doc.Project.Find("A1_copy")!.Parent);
    }

    [Fact]
    public void DuplicatingTwiceKeepsNamesUnique()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        doc.Execute(new DuplicateFrame("A"));
        doc.Execute(new DuplicateFrame("A"));

        Assert.Equal(["A", "A_copy", "A_copy2"], Fx.Names(doc.Project));
    }

    [Fact]
    public void DuplicateCopiesDesignObjectMetadataButNotLocksOrImportIdentity()
    {
        var project = Fx.Locked(
            Fx.Proj(Fx.Frame("A") with { SourceName = "Orig" }),
            "A") with
        {
            Editor = new EditorMetadata
            {
                LockedElements = ["A"],
                DesignObjects = [new DesignObjectMetadata { FrameName = "A", DisplayName = "Pretty" }],
            },
        };
        var doc = Doc(project);

        Assert.True(doc.Execute(new DuplicateFrame("A")).Ok);

        Assert.Null(doc.Project.Find("A_copy")!.SourceName);
        Assert.False(doc.Project.Editor.IsLocked("A_copy"));
        Assert.Equal("Pretty", doc.Project.Editor.DesignObjectFor("A_copy")!.DisplayName);
    }

    [Fact]
    public void DuplicateRefusesBadNamesAndMissingFrames()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        Assert.False(doc.Execute(new DuplicateFrame("Nope")).Ok);
        Assert.False(doc.Execute(new DuplicateFrame("A", "bad name")).Ok);
        Assert.False(doc.Execute(new DuplicateFrame("A", "B")).Ok);
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~ReparentReorderDuplicateTests`
Expected: FAIL to compile.

- [ ] **Step 3: Implement**

Behaviour (refusals throw `CommandRejectedException` with the quoted word in the message):
- `ReparentFrame`: description `Move <Name> under <NewParent or the root>`. Refuse: missing frame or missing new parent ("not found"); locked frame ("locked"); `NewParent == Name` or `FrameHierarchy.WouldCreateCycle(project, Name, NewParent)` ("cycle"); new parent kind `TEXTURE` or `FONTSTRING` ("cannot hold"). When the frame's `Parent` already equals `NewParent` return the project unchanged. Otherwise set `Parent = NewParent`, `Point = TOPLEFT`, `RelativeTo = NewParent`, `RelativePoint = TOPLEFT`, offsets 0, move the frame to the end of the list (so it is last among its new siblings; its descendants keep their list positions and parents), then `AnchorRepair.Fix`.
- `ReorderFrame`: description `Reorder <Name>`. Refuse a missing frame ("not found") and a locked frame ("locked"). Siblings are the frames with the same `Parent` in list order. `Forward` swaps the frame's list slot with the next sibling's slot; `Backward` with the previous sibling's; `ToFront` moves the frame to the slot after the last sibling's (it becomes the last sibling); `ToBack` to the slot of the first sibling (it becomes the first). If the move would change nothing refuse with "already at the front" (`Forward`, `ToFront`) or "already at the back" (`Backward`, `ToBack`). Only list positions of siblings change; descendants and other frames keep their positions relative to their own parents.
- `DuplicateFrame`: description `Duplicate <Name>`. Refuse a missing frame ("not found"), an invalid `NewName` ("name") or a `NewName` already used ("exists"). Copy the frame and its whole subtree: the root copy is named `NewName` or `FrameNames.Unique(project, Name + "_copy")`; every descendant copy is named `FrameNames.Unique(project, original + "_copy")` computed against the project including copies already made. Copies keep kind, size, anchors and offsets, visual and everything else, except: `Parent` of the root copy is the original's parent, `Parent` and `RelativeTo` of descendants map to their copy when the target is inside the copied subtree (otherwise unchanged), `SourceName`, `SourceLocation` and `Anonymous` are cleared. Append all copies to the end of the list in subtree order. Copy each design object entry whose `FrameName` was copied (renamed to the copy). Locks and group memberships are not copied.

- [ ] **Step 4: Run to verify they pass**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~ReparentReorderDuplicateTests`
Expected: all tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Editing tests/Runeforge.Core.Tests/Editing
git commit -m "feat(core): add reparent, reorder and duplicate commands"
```

---

### Task 9: Geometry and property commands

**Files:**
- Create: `src/Runeforge.Core/Editing/SetAnchor.cs`, `src/Runeforge.Core/Editing/MoveFrameBy.cs`, `src/Runeforge.Core/Editing/ResizeFrame.cs`, `src/Runeforge.Core/Editing/SetVisible.cs`, `src/Runeforge.Core/Editing/SetTextureFile.cs`, `src/Runeforge.Core/Editing/SetTextLiteral.cs`, `tests/Runeforge.Core.Tests/Editing/GeometryAndPropertyTests.cs`

**Interfaces:**
- Consumes: Tasks 4 to 8.
- Produces: `public sealed record SetAnchor(string Name, AnchorPoint Point, string? RelativeTo, AnchorPoint RelativePoint, double OffsetX, double OffsetY) : ProjectCommand`; `public sealed record MoveFrameBy(string Name, double DeltaX, double DeltaY) : ProjectCommand` (coalesce key `move:<Name>`); `public sealed record ResizeFrame(string Name, double Width, double Height) : ProjectCommand` (coalesce key `resize:<Name>`); `public sealed record SetVisible(string Name, bool Visible) : ProjectCommand`; `public sealed record SetTextureFile(string Name, string? File) : ProjectCommand`; `public sealed record SetTextLiteral(string Name, string? Text) : ProjectCommand`.

- [ ] **Step 1: Write the failing tests**

Create `tests/Runeforge.Core.Tests/Editing/GeometryAndPropertyTests.cs`:

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Anchors, size, visibility, texture and text edits, with their refusals.</summary>
public class GeometryAndPropertyTests
{
    private static Document Doc(Project project) => new(project);

    [Fact]
    public void SetAnchorWritesEveryAnchorField()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("Main"), Fx.Frame("A", parent: "Main"), Fx.Frame("B", parent: "Main")));

        var result = doc.Execute(new SetAnchor("B", AnchorPoint.CENTER, "A", AnchorPoint.BOTTOM, 3, -4));

        Assert.True(result.Ok);
        var b = doc.Project.Find("B")!;
        Assert.Equal(AnchorPoint.CENTER, b.Point);
        Assert.Equal("A", b.RelativeTo);
        Assert.Equal(AnchorPoint.BOTTOM, b.RelativePoint);
        Assert.Equal(3, b.OffsetX);
        Assert.Equal(-4, b.OffsetY);
    }

    [Fact]
    public void SetAnchorAcceptsANullTarget()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A", relativeTo: "B"), Fx.Frame("B")));

        Assert.True(doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 0, 0)).Ok);

        Assert.Null(doc.Project.Find("A")!.RelativeTo);
    }

    [Fact]
    public void SetAnchorRefusesMissingTargetsSelfAndCycles()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B", relativeTo: "A")));

        Assert.False(doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, "Nope", AnchorPoint.TOPLEFT, 0, 0)).Ok);
        Assert.False(doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, "A", AnchorPoint.TOPLEFT, 0, 0)).Ok);
        var cycle = doc.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, "B", AnchorPoint.TOPLEFT, 0, 0));
        Assert.False(cycle.Ok);
        Assert.Contains("cycle", cycle.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void SetAnchorRefusesSetAllPointsLockedAndMissingFrames()
    {
        var setAll = Doc(Fx.Proj(Fx.Frame("A", setAllPoints: true)));
        var locked = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        var refused = setAll.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 1, 1));
        Assert.False(refused.Ok);
        Assert.Contains("SetAllPoints", refused.Error!);
        Assert.False(locked.Execute(new SetAnchor("A", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 1, 1)).Ok);
        Assert.False(setAll.Execute(new SetAnchor("Nope", AnchorPoint.TOPLEFT, null, AnchorPoint.TOPLEFT, 1, 1)).Ok);
    }

    [Fact]
    public void MoveByAddsToTheOffsets()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A", offsetX: 10, offsetY: -5)));

        Assert.True(doc.Execute(new MoveFrameBy("A", 2, 3)).Ok);

        Assert.Equal(12, doc.Project.Find("A")!.OffsetX);
        Assert.Equal(-2, doc.Project.Find("A")!.OffsetY);
    }

    [Fact]
    public void ConsecutiveMovesOfTheSameFrameAreOneUndoStep()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));
        var start = doc.Project;

        doc.Execute(new MoveFrameBy("A", 1, 0));
        doc.Execute(new MoveFrameBy("A", 1, 0));
        doc.Execute(new MoveFrameBy("A", 1, 0));

        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void MovesOfDifferentFramesAreSeparateUndoSteps()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A"), Fx.Frame("B")));

        doc.Execute(new MoveFrameBy("A", 1, 0));
        doc.Execute(new MoveFrameBy("B", 1, 0));

        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void MoveRefusesSetAllPointsLockedMissingAndNonFiniteValues()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A", setAllPoints: true), Fx.Frame("B"), Fx.Frame("C")), "B"));

        Assert.False(doc.Execute(new MoveFrameBy("A", 1, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("B", 1, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("Nope", 1, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("C", double.NaN, 1)).Ok);
        Assert.False(doc.Execute(new MoveFrameBy("C", 1, double.PositiveInfinity)).Ok);
    }

    [Fact]
    public void ResizeSetsTheSize()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.True(doc.Execute(new ResizeFrame("A", 320, 200)).Ok);

        Assert.Equal(320, doc.Project.Find("A")!.Width);
        Assert.Equal(200, doc.Project.Find("A")!.Height);
    }

    [Fact]
    public void ConsecutiveResizesOfTheSameFrameAreOneUndoStep()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));
        var start = doc.Project;

        doc.Execute(new ResizeFrame("A", 110, 100));
        doc.Execute(new ResizeFrame("A", 120, 100));

        Assert.True(doc.Undo());
        Assert.Equal(start, doc.Project);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, -1)]
    [InlineData(double.NaN, 10)]
    [InlineData(10, double.PositiveInfinity)]
    public void ResizeRefusesNonPositiveAndNonFiniteSizes(double width, double height)
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.False(doc.Execute(new ResizeFrame("A", width, height)).Ok);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ResizeRefusesSetAllPointsLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A", setAllPoints: true), Fx.Frame("B")), "B"));

        Assert.False(doc.Execute(new ResizeFrame("A", 10, 10)).Ok);
        Assert.False(doc.Execute(new ResizeFrame("B", 10, 10)).Ok);
        Assert.False(doc.Execute(new ResizeFrame("Nope", 10, 10)).Ok);
    }

    [Fact]
    public void SetVisibleTogglesVisibility()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("A")));

        Assert.True(doc.Execute(new SetVisible("A", false)).Ok);
        Assert.False(doc.Project.Find("A")!.Visible);
        Assert.True(doc.Execute(new SetVisible("A", true)).Ok);
        Assert.True(doc.Project.Find("A")!.Visible);
    }

    [Fact]
    public void SetVisibleRefusesLockedAndMissingFrames()
    {
        var doc = Doc(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        Assert.False(doc.Execute(new SetVisible("A", false)).Ok);
        Assert.False(doc.Execute(new SetVisible("Nope", false)).Ok);
    }

    [Fact]
    public void SetTextureFileSetsTheFileAndKeepsOtherTextureSettings()
    {
        var color = new ColorRgba(1, 0, 0);
        var texture = Fx.Frame("T", kind: FrameKind.TEXTURE) with
        {
            Visual = new FrameVisual { Texture = new TextureVisual("old.blp", Color: color) },
        };
        var doc = Doc(Fx.Proj(texture));

        Assert.True(doc.Execute(new SetTextureFile("T", "Interface/Icons/new")).Ok);

        var visual = doc.Project.Find("T")!.Visual!.Texture!;
        Assert.Equal("Interface/Icons/new", visual.File);
        Assert.Equal(color, visual.Color);
    }

    [Fact]
    public void SetTextureFileCreatesTheVisualWhenThereIsNone()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("T", kind: FrameKind.TEXTURE)));

        Assert.True(doc.Execute(new SetTextureFile("T", "a.blp")).Ok);
        Assert.Equal("a.blp", doc.Project.Find("T")!.Visual!.Texture!.File);

        Assert.True(doc.Execute(new SetTextureFile("T", null)).Ok);
        Assert.Null(doc.Project.Find("T")!.Visual!.Texture!.File);
    }

    [Fact]
    public void SetTextureFileRefusesFramesThatAreNotTextures()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("F"), Fx.Frame("T", kind: FrameKind.TEXTURE)));
        var locked = Doc(Fx.Locked(Fx.Proj(Fx.Frame("T", kind: FrameKind.TEXTURE)), "T"));

        var refused = doc.Execute(new SetTextureFile("F", "a.blp"));
        Assert.False(refused.Ok);
        Assert.Contains("texture", refused.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.False(locked.Execute(new SetTextureFile("T", "a.blp")).Ok);
        Assert.False(doc.Execute(new SetTextureFile("Nope", "a.blp")).Ok);
    }

    [Fact]
    public void SetTextLiteralSetsTheTextAndKeepsJustification()
    {
        var label = Fx.Frame("L", kind: FrameKind.FONTSTRING) with
        {
            Visual = new FrameVisual { Text = new TextVisual("old", JustifyH: "LEFT") },
        };
        var doc = Doc(Fx.Proj(label));

        Assert.True(doc.Execute(new SetTextLiteral("L", "Hello")).Ok);

        var visual = doc.Project.Find("L")!.Visual!.Text!;
        Assert.Equal("Hello", visual.Text);
        Assert.Equal("LEFT", visual.JustifyH);
    }

    [Fact]
    public void SetTextLiteralWorksOnButtonsAndRefusesOtherKinds()
    {
        var doc = Doc(Fx.Proj(Fx.Frame("B", kind: FrameKind.BUTTON), Fx.Frame("F")));

        Assert.True(doc.Execute(new SetTextLiteral("B", "Go")).Ok);
        Assert.Equal("Go", doc.Project.Find("B")!.Visual!.Text!.Text);

        var refused = doc.Execute(new SetTextLiteral("F", "Nope"));
        Assert.False(refused.Ok);
        Assert.Contains("text", refused.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EveryCommandCanBeUndoneToAByteIdenticalProject()
    {
        var project = Fx.Proj(
            Fx.Frame("Main"),
            Fx.Frame("T", parent: "Main", kind: FrameKind.TEXTURE),
            Fx.Frame("L", parent: "Main", kind: FrameKind.FONTSTRING));
        var doc = Doc(project);
        var original = Runeforge.Core.Serialization.ProjectCodec.Serialize(doc.Project);

        doc.Execute(new MoveFrameBy("T", 4, 4));
        doc.Execute(new ResizeFrame("T", 50, 60));
        doc.Execute(new SetVisible("T", false));
        doc.Execute(new SetTextureFile("T", "a.blp"));
        doc.Execute(new SetTextLiteral("L", "Hi"));
        doc.Execute(new SetAnchor("L", AnchorPoint.CENTER, "T", AnchorPoint.CENTER, 1, 1));
        while (doc.Undo())
        {
        }

        Assert.Equal(original, Runeforge.Core.Serialization.ProjectCodec.Serialize(doc.Project));
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~GeometryAndPropertyTests`
Expected: FAIL to compile.

- [ ] **Step 3: Implement**

Behaviour (refusals throw `CommandRejectedException`; "not found" for a missing frame, "locked" for a locked frame, "SetAllPoints" for frames with `SetAllPoints` true):
- `SetAnchor`: description `Anchor <Name>`. Refuse missing frame, locked frame, `SetAllPoints` frame; a non-null `RelativeTo` that names no frame ("not found") or equals `Name`; and `AnchorGraph.WouldCycle(project, Name, RelativeTo)` ("cycle"). Set `Point`, `RelativeTo`, `RelativePoint`, `OffsetX`, `OffsetY`; `Parent` is unchanged.
- `MoveFrameBy`: description `Move <Name>`, coalesce key `move:<Name>`. Refuse missing, locked, `SetAllPoints`, and any non-finite delta ("finite"). Add the deltas to `OffsetX` and `OffsetY`.
- `ResizeFrame`: description `Resize <Name>`, coalesce key `resize:<Name>`. Refuse missing, locked, `SetAllPoints`, and a width or height that is not finite and greater than zero ("size"). Set `Width` and `Height`.
- `SetVisible`: description `Show <Name>` or `Hide <Name>`. Refuse missing and locked. Set `Visible`.
- `SetTextureFile`: description `Set texture of <Name>`. Refuse missing, locked, and any frame whose kind is not `TEXTURE` (message containing "texture"). Set `Visual` to the existing visual (or a new empty `FrameVisual`) with `Texture` equal to the existing texture visual (or `new TextureVisual(null)`) with `File` replaced; a null file clears the file and keeps the other settings.
- `SetTextLiteral`: description `Set text of <Name>`. Refuse missing, locked, and any frame whose kind is neither `FONTSTRING` nor `BUTTON` (message containing "text"). Set `Visual` to the existing visual (or a new empty one) with `Text` equal to the existing text visual (or `new TextVisual(null)`) with `Text` replaced, keeping justification and font template.

- [ ] **Step 4: Run to verify they pass**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter FullyQualifiedName~GeometryAndPropertyTests`
Expected: all tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/Runeforge.Core/Editing tests/Runeforge.Core.Tests/Editing
git commit -m "feat(core): add anchor, move, resize, visibility, texture and text commands"
```

---

### Task 10: Hook and addon metadata, new format id and extension

**Files:**
- Modify: `src/Runeforge.Core/Models/FrameDef.cs` (add `Hook`), `src/Runeforge.Core/Models/Project.cs` (add `Addon`, change `FormatId`, update `DeepCopy`, `Equals` and `GetHashCode`), `src/Runeforge.Core/Serialization/ProjectCodec.cs`, `src/Runeforge.Core/Editing/ChangeSet.cs` (`MetadataChanged` also covers `Addon`), existing tests that assert the old id or extension (`tests/Runeforge.Core.Tests/SerializationTests.cs` and any other that fails after this change)
- Create: `src/Runeforge.Core/Models/AddonMetadata.cs`, `src/Runeforge.Core/Editing/SetHook.cs`, `src/Runeforge.Core/Editing/SetAddonMetadata.cs`, `tests/Runeforge.Core.Tests/Editing/HookAndAddonTests.cs`, `tests/Runeforge.Core.Tests/FormatCompatibilityTests.cs`

**Interfaces:**
- Produces: `public sealed record AddonMetadata { public string Title { get; init; } = ""; public string Version { get; init; } = "1.0.0"; public string? Author { get; init; } public int Interface { get; init; } = 30300; public string Namespace { get; init; } = ""; }`; `FrameDef.Hook` (`public string? Hook { get; init; }`); `Project.Addon` (`public AddonMetadata? Addon { get; init; }`); `public sealed record SetHook(string Name, string? Hook) : ProjectCommand`; `public sealed record SetAddonMetadata(AddonMetadata? Addon) : ProjectCommand`; `Project.FormatId == "runeforge-project"`; `ProjectCodec.FileExtension == ".runeforge.json"`; `ProjectCodec.LegacyFileExtension == ".fforge.json"`; `ProjectCodec.LegacyFormatId == "frameforge-project"`.

- [ ] **Step 1: Write the failing tests**

Create `tests/Runeforge.Core.Tests/FormatCompatibilityTests.cs`:

```csharp
using System.Reflection;
using Runeforge.Core.Models;
using Runeforge.Core.Serialization;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>The Runeforge project format reads every FrameForge v1 file and adds only optional keys.</summary>
public class FormatCompatibilityTests
{
    private static string UpstreamExample()
    {
        var assembly = typeof(FormatCompatibilityTests).Assembly;
        using var stream = assembly.GetManifestResourceStream("Runeforge.Core.Tests.examples.native-hunts.fforge.json")
            ?? throw new InvalidOperationException("The embedded upstream example is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void TheFormatIdAndExtensionsAreTheRuneforgeOnes()
    {
        Assert.Equal("runeforge-project", Project.FormatId);
        Assert.Equal(1, Project.FormatVersion);
        Assert.Equal(".runeforge.json", ProjectCodec.FileExtension);
        Assert.Equal(".fforge.json", ProjectCodec.LegacyFileExtension);
        Assert.Equal("frameforge-project", ProjectCodec.LegacyFormatId);
    }

    [Fact]
    public void BothExtensionsAreProjectPathsAndXmlIsNot()
    {
        Assert.True(ProjectCodec.IsProjectPath("a.runeforge.json"));
        Assert.True(ProjectCodec.IsProjectPath("a.fforge.json"));
        Assert.False(ProjectCodec.IsProjectPath("a.xml"));
        Assert.True(ProjectCodec.CanSaveTo("a.runeforge.json"));
        Assert.True(ProjectCodec.CanSaveTo("a.fforge.json"));
        Assert.False(ProjectCodec.CanSaveTo("a.xml"));
    }

    [Fact]
    public void AnUpstreamFileWithTheOldFormatIdStillLoads()
    {
        var text = UpstreamExample();
        Assert.Contains("frameforge-project", text);

        var result = ProjectCodec.Parse(text);

        Assert.True(result.Ok, result.ErrorText);
    }

    [Fact]
    public void SavingWritesTheNewFormatIdAndTheResultLoadsAgainUnchanged()
    {
        var original = ProjectCodec.Parse(UpstreamExample()).Project!;

        var saved = ProjectCodec.Serialize(original);
        var reloaded = ProjectCodec.Parse(saved);

        Assert.Contains("\"runeforge-project\"", saved);
        Assert.DoesNotContain("frameforge-project", saved);
        Assert.True(reloaded.Ok, reloaded.ErrorText);
        Assert.Equal(original, reloaded.Project);
        Assert.Equal(saved, ProjectCodec.Serialize(reloaded.Project!));
    }

    [Fact]
    public void AnUnknownFormatIdIsRefused()
    {
        var text = UpstreamExample().Replace("frameforge-project", "something-else");

        Assert.False(ProjectCodec.Parse(text).Ok);
    }

    [Fact]
    public void UnknownKeysAreStillIgnored()
    {
        var text = ProjectCodec.Serialize(new Project { Name = "t", Frames = [new FrameDef { Name = "A" }] })
            .Replace("\"frames\"", "\"futureThing\": {\"x\": 1}, \"frames\"");

        Assert.True(ProjectCodec.Parse(text).Ok);
    }

    [Fact]
    public void HookAndAddonRoundTripAndAreOmittedWhenAbsent()
    {
        var plain = new Project { Name = "t", Frames = [new FrameDef { Name = "A" }] };
        Assert.DoesNotContain("\"hook\"", ProjectCodec.Serialize(plain));
        Assert.DoesNotContain("\"addon\"", ProjectCodec.Serialize(plain));

        var rich = plain with
        {
            Frames = [new FrameDef { Name = "A", Hook = "Extract" }],
            Addon = new AddonMetadata { Title = "Demo", Version = "2.0.1", Author = "Me", Interface = 30300, Namespace = "Demo" },
        };

        var text = ProjectCodec.Serialize(rich);
        var back = ProjectCodec.Parse(text);

        Assert.Contains("\"hook\"", text);
        Assert.Contains("\"addon\"", text);
        Assert.True(back.Ok, back.ErrorText);
        Assert.Equal("Extract", back.Project!.Find("A")!.Hook);
        Assert.Equal(rich.Addon, back.Project.Addon);
    }

    [Fact]
    public void DeepCopyAndEqualityIncludeHookAndAddon()
    {
        var project = new Project
        {
            Name = "t",
            Frames = [new FrameDef { Name = "A", Hook = "X" }],
            Addon = new AddonMetadata { Title = "Demo", Namespace = "Demo" },
        };

        var copy = project.DeepCopy();

        Assert.Equal(project, copy);
        Assert.Equal("X", copy.Find("A")!.Hook);
        Assert.Equal("Demo", copy.Addon!.Title);
        Assert.NotEqual(project, project with { Addon = null });
        Assert.NotEqual(project, project with { Frames = [new FrameDef { Name = "A", Hook = "Y" }] });
    }
}
```

Create `tests/Runeforge.Core.Tests/Editing/HookAndAddonTests.cs`:

```csharp
using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests.Editing;

/// <summary>Hook names and addon metadata are validated like everything else the exporters will rely on.</summary>
public class HookAndAddonTests
{
    [Fact]
    public void SetHookStoresAValidIdentifierAndNullClearsIt()
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));

        Assert.True(doc.Execute(new SetHook("A", "Extract")).Ok);
        Assert.Equal("Extract", doc.Project.Find("A")!.Hook);

        Assert.True(doc.Execute(new SetHook("A", null)).Ok);
        Assert.Null(doc.Project.Find("A")!.Hook);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2fast")]
    [InlineData("a b")]
    public void SetHookRefusesInvalidIdentifiers(string hook)
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));

        var result = doc.Execute(new SetHook("A", hook));

        Assert.False(result.Ok);
        Assert.Contains("hook", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SetHookRefusesLockedAndMissingFrames()
    {
        var doc = new Document(Fx.Locked(Fx.Proj(Fx.Frame("A")), "A"));

        Assert.False(doc.Execute(new SetHook("A", "X")).Ok);
        Assert.False(doc.Execute(new SetHook("Nope", "X")).Ok);
    }

    [Fact]
    public void SetAddonMetadataStoresValidMetadataAndNullClearsIt()
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));
        var addon = new AddonMetadata { Title = "Demo", Version = "1.2.3", Author = "Me", Interface = 30300, Namespace = "Demo" };

        Assert.True(doc.Execute(new SetAddonMetadata(addon)).Ok);
        Assert.Equal(addon, doc.Project.Addon);
        Assert.True(doc.Execute(new SetAddonMetadata(null)).Ok);
        Assert.Null(doc.Project.Addon);
    }

    [Fact]
    public void SetAddonMetadataRefusesBlankTitleBadInterfaceAndBadNamespace()
    {
        var doc = new Document(Fx.Proj(Fx.Frame("A")));

        Assert.False(doc.Execute(new SetAddonMetadata(new AddonMetadata { Title = " ", Namespace = "Demo" })).Ok);
        Assert.False(doc.Execute(new SetAddonMetadata(new AddonMetadata { Title = "Demo", Interface = 0, Namespace = "Demo" })).Ok);
        Assert.False(doc.Execute(new SetAddonMetadata(new AddonMetadata { Title = "Demo", Namespace = "not valid" })).Ok);
        Assert.False(doc.CanUndo);
    }

    [Fact]
    public void ChangingAddonMetadataIsReportedAsAMetadataChange()
    {
        var before = Fx.Proj(Fx.Frame("A"));
        var after = before with { Addon = new AddonMetadata { Title = "Demo", Namespace = "Demo" } };

        Assert.True(ChangeSet.Between(before, after).MetadataChanged);
    }
}
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release --filter "FullyQualifiedName~HookAndAddonTests|FullyQualifiedName~FormatCompatibilityTests"`
Expected: FAIL to compile (`Hook`, `Addon`, `AddonMetadata`, `SetHook`, `SetAddonMetadata`, `LegacyFileExtension`, `LegacyFormatId` are not defined).

- [ ] **Step 3: Implement**

Behaviour:
- Add `FrameDef.Hook` and `Project.Addon` as optional `init` properties; add `AddonMetadata`. `Project.DeepCopy`, `Project.Equals` and `Project.GetHashCode` must include `Addon` (value equality on its fields) and rely on `FrameDef` equality for `Hook`. Make sure `DeepCopy` of every `FrameDef` keeps `Hook`.
- `Project.FormatId` becomes `runeforge-project`; add `ProjectCodec.LegacyFormatId` (`frameforge-project`), `ProjectCodec.FileExtension` becomes `.runeforge.json`, add `ProjectCodec.LegacyFileExtension` (`.fforge.json`). `Parse` accepts either format id and still refuses any other with an error naming the expected id; `Serialize` always writes `runeforge-project`. `IsProjectPath` is true for both extensions; `CanSaveTo` is true for both and false for `.xml`; the open and save dialog filters list `.runeforge.json` first and include `.fforge.json`.
- Codec: follow the pattern the codec already uses for an existing optional per-frame key (for example `inherits`) to read and write `hook`, and add an optional top-level `addon` object with keys `title`, `version`, `author`, `interface`, `namespace`; writers omit `hook` when null and `addon` when null; readers ignore unknown keys inside `addon`; an `addon` object missing `title` or `namespace` reads with their defaults (empty strings) and does not fail the file.
- `ChangeSet.MetadataChanged` also becomes true when `Addon` differs.
- `SetHook`: description `Set hook of <Name>`; refuse missing frame, locked frame, and a non-null hook that is not a valid identifier (`[A-Za-z_][A-Za-z0-9_]*`; message containing "hook"). `SetAddonMetadata`: description `Set addon metadata`; refuse a non-null value whose `Title` is blank, whose `Interface` is not greater than zero, or whose `Namespace` is not a valid identifier (messages containing "title", "interface" and "namespace" respectively); a null value clears `Addon`.
- Update every existing test that asserts the old id or extension to the new constants, and keep each fixture-based test passing unchanged otherwise.

- [ ] **Step 4: Run the whole Core suite**

Run: `dotnet test tests/Runeforge.Core.Tests -c Release`
Expected: all tests pass (the upstream tests included); `0 Warning(s)` on the build.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat(core): add frame hooks, addon metadata and the runeforge project format id"
```

---

### Task 11: Route the editor UI through the document

**Files:**
- Modify: `src/Runeforge.Desktop/ViewModels/MainWindowViewModel.cs`, `src/Runeforge.Desktop/Views/MainWindow.axaml` and `MainWindow.axaml.cs` (key bindings and an Edit menu)
- Create: `tests/Runeforge.Desktop.Tests/DocumentIntegrationTests.cs`, `tests/Runeforge.Desktop.Tests/ProjectFunnelAuditTests.cs`

**Interfaces:**
- Consumes: `Document`, `DocumentChangedEventArgs`, `DocumentChangeKind` (Task 6).
- Produces on `MainWindowViewModel`: `public Document Document { get; }`, `public bool CanUndo { get; }`, `public bool CanRedo { get; }`, `public string? UndoDescription { get; }`, `public string? RedoDescription { get; }`, `public void Undo()`, `public void Redo()`, and `UndoCommand`/`RedoCommand` (CommunityToolkit `RelayCommand`s with `CanExecute` bound to `CanUndo`/`CanRedo`).
- The funnel rule: the only methods in `MainWindowViewModel.cs` allowed to assign the `Project` property are `RelaidOut` and `Load`.

- [ ] **Step 1: Read the existing pattern**

Read `tests/Runeforge.Desktop.Tests/MultiSelectionTests.cs` (the first 90 lines) and the methods `Load`, `AddFrame`, `DeleteFrame`, `DragFrame`, `EndDrag`, `ReplaceFrame`, `UpdateEditor` and `RelaidOut` in `MainWindowViewModel.cs`. The new tests construct the view model exactly the way `MultiSelectionTests.ViewModel(...)` does and call `Load(project, null, "Loaded.")`; copy that helper and its `using` list (renamed to `Runeforge`).

- [ ] **Step 2: Write the failing tests**

Create `tests/Runeforge.Desktop.Tests/DocumentIntegrationTests.cs` (copy the `ViewModel` and `Frame` helpers and the usings from `MultiSelectionTests`, adding `using Runeforge.Core.Editing;`):

```csharp
/// <summary>Every edit the editor makes goes through the document, so it can be undone and redone.</summary>
public sealed class DocumentIntegrationTests
{
    // ViewModel(...) and Frame(...) helpers copied from MultiSelectionTests (Step 1).

    [Fact]
    public void ALoadedProjectStartsWithNothingToUndo()
    {
        var vm = ViewModel(Frame("A"), Frame("B"));

        Assert.False(vm.CanUndo);
        Assert.False(vm.CanRedo);
        Assert.False(vm.UndoCommand.CanExecute(null));
    }

    [Fact]
    public void AddingAFrameCanBeUndoneAndRedone()
    {
        var vm = ViewModel(Frame("A"));
        var before = vm.Project;

        vm.AddFrame();
        var after = vm.Project;

        Assert.NotEqual(before, after);
        Assert.True(vm.CanUndo);
        Assert.True(vm.UndoCommand.CanExecute(null));

        vm.Undo();
        Assert.Equal(before, vm.Project);
        Assert.True(vm.CanRedo);

        vm.Redo();
        Assert.Equal(after, vm.Project);
    }

    [Fact]
    public void DeletingAFrameCanBeUndone()
    {
        var vm = ViewModel(Frame("A"), Frame("B"));
        var before = vm.Project;
        vm.Select("B");

        vm.DeleteFrame();
        Assert.Null(vm.Project.Find("B"));

        vm.Undo();
        Assert.Equal(before, vm.Project);
        Assert.NotNull(vm.Project.Find("B"));
    }

    [Fact]
    public void ADragIsOneUndoStep()
    {
        var vm = ViewModel(Frame("A", offsetX: 10, offsetY: -10));
        var before = vm.Project;

        vm.DragFrame("A", 5, 0);
        vm.DragFrame("A", 5, 0);
        vm.DragFrame("A", 5, 0);
        vm.EndDrag();

        Assert.Equal(25, vm.Project.Find("A")!.OffsetX);
        vm.Undo();
        Assert.Equal(before, vm.Project);
        Assert.False(vm.CanUndo);
    }

    [Fact]
    public void UndoCannotCrossALoad()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();

        vm.Load(ProjectFactory.Create("other", [Frame("Z")], new Screen(1024, 768)), null, "Loaded.");

        Assert.False(vm.CanUndo);
        vm.Undo();
        Assert.NotNull(vm.Project.Find("Z"));
    }

    [Fact]
    public void UndoClearsASelectionThatNoLongerExists()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();
        var added = vm.SelectedName;
        Assert.NotNull(added);

        vm.Undo();

        Assert.NotEqual(added, vm.SelectedName);
        Assert.DoesNotContain(added!, vm.SelectedNames);
    }

    [Fact]
    public void UndoAndRedoMarkTheProjectDirtyAndRefreshTheLayout()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();
        vm.IsDirty = false;

        vm.Undo();

        Assert.True(vm.IsDirty);
        Assert.Equal(vm.Project.Frames.Count, vm.Layout.Frames.Count);
    }

    [Fact]
    public void TheDescriptionsNameTheStepsToUndoAndRedo()
    {
        var vm = ViewModel(Frame("A"));
        vm.AddFrame();

        Assert.False(string.IsNullOrWhiteSpace(vm.UndoDescription));
        vm.Undo();
        Assert.Equal(vm.RedoDescription is null, false);
    }
}
```

Create `tests/Runeforge.Desktop.Tests/ProjectFunnelAuditTests.cs`:

```csharp
using System.Text.RegularExpressions;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>The view model changes the project in exactly one place, so no edit can bypass the undo history.</summary>
public sealed class ProjectFunnelAuditTests
{
    private static readonly string[] AllowedWriters = ["RelaidOut", "Load"];

    private static string ViewModelSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
        {
            dir = dir.Parent;
        }

        var path = Path.Combine(dir!.FullName, "src", "Runeforge.Desktop", "ViewModels", "MainWindowViewModel.cs");
        return File.ReadAllText(path);
    }

    private static IEnumerable<(string Method, int Index)> MethodSpans(string source)
    {
        var header = new Regex(@"^\s*(?:public|private|internal|protected)[^\r\n;=]*?\b(\w+)\s*\([^\r\n]*\)\s*(?:\r?\n\s*)?\{", RegexOptions.Multiline);
        foreach (Match match in header.Matches(source))
        {
            var open = source.IndexOf('{', match.Index + match.Length - 1);
            var depth = 0;
            var end = open;
            for (; end < source.Length; end++)
            {
                if (source[end] == '{') depth++;
                else if (source[end] == '}' && --depth == 0) break;
            }

            yield return (match.Groups[1].Value, open);
            yield return ("#end:" + match.Groups[1].Value, end);
        }
    }

    [Fact]
    public void OnlyRelaidOutAndLoadAssignTheProject()
    {
        var source = ViewModelSource();
        var assignment = new Regex(@"(?<![\w.])Project\s*=(?!=)");
        var spans = new List<(string Name, int Start, int End)>();
        var starts = new Dictionary<string, int>();
        foreach (var (method, index) in MethodSpans(source))
        {
            if (method.StartsWith("#end:"))
            {
                var name = method[5..];
                spans.Add((name, starts[name], index));
            }
            else
            {
                starts[method] = index;
            }
        }

        var offenders = new List<string>();
        foreach (Match match in assignment.Matches(source))
        {
            var owner = spans.Where(s => s.Start < match.Index && match.Index < s.End)
                .OrderBy(s => s.End - s.Start)
                .Select(s => s.Name)
                .FirstOrDefault();
            if (owner is null || !AllowedWriters.Contains(owner))
            {
                offenders.Add($"{owner ?? "<field or property>"} at offset {match.Index}");
            }
        }

        Assert.True(offenders.Count == 0, "Project is assigned outside the funnel: " + string.Join("; ", offenders));
    }

    [Fact]
    public void TheProjectPropertyHasAPrivateSetter()
    {
        Assert.Matches(@"public\s+Project\s+Project\s*\{\s*get\s*=>\s*_project;\s*private\s+set", ViewModelSource());
    }
}
```

- [ ] **Step 3: Run to verify they fail**

Run: `dotnet test tests/Runeforge.Desktop.Tests -c Release --filter "FullyQualifiedName~DocumentIntegrationTests|FullyQualifiedName~ProjectFunnelAuditTests"`
Expected: FAIL to compile (`CanUndo`, `Undo`, `UndoCommand` and the rest are not defined).

- [ ] **Step 4: Implement**

Behaviour:
- The view model creates one `Document` (initially wrapping the blank project) and exposes it. `Load(project, path, status)` calls `Document.Reset(project)` and applies the project through the funnel; undo and redo history therefore ends at every load, open, new and import.
- `RelaidOut(project, selectedName, status)` stays the single place a user edit becomes the current project. Add an optional `coalesceKey` parameter and thread it from `ReplaceFrame` (add an optional `coalesceKey` there too). Inside `RelaidOut`, when the call is not itself applying history, first call `Document.Execute(status ?? "Edit", _ => project, coalesceKey)` and then assign the project, lay it out and update selection and tree as it does today. `DragFrame` passes the coalesce key `drag:<name>` so a drag is one undo step. Every other edit method keeps its current logic and reaches `RelaidOut` (directly or through `UpdateEditor`/`ReplaceFrame`); any edit method that assigns `Project` directly today is changed to call `RelaidOut` instead (the audit test finds them).
- `Undo()` and `Redo()` call `Document.Undo()` / `Document.Redo()`; when it returns true they apply `Document.Project` through `RelaidOut` with an internal flag set so it does not record the change again, set `IsDirty` true, drop selected names that no longer exist in the project (selecting nothing if the primary vanished), and set `Status` to `Undid <description>` or `Redid <description>`. `CanUndo`, `CanRedo`, `UndoDescription` and `RedoDescription` mirror the document and raise change notifications whenever the document changes; `UndoCommand` and `RedoCommand` are `RelayCommand`s whose `CanExecute` follows them.
- `MainWindow.axaml` gets `KeyBinding`s `Ctrl+Z` for `UndoCommand` and `Ctrl+Y` and `Ctrl+Shift+Z` for `RedoCommand`, and an Edit menu with the two items whose headers read `Undo <description>` and `Redo <description>` (or plain `Undo` and `Redo` when there is nothing to undo or redo).
- Do not change what any edit does; this task only records it. Every existing Desktop test must keep passing.

- [ ] **Step 5: Run the whole Desktop suite and the audit**

Run: `dotnet test tests/Runeforge.Desktop.Tests -c Release`
Expected: all tests pass, including every pre-existing one (count at least `BASELINE_DESKTOP_TESTS` plus the new tests).

- [ ] **Step 6: Run the smoke test**

Run (with `RUNEFORGE_SMOKE_OUT` set): `dotnet run --project src/Runeforge.Desktop -c Release --no-build -- --smoke`
Expected: `SMOKE_PASS`.

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "feat(desktop): route every edit through the document and add undo and redo"
```

---

### Task 12: Acceptance, CI and documentation

**Files:**
- Create: `tests/Runeforge.Desktop.Tests/UndoAcceptanceTests.cs`, `docs/EDITING.md`
- Modify: `.github/workflows/ci.yml`, `README.md`

**Interfaces:**
- Consumes: everything above.

- [ ] **Step 1: Write the acceptance test**

Create `tests/Runeforge.Desktop.Tests/UndoAcceptanceTests.cs` (copy the usings and the `ViewModel` helper from `DocumentIntegrationTests`, adding `using Runeforge.Core.Examples;`):

```csharp
/// <summary>The acceptance scenario of the foundation: edit a real layout, then undo every step back to the original.</summary>
public sealed class UndoAcceptanceTests
{
    [Fact]
    public void EditingARealLayoutAndUndoingEveryStepRestoresTheOriginalFile()
    {
        var example = NativeHuntsExample.CreateProject();
        var vm = new MainWindowViewModel(
            Path.Combine(Path.GetTempPath(), $"runeforge-acceptance-{Guid.NewGuid():N}.json"),
            stockTemplates: new PassThroughStockTemplates());
        vm.Load(example, null, "Loaded.");
        var original = ProjectCodec.Serialize(vm.Project);

        vm.Select("Identity");
        vm.DragFrame("Identity", 12, -7);
        vm.EndDrag();
        vm.Select("Content");
        vm.AddFrame();
        vm.Select("Idle");
        vm.DeleteFrame();
        vm.Select("State");
        vm.DragFrame("State", -3, 4);
        vm.EndDrag();

        Assert.NotEqual(original, ProjectCodec.Serialize(vm.Project));
        Assert.True(vm.CanUndo);

        var steps = 0;
        while (vm.CanUndo)
        {
            vm.Undo();
            steps++;
            Assert.True(steps < 50, "Undo never finished.");
        }

        Assert.Equal(original, ProjectCodec.Serialize(vm.Project));

        while (vm.CanRedo)
        {
            vm.Redo();
        }

        Assert.NotEqual(original, ProjectCodec.Serialize(vm.Project));
    }
}
```

Run: `dotnet test tests/Runeforge.Desktop.Tests -c Release --filter FullyQualifiedName~UndoAcceptanceTests`
Expected: PASS (all behaviour exists after Task 11); if it fails, fix the view-model wiring until it passes, never weaken the test.

- [ ] **Step 2: CI and documentation**

Confirm `.github/workflows/ci.yml` builds and tests `Runeforge.slnx` and names the project Runeforge (the rename task changed the text; check it ran). Create `docs/EDITING.md` describing the document and command layer for contributors: the types in `Runeforge.Core.Editing`, how a command is written (a record deriving `ProjectCommand`, pure `Apply`, `CommandRejectedException` for refusals, optional coalesce key), the rule that only `RelaidOut` and `Load` assign the project in the view model and why, and the list of available commands. Add a short "What is Runeforge" and "Status" section to `README.md` listing the five sub-projects from the spec and marking sub-project 1 done.

- [ ] **Step 3: Full verification**

Run: `dotnet build Runeforge.slnx -c Release -m:2` then `dotnet test Runeforge.slnx -c Release --no-build` then the smoke test.
Expected: `0 Warning(s)`; every test passes; `SMOKE_PASS`. Record the totals and append them to `docs/BASELINE.md` under a new heading `After the foundation`.

- [ ] **Step 4: Commit and open the pull request**

```bash
git add -A
git commit -m "docs: document the editing layer and record the post-foundation totals"
git push -u origin feat/foundation
gh pr create --repo DMCK96/runeforge --base main --head feat/foundation --title "Foundation: Runeforge fork, document and command layer, undo and redo" --body "Implements docs/superpowers/specs/2026-12-06-runeforge-foundation-design.md. See docs/BASELINE.md for the verified baseline and totals."
```
Expected: the pull request is created and CI starts; do not merge it without the user's approval.

---

## Plan self-review (done)

- **Spec coverage:** fork and history and attribution (Tasks 1, 3); baseline gate and `.NET 10` decision (Tasks 1, 2); rename (Task 3); document, undo, redo, coalescing, batches, thread safety, change set (Tasks 4, 6); commands: create, delete, rename, reparent, reorder, duplicate, anchor, move, resize, visibility, texture, text, hook, addon metadata (Tasks 7 to 10); anchor repair and name rules (Task 5); project format additions and compatibility (Task 10); UI integration, undo and redo UI, funnel boundary (Task 11); acceptance and CI and docs (Task 12). The spec's `SetProperty` for font style and state membership is not a separate command: those edits already exist in the view model and become undoable through the funnel in Task 11.
- **Deliberate refinements of the spec:** snapshot undo instead of inverse patches; funnel audit instead of `internal` setters; delete has a `KeepChildren` mode because the existing UI deletes a frame and keeps its children.
- **Type consistency:** `Document`, `ProjectCommand`, `CommandResult`, `ChangeSet`, `Fx`, `FrameNames`, `AnchorGraph`, `AnchorRepair`, and every command record use the same names and signatures wherever they appear.
- **Placeholders:** none; the only reads required during execution are the ones Step 1 of Task 11 names, because the view-model construction pattern must be copied from the real test file.
