using System.Globalization;
using System.Xml.Linq;
using MoonSharp.Interpreter;
using Runeforge.Core.Import;

namespace Runeforge.Sim;

public sealed partial class SimWorld
{
    private readonly Dictionary<string, XElement> _templates = new(StringComparer.Ordinal);
    private readonly List<(SimObject Item, int PointIndex, string Name)> _pendingAnchors = [];

    /// <summary>Where <c>.toc</c>, <c>.lua</c> and <c>.xml</c> files named by an addon are read from.</summary>
    public IFileSource? Files { get; set; }

    /// <summary>Templates that <c>CreateFrame</c> asked for but no loaded file defines (the frame is created without them).</summary>
    public SortedSet<string> MissingTemplates { get; } = new(StringComparer.Ordinal);

    /// <summary>The names of the <c>virtual="true"</c> templates loaded so far.</summary>
    public IReadOnlyCollection<string> TemplateNames => _templates.Keys;

    /// <summary>
    /// Loads an addon the way the client does: every file its toc lists runs in order, Lua in the shared environment and
    /// XML as frames. Returns false when a file is missing or a script raised an error (the errors are recorded).
    /// </summary>
    public bool LoadToc(string tocPath, Func<string, bool>? skip = null)
    {
        var text = Files?.ReadText(tocPath);
        if (text is null)
        {
            Errors.Add($"{tocPath}: toc file not found");
            return false;
        }

        var directory = tocPath.Contains('\\') ? tocPath[..(tocPath.LastIndexOf('\\') + 1)] : string.Empty;
        var ok = true;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            if (skip is not null && skip(DictionaryFileSource.Normalize(directory + line)))
                continue;
            ok &= LoadFile(directory + line);
        }

