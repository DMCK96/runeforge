using System.Globalization;
using MoonSharp.Interpreter;

namespace Runeforge.Sim;

/// <summary>
/// The 3.3.5a widget method tables. A method the 3.3.5a client does not have is simply absent, so calling it fails with
/// "attempt to call method 'X' (a nil value)" exactly as in game (for example <c>SetSize</c> and <c>SetShown</c>).
/// </summary>
internal sealed class WidgetMethods
{
    private static readonly string[] AnchorPoints =
        ["TOPLEFT", "TOP", "TOPRIGHT", "LEFT", "CENTER", "RIGHT", "BOTTOMLEFT", "BOTTOM", "BOTTOMRIGHT"];

    private readonly SimWorld _world;
    private readonly Dictionary<SimKind, Table> _metaTables = [];

    public WidgetMethods(SimWorld world)
    {
        _world = world;
        foreach (var kind in Enum.GetValues<SimKind>())
        {
            var methods = new Table(world.Lua);
            AddCommon(methods, kind);
            if (world.Profile == SimProfile.Ascension)
                AddAscension(methods, kind);
            if (kind == SimKind.Texture)
                AddTexture(methods);
            else if (kind == SimKind.FontString)
                AddFontString(methods);
            else
                AddFrame(methods, kind);

            var meta = new Table(world.Lua);
            meta["__index"] = methods;
            _metaTables[kind] = meta;
        }
    }

    public Table MetaTableFor(SimKind kind) => _metaTables[kind];

    private readonly record struct Args(CallbackArguments Raw)
    {
        public int Count => Raw.Count - 1;

        public bool IsNil(int index) => Raw.Count <= index + 1 || Raw[index + 1].IsNil();

        public string? Str(int index) => IsNil(index) ? null : Raw[index + 1].CastToString();

        public double Num(int index, double fallback = 0) =>
            IsNil(index) ? fallback : Raw[index + 1].CastToNumber() ?? fallback;

        public bool Bool(int index) => !IsNil(index) && Raw[index + 1].CastToBool();

        public DynValue Value(int index) => Raw.Count <= index + 1 ? DynValue.Nil : Raw[index + 1];
    }

    private void Def(Table table, string name, Func<SimObject, Args, DynValue> body) =>
        table[name] = DynValue.NewCallback((_, args) =>
        {
            var self = _world.Resolve(args[0]);
            return body(self, new Args(args));
        }, name);

    private static DynValue Number(double value) => DynValue.NewNumber(value);

    private static DynValue Text(string? value) => value is null ? DynValue.Nil : DynValue.NewString(value);

    private static DynValue Bool(bool value) => DynValue.NewBoolean(value);

    /// <summary>The 3.3.5a client's predicates (<c>IsShown</c>, <c>IsEnabled</c>, <c>GetChecked</c>) return 1 or nil, not booleans; code compares them with <c>== 1</c>.</summary>
    private static DynValue Flag(bool value) => value ? DynValue.NewNumber(1) : DynValue.Nil;

    private void Stub(Table table, params string[] names)
    {
        foreach (var name in names)
            Def(table, name, (_, _) => DynValue.Nil);
    }

