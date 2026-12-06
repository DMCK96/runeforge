using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Runeforge.Core.Editing;
using Runeforge.Core.Models;

namespace Runeforge.Core.Export;

/// <summary>The files of a generated addon, by file name, plus what the export noticed.</summary>
public sealed record LuaAddonPackage(
    string Namespace,
    string Title,
    IReadOnlyDictionary<string, string> Files,
    IReadOnlyList<string> Hooks,
    IReadOnlyList<ExportDiagnostic> Diagnostics)
{
    public string TocFileName => Namespace + ".toc";
}

/// <summary>
/// Generates a plain WoW 3.3.5a addon (toc, generated layout Lua, user-owned hooks) from a project's frames.
/// It reads <see cref="Project.Frames"/> directly, so imported panels export as well as authored ones.
/// </summary>
public static partial class LuaAddonExporter
{
    [GeneratedRegex("^[A-Z][A-Z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex GlobalStringToken();

    public const string LayoutFileName = "Layout.lua";
    public const string HooksFileName = "Hooks.lua";
    public const string StartFileName = "Start.lua";

    private static readonly HashSet<string> ReservedGlobals = new(StringComparer.Ordinal)
    {
        "print", "select", "type", "pairs", "ipairs", "next", "tostring", "tonumber", "string", "table", "math", "_G",
        "pcall", "error", "assert", "unpack", "setmetatable", "getmetatable", "rawget", "rawset", "CreateFrame",
        "UIParent", "WorldFrame", "SlashCmdList", "ChatFrame1", "GameTooltip",
    };

    private static readonly HashSet<string> ClientRoots = new(StringComparer.OrdinalIgnoreCase)
    {
        "Interface", "Textures", "Fonts", "World", "Tileset", "Character", "Creature", "Item", "Spells", "Sound",
    };

    private static bool HasOwner(FrameDef frame, Dictionary<string, FrameDef> byName) =>
        frame.Kind is not (FrameKind.TEXTURE or FrameKind.FONTSTRING) || (frame.Parent is not null && byName.ContainsKey(frame.Parent));

    /// <summary>Control characters would break a toc line or a Lua comment, so they become spaces.</summary>
    private static string OneLine(string text) =>
        new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]).Trim();

    private static void AddSourceDiagnostics(Project project, IReadOnlyList<FrameDef> exported, List<ExportDiagnostic> diagnostics)
    {
        if (project.Source?.ReferencePath is { } reference
            && (reference.Contains("Blizzard_", StringComparison.OrdinalIgnoreCase)
                || reference.Contains("FrameXML", StringComparison.OrdinalIgnoreCase)))
        {
            diagnostics.Add(new(ExportSeverity.Warning, "BLIZZARD_SOURCE",
                "This panel comes from Blizzard's own UI. Its frames keep their global names, which can replace the " +
                "original frames in game, and its templates and parents may live in load-on-demand Blizzard addons that " +
                "are not loaded when this addon starts."));
        }

        foreach (var frame in exported)
        {
            var files = new[] { frame.Visual?.Texture?.File, frame.Visual?.StatusBar?.BarTexture };
            foreach (var file in files.Where(f => !string.IsNullOrWhiteSpace(f)))
            {
                var first = file!.Replace('/', '\\').Split('\\')[0];
                if (!ClientRoots.Contains(first))
                {
                    diagnostics.Add(new(ExportSeverity.Warning, "ARTWORK_NOT_PACKAGED",
                        $"'{frame.Name}' uses '{file}', which is not a client path. The Lua export does not package project artwork yet, so it will be blank in game.",
                        frame.Name));
                }
            }
        }
    }

    /// <summary>Widget types the 3.3.5a <c>CreateFrame</c> accepts that an import can carry.</summary>
    private static readonly HashSet<string> CreatableWidgets = new(StringComparer.Ordinal)
    {
        "CheckButton", "EditBox", "ScrollFrame", "ScrollingMessageFrame", "MessageFrame", "Slider", "Model",
        "PlayerModel", "DressUpModel", "TabardModel", "Cooldown", "ColorSelect", "GameTooltip", "SimpleHTML",
    };