        return ok;
    }

    /// <summary>Loads one <c>.lua</c> or <c>.xml</c> file by path.</summary>
    public bool LoadFile(string path)
    {
        var text = Files?.ReadText(path);
        if (text is null)
        {
            Errors.Add($"{path}: file not found");
            return false;
        }

        if (path.EndsWith(".toc", StringComparison.OrdinalIgnoreCase))
            return LoadToc(path);
        if (path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            return LoadXml(text, path);

        if (_loadedScripts.Contains(path))
            return true;

        if (!DeferFailingScripts)
        {
            var loaded = Run(text.TrimStart('﻿'), path);
            if (loaded)
                _loadedScripts.Add(path);
            return loaded;
        }

        var errorsBefore = Errors.Count;
        var missingBefore = new Dictionary<string, int>(Missing);
        if (Run(text.TrimStart('﻿'), path))
        {
            _loadedScripts.Add(path);
            return true;
        }

        _deferredErrors[path] = [.. Errors.Skip(errorsBefore)];
        Errors.RemoveRange(errorsBefore, Errors.Count - errorsBefore);
        Missing.Clear();
        foreach (var (name, count) in missingBefore)
            Missing[name] = count;
        return true;
    }

    /// <summary>
    /// While set, a Lua file that fails to load is not reported but kept for <see cref="RetryDeferredScripts"/>: the client's
    /// shared UI files depend on each other in an order no file states, so a file that ran too early is run again once the
    /// rest has loaded.
    /// </summary>
    public bool DeferFailingScripts { get; set; }

    /// <summary>Runs the deferred files again until none succeeds any more, then reports the ones that still fail.</summary>
    public void RetryDeferredScripts()
    {
        var wasDeferring = DeferFailingScripts;
        DeferFailingScripts = true;
        try
        {
            for (var pass = 0; pass < 8 && _deferredErrors.Count > 0; pass++)
            {
                var before = _deferredErrors.Count;
                foreach (var path in _deferredErrors.Keys.ToArray())
                {
                    _deferredErrors.Remove(path);
                    LoadFile(path);
                }

                if (_deferredErrors.Count >= before)
                    break;
            }
        }
        finally
        {
            DeferFailingScripts = wasDeferring;
        }

        foreach (var errors in _deferredErrors.Values)
            Errors.AddRange(errors);
        _deferredErrors.Clear();
    }

    private readonly HashSet<string> _loadedScripts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _deferredErrors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The height a named font object (a <c>&lt;Font&gt;</c> or <c>&lt;FontString&gt;</c> template) declares, following what it inherits.</summary>
    internal double? FontHeight(string? fontObject)
    {
        for (var depth = 0; fontObject is { Length: > 0 } && depth < 8; depth++)
        {
            if (!_templates.TryGetValue(fontObject, out var element))
                return null;

            if (element.Child("FontHeight") is { } height && ReadNumber(height.Child("AbsValue") ?? height, "val") is { } size)
                return size;
            if (ReadNumber(element, "height") is { } attribute)
                return attribute;

            fontObject = (string?)element.Attribute("inherits");
        }

        return null;
    }

    /// <summary>Registers the <c>virtual="true"</c> templates of an XML file without instantiating anything.</summary>
    public void RegisterTemplates(string xml)
    {
        try
        {
            var document = XDocument.Parse(xml.TrimStart('\uFEFF'));
            foreach (var element in document.Descendants().Where(IsTemplate))
            {
                if ((string?)element.Attribute("name") is { Length: > 0 } name)
                    _templates[name] = element;
            }
        }
        catch (System.Xml.XmlException)
        {
        }
    }

    /// <summary>Loads FrameXML: registers its templates, runs its scripts and instantiates its frames.</summary>
    public bool LoadXml(string xml, string chunkName = "xml")
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml.TrimStart('﻿'), LoadOptions.SetLineInfo);
        }
        catch (System.Xml.XmlException ex)
        {
            Errors.Add($"{chunkName}: {ex.Message}");
            return false;
        }

        var root = document.Root;
        if (root is null || root.Name.LocalName != "Ui")
        {
            Errors.Add($"{chunkName}: expected a <Ui> root element");
            return false;
        }

        var before = Errors.Count;
        foreach (var virtualElement in root.Descendants().Where(IsTemplate))
        {
            if ((string?)virtualElement.Attribute("name") is { Length: > 0 } name)
                _templates[name] = new XElement(virtualElement);
        }

        TemplateExpander.Expand(root, name => _templates.GetValueOrDefault(name), markInherited: true);
        LoadChildren(root, null, chunkName);
        ResolvePendingAnchors();
        return Errors.Count == before;
    }

    /// <summary>Virtual templates, and named font objects, which other elements inherit from by name.</summary>
    private static bool IsTemplate(XElement element) => IsVirtual(element) || element.Name.LocalName == "Font";

    private static bool IsVirtual(XElement element) =>
        string.Equals((string?)element.Attribute("virtual"), "true", StringComparison.OrdinalIgnoreCase);

    private void LoadChildren(XElement container, SimObject? parent, string chunk)
    {
        foreach (var child in container.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "Script":
                    LoadScriptElement(child, chunk);
                    break;
                case "Include":
                    if ((string?)child.Attribute("file") is { Length: > 0 } include)
                        LoadFile(DirectoryOf(chunk) + include);
                    break;
                default:
                    if (KindOfTag(child.Name.LocalName) is { } kind && !IsVirtual(child))
                        Instantiate(child, kind, parent, chunk);
                    break;
            }
        }
    }

    private static string DirectoryOf(string chunk) =>
        chunk.Contains('\\') ? chunk[..(chunk.LastIndexOf('\\') + 1)] : string.Empty;

    private void LoadScriptElement(XElement script, string chunk)
    {
        if ((string?)script.Attribute("file") is { Length: > 0 } file)
        {
            LoadFile(DirectoryOf(chunk) + file);
            return;
        }

        if (!string.IsNullOrWhiteSpace(script.Value))
            Run(script.Value, chunk + ":Script");
    }

    private static SimKind? KindOfTag(string tag) => tag switch
    {
        "Frame" or "GameTooltip" or "ColorSelect" or "SimpleHTML" or "Browser" or "Minimap" or "MovieFrame" or "Checkout"
            or "QuestPOIFrame" => SimKind.Frame,
        "Button" => SimKind.Button,
        "CheckButton" => SimKind.CheckButton,
        "EditBox" => SimKind.EditBox,
        "ScrollFrame" => SimKind.ScrollFrame,
        "Slider" => SimKind.Slider,
        "StatusBar" => SimKind.StatusBar,
        "Model" or "PlayerModel" or "DressUpModel" or "TabardModel" => SimKind.Model,
        "Cooldown" => SimKind.Cooldown,
        "MessageFrame" or "ScrollingMessageFrame" => SimKind.MessageFrame,
        "Texture" => SimKind.Texture,
        "FontString" => SimKind.FontString,
        _ => null,
    };

    /// <summary>Creates a frame from Lua's <c>CreateFrame</c>, applying the template it names when there is one.</summary>
    internal SimObject CreateWithTemplate(SimKind kind, string? name, SimObject parent, string inherits)
    {
        foreach (var template in inherits.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!_templates.ContainsKey(template))
                MissingTemplates.Add(template);
        }

        var wrapper = new XElement("Ui", new XElement(kind.ToString(), new XAttribute("inherits", inherits)));
        var element = wrapper.Elements().First();
        if (name is not null)
            element.SetAttributeValue("name", name);

        TemplateExpander.Expand(wrapper, template => _templates.GetValueOrDefault(template), markInherited: true);
        var created = Instantiate(element, kind, parent, "CreateFrame");
        ResolvePendingAnchors();
        return created;
    }

    private SimObject Instantiate(XElement element, SimKind kind, SimObject? parent, string chunk)
    {
        var parentObject = parent ?? UIParent;
        var parentAttribute = (string?)element.Attribute("parent");
        if (parentAttribute is { Length: > 0 })
            parentObject = ResolveName(ExpandName(parentAttribute, parent)) ?? parentObject;

        var name = (string?)element.Attribute("name");
        var expanded = name is null ? null : ExpandName(name, parent);
        var inherits = (string?)element.Attribute("inherits");
        var item = Create(kind, expanded, parentObject, inherits);
        if (element.Attribute(TemplateExpander.InheritedAttribute) is not null && parent is not null)
            item.TemplateOwner = parent.TemplateOwner ?? parent;
        if (element.Name.LocalName != kind.ToString())
            item.Tag = element.Name.LocalName;
        item.Shown = !ReadBool(element, "hidden");
        item.Id = (int?)ReadNumber(element, "id") ?? 0;
        if ((string?)element.Attribute("frameStrata") is { Length: > 0 } strata)
            item.Strata = strata.ToUpperInvariant();
        if (ReadNumber(element, "frameLevel") is { } level)
            item.Level = (int)level;
        if (ReadBool(element, "setAllPoints"))
        {
            item.SetAllPoints = true;
        }

        if ((string?)element.Attribute("parentKey") is { Length: > 0 } key)
            parentObject.Table[key] = DynValue.NewTable(item.Table);

        ReadSize(element, item);
        ReadAnchors(element, item);
        ApplyAttributes(element, item);
        foreach (var (attributeName, value) in ReadAttributes(element))
            item.Attributes[attributeName] = value;

        foreach (var layers in element.Children("Layers"))
        {
            foreach (var layer in layers.Children("Layer"))
            {
                var level2 = (string?)layer.Attribute("level") ?? "ARTWORK";
                foreach (var region in layer.Elements())
                {
                    if (KindOfTag(region.Name.LocalName) is SimKind.Texture or SimKind.FontString)
                        InstantiateRegion(region, item, level2.ToUpperInvariant());
                }
            }
        }

        foreach (var frames in element.Children("Frames"))
            LoadChildren(frames, item, chunk);

        foreach (var scrollChild in element.Children("ScrollChild"))
        {
            foreach (var childElement in scrollChild.Elements())
            {
                if (KindOfTag(childElement.Name.LocalName) is { } childKind)
                {
                    var child = Instantiate(childElement, childKind, item, chunk);
                    item.AllPointsTarget = child;
                }
            }
        }

        ReadStateTextures(element, item);
        ReadButtonText(element, item);
        ReadStatusBar(element, item);

        var initialising = item.TemplateOwner ?? (item.Inherits is { Length: > 0 } ? item : null);
        if (initialising is not null)
            _initialising.Push(initialising);
        try
        {
            if ((string?)element.Attribute("mixin") is { Length: > 0 } mixins)
                ApplyMixins(item, mixins);

            foreach (var scripts in element.Children("Scripts"))
                ReadScripts(scripts, item, chunk);

            foreach (var (attributeName, value) in ReadAttributes(element))
                CallScript(item, "OnAttributeChanged", DynValue.NewString(attributeName), value);

            CallScript(item, "OnLoad");
        }
        finally
        {
            if (initialising is not null)
                _initialising.Pop();
        }

        return item;
    }

    private static IEnumerable<(string Name, DynValue Value)> ReadAttributes(XElement element)
    {
        foreach (var attribute in element.Children("Attributes").SelectMany(a => a.Children("Attribute")))
        {
            if ((string?)attribute.Attribute("name") is not { Length: > 0 } attributeName)
                continue;

            var raw = (string?)attribute.Attribute("value") ?? string.Empty;
            var type = (string?)attribute.Attribute("type");
            yield return (attributeName, type == "number" && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                ? DynValue.NewNumber(number)
                : type == "boolean" ? DynValue.NewBoolean(raw.Equals("true", StringComparison.OrdinalIgnoreCase))
                : DynValue.NewString(raw));
        }
    }

    private void InstantiateRegion(XElement element, SimObject owner, string layer)
    {
        var kind = KindOfTag(element.Name.LocalName)!.Value;
        var name = (string?)element.Attribute("name");
        var region = Create(kind, name is null ? null : ExpandName(name, owner), owner, (string?)element.Attribute("inherits"));
        if (element.Attribute(TemplateExpander.InheritedAttribute) is not null)
            region.TemplateOwner = owner.TemplateOwner ?? owner;
        region.DrawLayer = (string?)element.Attribute("drawLayer")?.Value.ToUpperInvariant() ?? layer;
        region.Shown = !ReadBool(element, "hidden");
        if (ReadBool(element, "setAllPoints"))
            region.SetAllPoints = true;
        if ((string?)element.Attribute("parentKey") is { Length: > 0 } key)
            owner.Table[key] = DynValue.NewTable(region.Table);

        ReadSize(element, region);
        ReadAnchors(element, region);

        if (kind == SimKind.Texture)
        {
            region.Texture = (string?)element.Attribute("file");
            region.BlendMode = (string?)element.Attribute("alphaMode");
            if (ReadNumber(element, "alpha") is { } alpha)
                region.Alpha = alpha;
            if (element.Child("TexCoords") is { } coords)
            {
                region.TexCoords = [ReadNumber(coords, "left") ?? 0, ReadNumber(coords, "right") ?? 1,
                    ReadNumber(coords, "top") ?? 0, ReadNumber(coords, "bottom") ?? 1];
            }

            if (element.Child("Color") is { } color)
                region.Color = ReadColor(color);
        }
        else
        {
            var text = (string?)element.Attribute("text");
            region.Text = text is null ? null : GlobalStringOrText(text);
            region.JustifyH = (string?)element.Attribute("justifyH");
            region.JustifyV = (string?)element.Attribute("justifyV");
            region.FontObject = (string?)element.Attribute("inherits");
            if ((string?)element.Attribute("font") is { Length: > 0 } font)
                region.FontPath = font;
            if (element.Child("Color") is { } color)
                region.Color = ReadColor(color);
            if (element.Child("FontHeight") is { } height && ReadNumber(height.Child("AbsValue") ?? height, "val") is { } size)
                region.FontSize = size;
        }

        Touch();
    }

    private void ApplyAttributes(XElement element, SimObject item)
    {
        if ((string?)element.Attribute("text") is { } text && item.Kind is SimKind.Button or SimKind.CheckButton or SimKind.EditBox)
            item.Text = GlobalStringOrText(text);
        if (ReadBool(element, "enableMouse"))
            item.MouseEnabled = true;
        if (item.Kind == SimKind.EditBox && (string?)element.Attribute("text") is null)
            item.Text = string.Empty;
    }

    private void ReadButtonText(XElement element, SimObject item)
    {
        if (item.Kind is not (SimKind.Button or SimKind.CheckButton) || element.Child("ButtonText") is not { } label)
            return;

        var name = (string?)label.Attribute("name");
        var region = Create(SimKind.FontString, name is null ? null : ExpandName(name, item), item, null);
        if (label.Attribute(TemplateExpander.InheritedAttribute) is not null)
            region.TemplateOwner = item.TemplateOwner ?? item;
        region.Tag = "ButtonText";
        region.DrawLayer = "ARTWORK";
        region.Text = item.Text;
        if ((string?)label.Attribute("parentKey") is { Length: > 0 } key)
            item.Table[key] = DynValue.NewTable(region.Table);
        ReadAnchors(label, region);
        item.ButtonFontString = region;
    }

    private void ReadStateTextures(XElement element, SimObject item)
    {
        foreach (var state in new[] { "Normal", "Pushed", "Highlight", "Disabled" })
        {
            if (element.Child(state + "Texture") is not { } texture)
                continue;

            var textureName = (string?)texture.Attribute("name");
            var region = Create(SimKind.Texture, textureName is null ? null : ExpandName(textureName, item), item, null);
            if (texture.Attribute(TemplateExpander.InheritedAttribute) is not null)
                region.TemplateOwner = item.TemplateOwner ?? item;
            region.FontObject = state + "Texture";
            region.Texture = (string?)texture.Attribute("file");
            region.SetAllPoints = true;
            region.DrawLayer = state == "Highlight" ? "HIGHLIGHT" : "ARTWORK";
            ReadSize(texture, region);
            ReadAnchors(texture, region);
            if (region.Points.Count > 0)
                region.SetAllPoints = false;
        }
    }

    private void ReadStatusBar(XElement element, SimObject item)
    {
        if (item.Kind is not (SimKind.StatusBar or SimKind.Slider))
            return;

        item.Min = ReadNumber(element, "minValue") ?? 0;
        item.Max = ReadNumber(element, "maxValue") ?? 1;
        item.Value = ReadNumber(element, "defaultValue") ?? item.Min;
        if (element.Child("BarTexture") is { } bar)
            item.BarTexture = (string?)bar.Attribute("file");
        if (element.Child("BarColor") is { } color)
            item.Color = ReadColor(color);
    }

    private void ApplyMixins(SimObject item, string mixins)
    {
        var tables = new List<DynValue> { DynValue.NewTable(item.Table) };
        foreach (var name in mixins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var mixin = Global(name);
            if (mixin.Type == DataType.Table)
                tables.Add(mixin);
            else
                Errors.Add($"{item.Name ?? item.TypeName}: mixin '{name}' is not defined");
        }

        if (tables.Count > 1)
            _lua.Call(Global("Mixin"), tables.ToArray());
    }

    private void ReadScripts(XElement scripts, SimObject item, string chunk)
    {
        foreach (var handler in scripts.Elements())
        {
            var name = handler.Name.LocalName;
            DynValue? function = null;
            if ((string?)handler.Attribute("function") is { Length: > 0 } functionName)
            {
                function = Global(functionName);
                if (function.Type != DataType.Function)
                {
                    Errors.Add($"{chunk}:{name}: function '{functionName}' is not defined");
                    function = null;
                }
            }
            else if ((string?)handler.Attribute("method") is { Length: > 0 } method)
            {
                function = _lua.LoadString($"local self = ... ; return self:{method}(select(2, ...))", null, $"{chunk}:{name}");
            }
            else if (!string.IsNullOrWhiteSpace(handler.Value))
            {
                var parameters = ParametersOf(name);
                try
                {
                    var chunkName = $"{chunk}:{item.Name ?? item.TypeName}:{name}";
                    var wrapped = $"return function({parameters})\n{handler.Value}\nend";
                    _chunkSources[chunkName] = wrapped;
                    function = _lua.LoadString(wrapped, null, chunkName);
                    function = _lua.Call(function);
                }
                catch (SyntaxErrorException ex)
                {
                    Errors.Add($"{chunk}:{name}: {ex.DecoratedMessage}");
                    function = null;
                }
            }

            if (function is not null)
                item.Scripts[name] = function;
        }
    }

    private static string ParametersOf(string script) => script switch
    {
        "OnEvent" => "self, event, arg1, arg2, arg3, arg4, arg5, arg6, arg7, arg8, arg9, ...",
        "OnClick" or "OnDoubleClick" => "self, button, down, ...",
        "OnUpdate" => "self, elapsed, ...",
        "OnEnter" or "OnLeave" => "self, motion, ...",
        "OnValueChanged" => "self, value, ...",
        "OnMouseWheel" => "self, delta, ...",
        "OnTextChanged" => "self, userInput, ...",
        "OnMouseDown" or "OnMouseUp" => "self, button, ...",
        "OnKeyDown" or "OnKeyUp" or "OnChar" => "self, key, ...",
        _ => "self, arg1, arg2, arg3, arg4, ...",
    };

    private void ReadSize(XElement element, SimObject item)
    {
        if (element.Child("Size") is not { } size)
            return;

        var dimension = size.Child("AbsDimension") ?? size;
        if (ReadNumber(dimension, "x") is { } x)
            item.Width = x;
        if (ReadNumber(dimension, "y") is { } y)
            item.Height = y;
    }

    private void ReadAnchors(XElement element, SimObject item)
    {
        foreach (var anchor in element.Children("Anchors").SelectMany(a => a.Children("Anchor")))
        {
            var point = ((string?)anchor.Attribute("point") ?? "TOPLEFT").ToUpperInvariant();
            var relativePoint = ((string?)anchor.Attribute("relativePoint") ?? point).ToUpperInvariant();
            var offset = anchor.Child("Offset")?.Child("AbsDimension") ?? anchor.Child("Offset") ?? anchor;
            var x = ReadNumber(offset, "x") ?? 0;
            var y = ReadNumber(offset, "y") ?? 0;
            var relativeName = (string?)anchor.Attribute("relativeTo");
            SimObject? relative = null;
            if (relativeName is { Length: > 0 })
            {
                var expanded = ExpandName(relativeName, item.Parent);
                relative = ResolveName(expanded);
                if (relative is null)
                    _pendingAnchors.Add((item, item.Points.Count, expanded));
            }

            item.Points.Add(new SimPoint(point, relative, relativePoint, x, y));
        }

        if (item.Points.Count > 0)
            item.SetAllPoints = false;
        Touch();
    }

    private void ResolvePendingAnchors()
    {
        foreach (var (item, index, name) in _pendingAnchors.ToArray())
        {
            if (ResolveName(name) is { } relative && index < item.Points.Count)
                item.Points[index] = item.Points[index] with { RelativeTo = relative };
            else if (index < item.Points.Count)
                Errors.Add($"{item.Name ?? item.TypeName}: anchor relativeTo '{name}' does not exist");
        }

        _pendingAnchors.Clear();
        Touch();
    }

    private SimObject? ResolveName(string name) =>
        name == "UIParent" ? UIParent : Global(name) is { Type: DataType.Table } table ? ResolveTable(table.Table) : null;

    private static string ExpandName(string name, SimObject? parent) =>
        name.Replace("$parent", parent?.Name ?? string.Empty, StringComparison.Ordinal);

    private string GlobalStringOrText(string text) =>
        Global(text) is { Type: DataType.String } global ? global.String : text;

    private static bool ReadBool(XElement element, string attribute) =>
        string.Equals((string?)element.Attribute(attribute), "true", StringComparison.OrdinalIgnoreCase);

    private static double? ReadNumber(XElement element, string attribute) =>
        double.TryParse((string?)element.Attribute(attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static double[] ReadColor(XElement color) =>
        [ReadNumber(color, "r") ?? 0, ReadNumber(color, "g") ?? 0, ReadNumber(color, "b") ?? 0, ReadNumber(color, "a") ?? 1];
}

/// <summary>FrameXML is usually in a default namespace, so elements are matched by local name.</summary>
internal static class XmlLocalNames
{
    public static XElement? Child(this XElement element, string name) =>
        element.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    public static IEnumerable<XElement> Children(this XElement element, string name) =>
        element.Elements().Where(e => e.Name.LocalName == name);
}