    private void AddCommon(Table t, SimKind kind)
    {
        Def(t, "GetName", (o, _) => Text(o.Name));
        Def(t, "GetObjectType", (o, _) => Text(o.TypeName));
        Def(t, "GetParent", (o, _) => o.Parent is null ? DynValue.Nil : DynValue.NewTable(o.Parent.Table));
        Def(t, "SetWidth", (o, a) => { o.Width = a.Num(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "SetHeight", (o, a) => { o.Height = a.Num(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetWidth", (o, _) => Number(o.Width > 0 ? o.Width : UsesTextSize(o) ? _world.TextSize(o).Width : Rect(o)?.Width ?? 0));
        Def(t, "GetHeight", (o, _) => Number(o.Height > 0 ? o.Height : UsesTextSize(o) ? _world.TextSize(o).Height : Rect(o)?.Height ?? 0));
        Def(t, "SetAlpha", (o, a) => { o.Alpha = a.Num(0, 1); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetAlpha", (o, _) => Number(o.Alpha));
        Def(t, "SetPoint", (o, a) => SetPoint(o, a));
        Def(t, "ClearAllPoints", (o, _) => { o.Points.Clear(); o.SetAllPoints = false; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetNumPoints", (o, _) => Number(o.Points.Count));
        Def(t, "GetPoint", (o, a) => GetPoint(o, a));
        Def(t, "SetAllPoints", (o, a) =>
        {
            o.Points.Clear();
            o.SetAllPoints = true;
            o.AllPointsTarget = a.Value(0) is { Type: DataType.Table } target ? _world.ResolveTable(target.Table)
                : a.Value(0) is { Type: DataType.String } named ? _world.Find(named.String) : null;
            _world.Touch();
            return DynValue.Nil;
        });
        Def(t, "Show", (o, _) => { SetShown(o, true); return DynValue.Nil; });
        Def(t, "Hide", (o, _) => { SetShown(o, false); return DynValue.Nil; });
        Def(t, "IsShown", (o, _) => Flag(o.Shown));
        Def(t, "IsVisible", (o, _) => Flag(o.IsVisible));
        Def(t, "GetLeft", (o, _) => Edge(o, r => r.Left + _world.Screen.Width / 2));
        Def(t, "GetRight", (o, _) => Edge(o, r => r.Right + _world.Screen.Width / 2));
        Def(t, "GetBottom", (o, _) => Edge(o, r => r.Bottom + _world.Screen.Height / 2));
        Def(t, "GetTop", (o, _) => Edge(o, r => r.Top + _world.Screen.Height / 2));
        Def(t, "GetCenter", (o, _) =>
            Rect(o) is { } r
                ? DynValue.NewTuple(Number(r.CenterX + _world.Screen.Width / 2), Number(r.CenterY + _world.Screen.Height / 2))
                : DynValue.Nil);
        Def(t, "SetParent", (o, a) =>
        {
            if (o.IsRegion && a.Value(0).IsNil())
                throw new ScriptRuntimeException("Cannot set a 'nil' parent for fonts or textures");
            var next = a.Value(0) is { Type: DataType.Table } p ? _world.ResolveTable(p.Table) : _world.UIParent;
            if (o.Parent is not null)
                (o.IsRegion ? o.Parent.Regions : o.Parent.Children).Remove(o);
            o.Parent = next;
            (o.IsRegion ? next!.Regions : next!.Children).Add(o);
            _world.Touch();
            return DynValue.Nil;
        });
    }

    /// <summary>Methods Ascension's client adds to 3.3.5a widgets (retail-style API).</summary>
    private void AddAscension(Table t, SimKind kind)
    {
        Def(t, "SetSize", (o, a) => { o.Width = a.Num(0); o.Height = a.Num(1, o.Width); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetSize", (o, _) => DynValue.NewTuple(
            Number(o.Width > 0 ? o.Width : Rect(o)?.Width ?? 0), Number(o.Height > 0 ? o.Height : Rect(o)?.Height ?? 0)));
        Def(t, "SetShown", (o, a) => { SetShown(o, a.Bool(0)); return DynValue.Nil; });
        if (kind == SimKind.Texture)
        {
            Stub(t, "SetDollyStartCoords", "SetDollyEndCoords", "SetDollyTimeScale", "MoveDollyForward", "MoveDollyBackward",
                "ResetDolly");
        }

        Def(t, "HookEvent", (o, a) => { o.HookedEvents.Add(a.Str(0) ?? string.Empty); return DynValue.Nil; });
        Def(t, "UnhookEvent", (o, a) => { o.HookedEvents.Remove(a.Str(0) ?? string.Empty); return DynValue.Nil; });
        Def(t, "ClearAndSetPoint", (o, a) =>
        {
            o.Points.Clear();
            o.SetAllPoints = false;
            return SetPoint(o, a);
        });
        Def(t, "GetEffectiveScale", (o, _) =>
        {
            var scale = 1.0;
            for (var at = o; at is not null; at = at.Parent)
                scale *= at.Scale;
            return Number(scale);
        });
        Def(t, "IsObjectType", (o, a) => Bool(string.Equals(o.TypeName, a.Str(0), StringComparison.OrdinalIgnoreCase)
            || (a.Str(0) == "Frame" && !o.IsRegion) || (a.Str(0) == "Region")));
        Stub(t, "SetIgnoreParentAlpha", "SetIgnoreParentScale", "SetClipsChildren", "SetFlattensRenderLayers",
            "SetPropagateKeyboardInput", "SetMouseClickEnabled", "SetMouseMotionEnabled", "SetResizeBounds", "SetSnapToPixelGrid",
            "SetTexelSnappingBias", "SetRotation", "SetMask", "SetMaxLines", "SetCanFocus", "SetIgnoreParentLayout");
        if (kind is SimKind.Button or SimKind.CheckButton)
        {
            foreach (var state in new[] { "Normal", "Pushed", "Highlight", "Disabled" })
            {
                var captured = state;
                Def(t, $"Set{captured}Atlas", (o, a) => { SetAtlas(StateTexture(o, captured), a.Str(0), a.Value(1)); return DynValue.Nil; });
            }

            Def(t, "SetEnabled", (o, a) => { o.Enabled = a.Bool(0); return DynValue.Nil; });
            Stub(t, "SetCheckedAtlas", "SetDisabledCheckedAtlas", "SetCheckedTexture", "SetDisabledCheckedTexture");
        }

        if (kind == SimKind.Texture)
        {
            Def(t, "SetAtlas", (o, a) => { SetAtlas(o, a.Str(0), a.Value(1)); return DynValue.Nil; });
            Def(t, "GetAtlas", (o, _) => Text(o.Atlas));
            Def(t, "SetColorTexture", (o, a) =>
            {
                o.Texture = null;
                o.Color = [a.Num(0), a.Num(1), a.Num(2), a.Num(3, 1)];
                _world.Touch();
                return DynValue.Nil;
            });
        }
    }

    /// <summary>
    /// Applies an atlas: its file and texture coordinates from the client's <c>AtlasInfo</c> table (name to file, width,
    /// height, left, right, top, bottom). With no atlas table the texture is recorded as <c>atlas:name</c>.
    /// </summary>
    private void SetAtlas(SimObject item, string? name, DynValue useAtlasSize)
    {
        item.Atlas = name;
        if (name is null)
        {
            item.Texture = null;
            item.TexCoords = null;
            _world.Touch();
            return;
        }

        if (_world.Global("AtlasInfo") is { Type: DataType.Table } atlases
            && atlases.Table.Get(name) is { Type: DataType.Table } entry)
        {
            var row = entry.Table;
            item.Texture = row.Get(1).CastToString();
            item.TexCoords = [row.Get(4).CastToNumber() ?? 0, row.Get(5).CastToNumber() ?? 1, row.Get(6).CastToNumber() ?? 0, row.Get(7).CastToNumber() ?? 1];
            var asSize = useAtlasSize.Type == DataType.Boolean ? useAtlasSize.Boolean : !useAtlasSize.IsNil() && useAtlasSize.CastToNumber() is not 0 and not null;
            if (asSize)
            {
                item.Width = row.Get(2).CastToNumber() ?? 0;
                item.Height = row.Get(3).CastToNumber() ?? 0;
            }
        }
        else
        {
            item.Texture = "atlas:" + name;
            item.TexCoords = null;
        }

        _world.Touch();
    }

    private void AddFrame(Table t, SimKind kind)
    {
        Def(t, "SetFrameStrata", (o, a) => { o.Strata = a.Str(0)?.ToUpperInvariant(); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetFrameStrata", (o, _) => Text(o.Strata ?? o.Parent?.Strata ?? "MEDIUM"));
        Def(t, "SetFrameLevel", (o, a) => { o.Level = (int)a.Num(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetFrameLevel", (o, _) => Number(o.Level ?? (o.Parent is null ? 0 : (o.Parent.Level ?? 0) + 1)));
        Def(t, "SetScale", (o, a) => { o.Scale = a.Num(0, 1); return DynValue.Nil; });
        Def(t, "GetScale", (o, _) => Number(o.Scale));
        Def(t, "EnableMouse", (o, a) => { o.MouseEnabled = a.Bool(0); return DynValue.Nil; });
        Def(t, "IsMouseEnabled", (o, _) => Flag(o.MouseEnabled));
        Def(t, "SetID", (o, a) => { o.Id = (int)a.Num(0); return DynValue.Nil; });
        Def(t, "GetID", (o, _) => Number(o.Id));
        Def(t, "GetNumChildren", (o, _) => Number(o.Children.Count));
        Def(t, "GetNumRegions", (o, _) => Number(o.Regions.Count));
        Def(t, "GetChildren", (o, _) => DynValue.NewTuple([.. o.Children.Select(c => DynValue.NewTable(c.Table))]));
        Def(t, "GetRegions", (o, _) => DynValue.NewTuple([.. o.Regions.Select(c => DynValue.NewTable(c.Table))]));
        Def(t, "CreateTexture", (o, a) => CreateRegion(o, SimKind.Texture, a));
        Def(t, "CreateFontString", (o, a) => CreateRegion(o, SimKind.FontString, a));

        Def(t, "SetScript", (o, a) =>
        {
            var name = a.Str(0) ?? string.Empty;
            if (a.Value(1).Type == DataType.Function)
                o.Scripts[name] = a.Value(1);
            else
                o.Scripts.Remove(name);
            return DynValue.Nil;
        });
        Def(t, "GetScript", (o, a) => o.Scripts.TryGetValue(a.Str(0) ?? string.Empty, out var f) ? f : DynValue.Nil);
        Def(t, "HasScript", (o, a) => Bool(o.Scripts.ContainsKey(a.Str(0) ?? string.Empty)));
        Def(t, "HookScript", (o, a) =>
        {
            var name = a.Str(0) ?? string.Empty;
            if (!o.Hooks.TryGetValue(name, out var list))
                o.Hooks[name] = list = [];
            if (a.Value(1).Type == DataType.Function)
                list.Add(a.Value(1));
            return DynValue.Nil;
        });
        Def(t, "RegisterEvent", (o, a) => { o.Events.Add(a.Str(0) ?? string.Empty); return DynValue.Nil; });
        Def(t, "RegisterAllEvents", (o, _) => { o.AllEvents = true; return DynValue.Nil; });
        Def(t, "UnregisterAllEvents", (o, _) => { o.AllEvents = false; o.Events.Clear(); return DynValue.Nil; });
        Def(t, "UnregisterEvent", (o, a) => { o.Events.Remove(a.Str(0) ?? string.Empty); return DynValue.Nil; });
        Def(t, "IsEventRegistered", (o, a) => Bool(o.Events.Contains(a.Str(0) ?? string.Empty)));
        Stub(t, "SetMovable", "SetResizable", "SetClampedToScreen", "SetToplevel", "EnableKeyboard", "SetBackdrop",
            "SetBackdropColor", "SetBackdropBorderColor", "SetHitRectInsets", "Raise", "Lower", "RegisterForDrag",
            "StartMoving", "StopMovingOrSizing", "SetUserPlaced", "SetMinResize", "SetMaxResize", "SetClampRectInsets",
            "SetDepth", "SetFrameStrata_", "EnableMouseWheel", "SetDontSavePosition");
        Def(t, "SetAttribute", (o, a) =>
        {
            var name = a.Str(0) ?? string.Empty;
            o.Attributes[name] = a.Value(1);
            _world.CallScript(o, "OnAttributeChanged", Text(name), a.Value(1));
            return DynValue.Nil;
        });
        Def(t, "GetAttribute", (o, a) => o.Attributes.TryGetValue(a.Str(0) ?? string.Empty, out var v) ? v : DynValue.Nil);

        switch (kind)
        {
            case SimKind.Button:
            case SimKind.CheckButton:
                AddButton(t, kind);
                break;
            case SimKind.StatusBar:
            case SimKind.Slider:
                AddRange(t);
                break;
            case SimKind.EditBox:
                AddEditBox(t);
                break;
            case SimKind.ScrollFrame:
                AddScrollFrame(t);
                break;
        }
    }

    private void AddButton(Table t, SimKind kind)
    {
        Def(t, "SetText", (o, a) => { o.Text = a.Str(0); if (o.ButtonFontString is { } label) label.Text = o.Text; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetText", (o, _) => Text(o.Text));
        Def(t, "Enable", (o, _) => { o.Enabled = true; return DynValue.Nil; });
        Def(t, "Disable", (o, _) => { o.Enabled = false; return DynValue.Nil; });
        Def(t, "IsEnabled", (o, _) => Flag(o.Enabled));
        Def(t, "Click", (o, _) => { _world.CallScript(o, "OnClick", Text("LeftButton"), Bool(false)); return DynValue.Nil; });
        foreach (var state in kind == SimKind.CheckButton
                     ? new[] { "Normal", "Pushed", "Highlight", "Disabled", "Checked", "DisabledChecked" }
                     : new[] { "Normal", "Pushed", "Highlight", "Disabled" })
        {
            var captured = state;
            Def(t, $"Set{captured}Texture", (o, a) =>
            {
                var region = StateTexture(o, captured);
                region.Texture = a.Str(0);
                _world.Touch();
                return DynValue.Nil;
            });
            Def(t, $"Get{captured}Texture", (o, _) => DynValue.NewTable(StateTexture(o, captured).Table));
        }

        Stub(t, "RegisterForClicks", "SetNormalFontObject", "SetHighlightFontObject", "SetDisabledFontObject",
            "SetPushedTextOffset", "LockHighlight", "UnlockHighlight", "SetTextColor");
        Def(t, "GetTextWidth", (o, _) => Number(o.ButtonFontString is { } label ? _world.TextSize(label).Width : 0));
        Def(t, "GetButtonState", (o, _) => Text(o.ButtonState));
        Def(t, "SetButtonState", (o, a) => { o.ButtonState = string.Equals(a.Str(0), "PUSHED", StringComparison.OrdinalIgnoreCase) ? "PUSHED" : "NORMAL"; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetFontString", (o, _) => o.ButtonFontString is { } label ? DynValue.NewTable(label.Table) : DynValue.Nil);
        if (kind == SimKind.CheckButton)
        {
            Def(t, "SetChecked", (o, a) => { o.Value = a.Bool(0) ? 1 : 0; return DynValue.Nil; });
            Def(t, "GetChecked", (o, _) => Flag(o.Value > 0));
        }
    }

    /// <summary>A font string with no size of its own is as large as its text, unless two anchors stretch it.</summary>
    private static bool UsesTextSize(SimObject item) => item.Kind == SimKind.FontString && item.Points.Count < 2 && !item.SetAllPoints;

    private SimObject StateTexture(SimObject button, string state)
    {
        var name = state + "Texture";
        var existing = button.Regions.FirstOrDefault(r => r.Kind == SimKind.Texture && r.FontObject == name);
        if (existing is not null)
            return existing;

        var region = _world.Create(SimKind.Texture, null, button, null);
        region.FontObject = name;
        region.SetAllPoints = true;
        region.DrawLayer = state == "Highlight" ? "HIGHLIGHT" : "ARTWORK";
        return region;
    }

    private void AddRange(Table t)
    {
        Def(t, "SetMinMaxValues", (o, a) => { o.Min = a.Num(0); o.Max = a.Num(1, 1); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetMinMaxValues", (o, _) => DynValue.NewTuple(Number(o.Min), Number(o.Max)));
        Def(t, "SetValue", (o, a) => { o.Value = a.Num(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetValue", (o, _) => Number(o.Value));
        Def(t, "SetStatusBarTexture", (o, a) => { o.BarTexture = a.Str(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetStatusBarTexture", (o, _) => Text(o.BarTexture));
        Def(t, "SetStatusBarColor", (o, a) => { o.Color = [a.Num(0), a.Num(1), a.Num(2), a.Num(3, 1)]; _world.Touch(); return DynValue.Nil; });
        Stub(t, "SetOrientation", "SetValueStep", "SetObeyStepOnDrag");
    }

    private void AddEditBox(Table t)
    {
        Def(t, "SetText", (o, a) => { o.Text = a.Str(0) ?? string.Empty; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetText", (o, _) => Text(o.Text ?? string.Empty));
        Def(t, "GetNumber", (o, _) => Number(double.TryParse(o.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0));
        Stub(t, "SetFocus", "ClearFocus", "SetAutoFocus", "SetMaxLetters", "SetFontObject", "HighlightText", "SetMultiLine",
            "SetNumeric", "SetTextInsets", "SetFont", "SetJustifyH");
        Def(t, "HasFocus", (_, _) => Bool(false));
    }

    private void AddScrollFrame(Table t)
    {
        Def(t, "SetScrollChild", (o, a) => { o.Value = 0; o.AllPointsTarget = a.Value(0) is { Type: DataType.Table } c ? _world.ResolveTable(c.Table) : null; return DynValue.Nil; });
        Def(t, "GetScrollChild", (o, _) => o.AllPointsTarget is null ? DynValue.Nil : DynValue.NewTable(o.AllPointsTarget.Table));
        Def(t, "SetVerticalScroll", (o, a) => { o.Value = a.Num(0); return DynValue.Nil; });
        Def(t, "GetVerticalScroll", (o, _) => Number(o.Value));
        Def(t, "GetVerticalScrollRange", (_, _) => Number(0));
        Def(t, "SetHorizontalScroll", (o, a) => { o.HorizontalScroll = a.Num(0); return DynValue.Nil; });
        Def(t, "GetHorizontalScroll", (o, _) => Number(o.HorizontalScroll));
        Def(t, "GetHorizontalScrollRange", (_, _) => Number(0));
        Stub(t, "UpdateScrollChildRect");
    }

    private void AddTexture(Table t)
    {
        Def(t, "SetTexture", (o, a) =>
        {
            if (a.Value(0).Type == DataType.Number)
            {
                o.Texture = null;
                o.Color = [a.Num(0), a.Num(1), a.Num(2), a.Num(3, 1)];
            }
            else
            {
                o.Texture = a.Str(0);
            }

            _world.Touch();
            return DynValue.Nil;
        });
        Def(t, "GetTexture", (o, _) => o.Texture is { } file && (_world.TextureExists?.Invoke(file) ?? true) ? Text(file) : DynValue.Nil);
        Def(t, "SetTexCoord", (o, a) =>
        {
            o.TexCoords = a.Count >= 8
                ? [Math.Min(a.Num(0), a.Num(2)), Math.Max(a.Num(4), a.Num(6)), Math.Min(a.Num(1), a.Num(5)), Math.Max(a.Num(3), a.Num(7))]
                : [a.Num(0), a.Num(1), a.Num(2), a.Num(3)];
            _world.Touch();
            return DynValue.Nil;
        });
        Def(t, "GetTexCoord", (o, _) =>
        {
            // The client returns the four corners: upper left, lower left, upper right, lower right (x then y each).
            var (left, right, top, bottom) = o.TexCoords is { Length: 4 } c ? (c[0], c[1], c[2], c[3]) : (0d, 1d, 0d, 1d);
            return DynValue.NewTuple(Number(left), Number(top), Number(left), Number(bottom), Number(right), Number(top), Number(right), Number(bottom));
        });
        Def(t, "SetVertexColor", (o, a) => { o.Color = [a.Num(0), a.Num(1), a.Num(2), a.Num(3, 1)]; _world.Touch(); return DynValue.Nil; });
        Def(t, "SetBlendMode", (o, a) => { o.BlendMode = a.Str(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "SetDrawLayer", (o, a) => { o.DrawLayer = a.Str(0) ?? "ARTWORK"; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetDrawLayer", (o, _) => Text(o.DrawLayer));
        Stub(t, "SetDesaturated", "SetGradient", "SetGradientAlpha", "SetHorizTile", "SetVertTile");
    }

    private void AddFontString(Table t)
    {
        Def(t, "SetText", (o, a) => { o.Text = a.Str(0) ?? string.Empty; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetText", (o, _) => Text(o.Text ?? string.Empty));
        Def(t, "SetFormattedText", (o, a) =>
        {
            var format = _world.Lua.Globals.Get("string").Table.Get("format");
            var rest = Enumerable.Range(0, a.Count).Select(i => a.Value(i)).ToArray();
            o.Text = _world.Lua.Call(format, rest).CastToString();
            _world.Touch();
            return DynValue.Nil;
        });
        Def(t, "SetFont", (o, a) => { o.FontPath = a.Str(0); o.FontSize = a.Num(1, 12); return DynValue.NewBoolean(true); });
        Def(t, "GetFont", (o, _) => o.FontPath is null && o.FontObject is null ? DynValue.Nil : DynValue.NewTuple(Text(o.FontPath), Number(o.FontSize), Text("")));
        Def(t, "SetFontObject", (o, a) =>
        {
            o.FontObject = a.Value(0) is { Type: DataType.String } s ? s.String : a.Value(0) is { Type: DataType.Table } f ? FontName(f.Table) : null;
            return DynValue.Nil;
        });
        Def(t, "GetFontObject", (o, _) => o.FontObject is null ? DynValue.Nil : _world.Global(o.FontObject));
        Def(t, "SetJustifyH", (o, a) => { o.JustifyH = a.Str(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "SetJustifyV", (o, a) => { o.JustifyV = a.Str(0); _world.Touch(); return DynValue.Nil; });
        Def(t, "GetJustifyH", (o, _) => Text(o.JustifyH ?? "CENTER"));
        Def(t, "GetJustifyV", (o, _) => Text(o.JustifyV ?? "MIDDLE"));
        Def(t, "SetTextColor", (o, a) => { o.Color = [a.Num(0), a.Num(1), a.Num(2), a.Num(3, 1)]; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetTextColor", (o, _) => o.Color is { } c ? DynValue.NewTuple(c.Select(Number).ToArray()) : DynValue.NewTuple(Number(1), Number(1), Number(1), Number(1)));
        Def(t, "SetVertexColor", (o, a) => { o.Color = [a.Num(0), a.Num(1), a.Num(2), a.Num(3, 1)]; _world.Touch(); return DynValue.Nil; });
        Def(t, "GetVertexColor", (o, _) => o.Color is { } c ? DynValue.NewTuple(c.Select(Number).ToArray()) : DynValue.NewTuple(Number(1), Number(1), Number(1), Number(1)));
        Def(t, "GetStringWidth", (o, _) => Number(_world.TextSize(o).Width));
        Def(t, "GetStringHeight", (o, _) => Number(_world.TextSize(o).Height));
        Def(t, "SetDrawLayer", (o, a) => { o.DrawLayer = a.Str(0) ?? "ARTWORK"; _world.Touch(); return DynValue.Nil; });
        Stub(t, "SetShadowColor", "SetShadowOffset", "SetNonSpaceWrap", "SetWordWrap", "SetSpacing", "SetTextHeight", "SetIndentedWordWrap");
    }

    private static string? FontName(Table font) => font.Get("__name") is { Type: DataType.String } s ? s.String : null;

    private DynValue CreateRegion(SimObject owner, SimKind kind, Args a)
    {
        var region = _world.Create(kind, a.Str(0), owner, a.Str(2));
        if (a.Str(1) is { } layer)
            region.DrawLayer = layer;
        if (kind == SimKind.FontString && a.Str(2) is { } font)
            region.FontObject = font;
        return DynValue.NewTable(region.Table);
    }

    private void SetShown(SimObject item, bool shown)
    {
        if (item.Shown == shown)
            return;

        var wasVisible = item.IsVisible;
        item.Shown = shown;
        _world.Touch();
        if (item.IsRegion)
            return;

        var nowVisible = item.IsVisible;
        if (wasVisible == nowVisible)
            return;

        void Walk(SimObject at)
        {
            _world.CallScript(at, nowVisible ? "OnShow" : "OnHide");
            foreach (var child in at.Children.Where(c => c.Shown))
                Walk(child);
        }

        Walk(item);
    }

    private DynValue SetPoint(SimObject item, Args a)
    {
        var point = a.Str(0)?.ToUpperInvariant() ?? string.Empty;
        if (!AnchorPoints.Contains(point))
            throw new ScriptRuntimeException($"SetPoint: Invalid anchor point '{point}'");

        SimObject? relative = null;
        string relativePoint = point;
        double x = 0, y = 0;
        var second = a.Value(1);
        if (second.Type == DataType.Number)
        {
            x = a.Num(1);
            y = a.Num(2);
        }
        else
        {
            relative = second.Type switch
            {
                DataType.Table => _world.ResolveTable(second.Table),
                DataType.String => _world.Find(second.String),
                _ => null,
            };
            if (a.Str(2) is { } named)
                relativePoint = named.ToUpperInvariant();
            x = a.Num(3);
            y = a.Num(4);
        }

        item.Points.Add(new SimPoint(point, relative, relativePoint, x, y));
        item.SetAllPoints = false;
        _world.Touch();
        return DynValue.Nil;
    }

    private DynValue GetPoint(SimObject item, Args a)
    {
        var index = (int)a.Num(0, 1) - 1;
        if (index < 0 || index >= item.Points.Count)
            return DynValue.Nil;

        var p = item.Points[index];
        var relative = p.RelativeTo ?? item.Parent;
        return DynValue.NewTuple(Text(p.Point), relative is null ? DynValue.Nil : DynValue.NewTable(relative.Table),
            Text(p.RelativePoint), Number(p.X), Number(p.Y));
    }

    private Runeforge.Core.Geometry.FrameRect? Rect(SimObject item)
    {
        if (item == _world.UIParent)
            return Runeforge.Core.Geometry.LayoutResolver.ScreenRect(_world.Screen);

        return _world.RectOf(item);
    }

    private DynValue Edge(SimObject item, Func<Runeforge.Core.Geometry.FrameRect, double> pick) =>
        Rect(item) is { } r && (item.Points.Count > 0 || item.SetAllPoints || item == _world.UIParent) ? Number(pick(r)) : DynValue.Nil;
}