    /// <summary>Builds the addon files without touching the disk. <c>Hooks.lua</c> here is the fresh template.</summary>
    public static LuaAddonPackage Build(Project project)
    {
        var diagnostics = new List<ExportDiagnostic>();
        var addon = project.Addon;
        var ns = addon is { Namespace.Length: > 0 } ? addon.Namespace : project.Name;
        if (!FrameNames.IsValid(ns))
            ns = Wow335ExportBuilder.SafeIdentifier(ns);
        var title = OneLine(addon is { Title.Length: > 0 } ? addon.Title : project.Name);

        var exported = project.Frames.Where(f => !f.Placeholder).ToArray();
        var globals = exported.Where(f => !f.Anonymous).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        if (globals.Contains(ns) || ReservedGlobals.Contains(ns))
        {
            var renamed = ns + "_Addon";
            diagnostics.Add(new(ExportSeverity.Warning, "NAMESPACE_COLLISION",
                $"The addon namespace '{ns}' is also a frame's or a built-in global name, so the namespace became '{renamed}'."));
            ns = renamed;
        }

        var byName = exported.ToDictionary(f => f.Name, StringComparer.Ordinal);
        var ordered = DependencyOrder(exported, byName);
        foreach (var bad in exported.Where(f => f.Hook is { Length: > 0 } && !FrameNames.IsValidHook(f.Hook)))
        {
            diagnostics.Add(new(ExportSeverity.Warning, "HOOK_INVALID",
                $"'{bad.Name}' has the hook name '{bad.Hook}', which is not a valid identifier or is a Lua keyword; it was skipped.", bad.Name));
        }

        AddSourceDiagnostics(project, exported, diagnostics);
        var hooks = exported.Where(f => FrameNames.IsValidHook(f.Hook)).Select(f => f.Hook!)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        var layout = WriteLayout(project, ns, ordered, byName, diagnostics);
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            [ns + ".toc"] = WriteToc(project, ns, title),
            [LayoutFileName] = layout,
            [HooksFileName] = WriteHooks(ns, title, hooks),
            [StartFileName] = WriteStart(ns),
        };
        return new LuaAddonPackage(ns, title, files, hooks, diagnostics);
    }

    /// <summary>
    /// Keeps the user's existing hooks file and appends a stub for every hook it does not mention yet. With no
    /// existing text, returns the generated template.
    /// </summary>
    public static string MergeHooks(string? existing, LuaAddonPackage package)
    {
        if (string.IsNullOrEmpty(existing))
            return package.Files[HooksFileName];

        var merged = new StringBuilder(existing.TrimEnd('\r', '\n')).Append('\n');
        foreach (var hook in package.Hooks)
        {
            var pattern = $@"NS\.Hooks\.{Regex.Escape(hook)}\b|NS\.Hooks\[\s*[""']{Regex.Escape(hook)}[""']\s*\]";
            if (!Regex.IsMatch(existing, pattern))
                merged.Append('\n').Append(GuardedHookStub(hook));
        }

        return merged.ToString();
    }

    /// <summary>Writes the addon into <c>destination/&lt;Namespace&gt;/</c>, preserving an existing hooks file.</summary>
    public static LuaAddonPackage Export(Project project, string destination)
    {
        var package = Build(project);
        var folder = Path.Combine(Path.GetFullPath(destination), package.Namespace);
        Directory.CreateDirectory(folder);
        foreach (var (name, text) in package.Files)
        {
            var path = Path.Combine(folder, name);
            var content = name == HooksFileName
                ? MergeHooks(File.Exists(path) ? File.ReadAllText(path) : null, package)
                : text;
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        return package;
    }

    private static string WriteToc(Project project, string ns, string title)
    {
        var addon = project.Addon ?? new AddonMetadata();
        var toc = new StringBuilder();
        toc.Append("## Interface: ").Append(addon.Interface.ToString(CultureInfo.InvariantCulture)).Append('\n');
        toc.Append("## Title: ").Append(title).Append('\n');
        toc.Append("## Version: ").Append(OneLine(addon.Version)).Append('\n');
        if (addon.Author is { Length: > 0 } author)
            toc.Append("## Author: ").Append(OneLine(author)).Append('\n');
        toc.Append("## Notes: Generated by Runeforge from ").Append(OneLine(project.Name)).Append('\n');
        toc.Append('\n').Append(LayoutFileName).Append('\n').Append(HooksFileName).Append('\n').Append(StartFileName).Append('\n');
        return toc.ToString();
    }

    private static string WriteHooks(string ns, string title, IReadOnlyList<string> hooks)
    {
        var text = new StringBuilder();
        text.Append("-- Hooks for ").Append(title).Append(". This file is yours: Runeforge never rewrites it,\n");
        text.Append("-- and a re-export only appends stubs for hooks it does not find here.\n");
        text.Append("local NS = _G[").Append(Q(ns)).Append("]\n");
        text.Append("NS.Hooks = NS.Hooks or {}\n");
        foreach (var hook in hooks)
            text.Append('\n').Append(HookStub(hook));
        return text.ToString();
    }

    private static string GuardedHookStub(string hook) =>
        $"-- Hook {hook}: added by a re-export; it never replaces a definition made above.\nNS.Hooks.{hook} = NS.Hooks.{hook} or function(frame)\nend\n";

    private static string HookStub(string hook) =>
        $"-- Hook {hook}: called with the frame once the layout is built.\nfunction NS.Hooks.{hook}(frame)\nend\n";

    private static string WriteStart(string ns) =>
        "-- Generated by Runeforge. Builds the layout, then runs the hooks from Hooks.lua.\n" +
        $"local NS = _G[{Q(ns)}]\nNS.Build()\nNS.ApplyHooks()\n";

    private static IReadOnlyList<FrameDef> DependencyOrder(IReadOnlyList<FrameDef> frames, Dictionary<string, FrameDef> byName)
    {
        var order = new List<FrameDef>();
        var state = new Dictionary<string, int>(StringComparer.Ordinal);

        void Visit(FrameDef frame)
        {
            if (state.TryGetValue(frame.Name, out _))
                return;
            state[frame.Name] = 1;
            foreach (var dependency in Dependencies(frame))
            {
                if (byName.TryGetValue(dependency, out var next))
                    Visit(next);
            }

            order.Add(frame);
        }

        foreach (var frame in frames)
            Visit(frame);
        return order;
    }

    private static IEnumerable<string> Dependencies(FrameDef frame)
    {
        if (frame.Parent is not null)
            yield return frame.Parent;
        if (frame.RelativeTo is not null)
            yield return frame.RelativeTo;
        foreach (var anchor in frame.ExtraAnchors)
        {
            if (anchor.RelativeTo is not null)
                yield return anchor.RelativeTo;
        }
    }

    private static string WriteLayout(
        Project project,
        string ns,
        IReadOnlyList<FrameDef> ordered,
        Dictionary<string, FrameDef> byName,
        List<ExportDiagnostic> diagnostics)
    {
        var text = new StringBuilder();
        text.Append("-- Generated by Runeforge from ").Append(OneLine(project.Name)).Append(". Rewritten on every export; put your code in Hooks.lua.\n");
        text.Append("local NS = _G[").Append(Q(ns)).Append("]\n");
        text.Append("if type(NS) ~= \"table\" then NS = {} end\n");
        text.Append("_G[").Append(Q(ns)).Append("] = NS\n");
        text.Append("NS.frames = NS.frames or {}\n");
        text.Append("NS.Hooks = NS.Hooks or {}\n");
        text.Append("local F = NS.frames\n\n");
        text.Append("local function ref(name)\n  return F[name] or _G[name] or UIParent\nend\n\n");
        text.Append("local function newFrame(kind, name, parent, inherits)\n");
        text.Append("  if inherits then\n    local ok, frame = pcall(CreateFrame, kind, name, parent, inherits)\n    if ok then return frame end\n  end\n");
        text.Append("  local ok, frame = pcall(CreateFrame, kind, name, parent)\n  if ok then return frame end\n");
        text.Append("  return CreateFrame(\"Frame\", name, parent)\nend\n\n");
        text.Append("local function newRegion(owner, method, name, layer, inherits)\n");
        text.Append("  if inherits then\n    local ok, region = pcall(owner[method], owner, name, layer, inherits)\n    if ok then return region end\n  end\n");
        text.Append("  return owner[method](owner, name, layer)\nend\n\n");
        text.Append("function NS.Build()\n  if NS.built then return F end\n  NS.built = true\n");

        foreach (var frame in ordered)
            WriteFrame(text, frame, byName, diagnostics);

        text.Append("  return F\nend\n\n");
        text.Append("function NS.ApplyHooks()\n  local hooks = NS.Hooks\n");
        foreach (var frame in ordered.Where(f => FrameNames.IsValidHook(f.Hook) && HasOwner(f, byName)))
        {
            text.Append("  if hooks.").Append(frame.Hook).Append(" then hooks.").Append(frame.Hook)
                .Append('(').Append("F[").Append(Q(frame.Name)).Append("]) end\n");
        }

        text.Append("end\n");
        return text.ToString();
    }

    private static void WriteFrame(StringBuilder text, FrameDef frame, Dictionary<string, FrameDef> byName, List<ExportDiagnostic> diagnostics)
    {
        var isRegion = frame.Kind is FrameKind.TEXTURE or FrameKind.FONTSTRING;
        var globalName = frame.Anonymous ? "nil" : Q(frame.Name);
        var inherits = frame.Inherits is { Length: > 0 } ? Q(frame.Inherits) : "nil";
        var key = Q(frame.Name);

        var fontFallback = false;
        text.Append("  do\n");
        if (isRegion)
        {
            if (frame.Parent is null || !byName.ContainsKey(frame.Parent))
            {
                diagnostics.Add(new(ExportSeverity.Warning, "REGION_WITHOUT_OWNER",
                    $"'{frame.Name}' is a {frame.Kind.TagName()} with no exported owner frame and was skipped.", frame.Name));
                text.Append("  end\n");
                return;
            }

            var layer = Q(frame.Visual?.DrawLayer is { Length: > 0 } drawLayer ? drawLayer : "ARTWORK");
            var method = frame.Kind == FrameKind.TEXTURE ? "CreateTexture" : "CreateFontString";
            var regionInherits = frame.Kind == FrameKind.FONTSTRING && frame.Visual?.Text?.FontTemplate is { Length: > 0 } font
                ? Q(font)
                : "nil";
            if (frame.Kind == FrameKind.FONTSTRING)
                fontFallback = true;
            text.Append("    local f = newRegion(F[").Append(Q(frame.Parent)).Append("], ").Append(Q(method)).Append(", ")
                .Append(globalName).Append(", ").Append(layer).Append(", ").Append(regionInherits).Append(")\n");
        }
        else
        {
            var kind = frame.WidgetType is { } widget && CreatableWidgets.Contains(widget)
                ? widget
                : frame.Kind switch
                {
                    FrameKind.BUTTON => "Button",
                    FrameKind.STATUSBAR => "StatusBar",
                    _ => "Frame",
                };
            if (frame.Kind == FrameKind.OTHER && kind == "Frame")
            {
                diagnostics.Add(new(ExportSeverity.Warning, "KIND_AS_FRAME",
                    $"'{frame.Name}' has no direct Lua kind and was created as a Frame.", frame.Name));
            }

            var parent = frame.Parent is null ? "UIParent" : ParentExpression(frame.Parent, byName);
            text.Append("    local f = newFrame(").Append(Q(kind)).Append(", ").Append(globalName).Append(", ")
                .Append(parent).Append(", ").Append(inherits).Append(")\n");
        }

        if (fontFallback)
            text.Append("    if GameFontNormal and not f:GetFont() then f:SetFontObject(GameFontNormal) end\n");
        text.Append("    F[").Append(key).Append("] = f\n");
        if (frame.ParentKey is { Length: > 0 } parentKey && frame.Parent is { } keyParent && byName.ContainsKey(keyParent))
            text.Append("    F[").Append(Q(keyParent)).Append("][").Append(Q(parentKey)).Append("] = f\n");
        WriteGeometry(text, frame, byName);
        if (!isRegion)
        {
            if (frame.Stratum is { } stratum)
                text.Append("    f:SetFrameStrata(").Append(Q(stratum.ToString())).Append(")\n");
            if (frame.Level is { } level)
                text.Append("    f:SetFrameLevel(").Append(level.ToString(CultureInfo.InvariantCulture)).Append(")\n");
        }

        WriteVisual(text, frame);
        if (!frame.Visible)
            text.Append("    f:Hide()\n");
        text.Append("  end\n");
    }

    private static string ParentExpression(string parent, Dictionary<string, FrameDef> byName) =>
        byName.ContainsKey(parent) ? $"F[{Q(parent)}]" : $"ref({Q(parent)})";

    private static string TargetExpression(string? target, FrameDef frame, Dictionary<string, FrameDef> byName)
    {
        var name = target ?? frame.Parent;
        if (name is null || name == "UIParent")
            return "UIParent";
        return byName.ContainsKey(name) ? $"F[{Q(name)}]" : $"ref({Q(name)})";
    }

    private static void WriteGeometry(StringBuilder text, FrameDef frame, Dictionary<string, FrameDef> byName)
    {
        if (frame.SetAllPoints)
        {
            var target = TargetExpression(frame.RelativeTo, frame, byName);
            text.Append("    f:SetAllPoints(").Append(target).Append(")\n");
            return;
        }

        if (frame.Width > 0)
            text.Append("    f:SetWidth(").Append(N(frame.Width)).Append(")\n");
        if (frame.Height > 0)
            text.Append("    f:SetHeight(").Append(N(frame.Height)).Append(")\n");
        foreach (var anchor in frame.AllAnchors)
        {
            text.Append("    f:SetPoint(").Append(Q(anchor.Point.ToString())).Append(", ")
                .Append(TargetExpression(anchor.RelativeTo, frame, byName)).Append(", ")
                .Append(Q(anchor.RelativePoint.ToString())).Append(", ")
                .Append(N(anchor.OffsetX)).Append(", ").Append(N(anchor.OffsetY)).Append(")\n");
        }
    }

    private static void WriteVisual(StringBuilder text, FrameDef frame)
    {
        if (frame.Visual is not { } visual)
            return;

        if (frame.Kind == FrameKind.TEXTURE && visual.Texture is { } texture)
        {
            if (texture.File is { Length: > 0 } file)
            {
                text.Append("    f:SetTexture(").Append(Q(file.Replace('/', '\\'))).Append(")\n");
                if (texture.Color is { } vertex)
                    text.Append("    f:SetVertexColor(").Append(Color(vertex)).Append(")\n");
            }
            else if (texture.Color is { } solid)
            {
                text.Append("    f:SetTexture(").Append(Color(solid)).Append(")\n");
            }

            if (texture.TexCoords.IsSubRectangle)
            {
                var tc = texture.TexCoords;
                text.Append("    f:SetTexCoord(").Append(N(tc.Left)).Append(", ").Append(N(tc.Right)).Append(", ")
                    .Append(N(tc.Top)).Append(", ").Append(N(tc.Bottom)).Append(")\n");
            }

            if (texture.Alpha is { } alpha)
                text.Append("    f:SetAlpha(").Append(N(alpha)).Append(")\n");
            if (texture.BlendMode is { Length: > 0 } blend)
                text.Append("    f:SetBlendMode(").Append(Q(blend)).Append(")\n");
        }

        if (frame.Kind is FrameKind.FONTSTRING or FrameKind.BUTTON && visual.Text is { } label)
        {
            if (label.Text is { Length: > 0 } value)
                text.Append("    f:SetText(").Append(GlobalStringToken().IsMatch(value) ? $"_G[{Q(value)}] or {Q(value)}" : Q(value)).Append(")\n");
            if (frame.Kind == FrameKind.FONTSTRING)
            {
                if (label.JustifyHorizontal is { } h)
                    text.Append("    f:SetJustifyH(").Append(Q(h)).Append(")\n");
                if (label.JustifyVertical is { } v)
                    text.Append("    f:SetJustifyV(").Append(Q(v)).Append(")\n");
            }
        }

        if (frame.Kind == FrameKind.STATUSBAR && visual.StatusBar is { } bar)
        {
            if (bar.MinValue is { } min && bar.MaxValue is { } max)
                text.Append("    f:SetMinMaxValues(").Append(N(min)).Append(", ").Append(N(max)).Append(")\n");
            if (bar.DefaultValue is { } current)
                text.Append("    f:SetValue(").Append(N(current)).Append(")\n");
            if (bar.BarTexture is { Length: > 0 } barTexture)
                text.Append("    f:SetStatusBarTexture(").Append(Q(barTexture.Replace('/', '\\'))).Append(")\n");
            if (bar.BarColor is { } barColor)
                text.Append("    f:SetStatusBarColor(").Append(Color(barColor)).Append(")\n");
        }
    }

    private static string Color(ColorRgba c) => $"{N(c.R)}, {N(c.G)}, {N(c.B)}, {N(c.A)}";

    private static string N(double value)
    {
        var text = value.ToString("0.######", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    /// <summary>A Lua string literal.</summary>
    private static string Q(string value)
    {
        var literal = new StringBuilder("\"");
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\': literal.Append("\\\\"); break;
                case '"': literal.Append("\\\""); break;
                case '\n': literal.Append("\\n"); break;
                case '\r': literal.Append("\\r"); break;
                case '\t': literal.Append("\\t"); break;
                default:
                    if (c < 32)
                        literal.Append('\\').Append(((int)c).ToString("000", CultureInfo.InvariantCulture));
                    else
                        literal.Append(c);
                    break;
            }
        }

        return literal.Append('"').ToString();
    }
}
