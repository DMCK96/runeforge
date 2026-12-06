using System.Xml.Linq;

namespace Runeforge.Core.Import;

/// <summary>
/// Applies FrameXML templates (<c>virtual="true"</c> elements) to the elements that inherit them, so an instance
/// carries the template's size, anchors, attributes, layers and child frames. The document is edited in place and the
/// template definitions are removed, because they are definitions, not frames.
/// </summary>
public static class TemplateExpander
{
    private const string Marker = "rf-expanded";
    private const int MaxDepth = 16;

    private static readonly HashSet<string> Containers = new(StringComparer.Ordinal) { "Layers", "Frames" };

    private static readonly Dictionary<string, Func<XElement, string>> KeyedBlocks = new(StringComparer.Ordinal)
    {
        ["Attributes"] = e => e.Attribute("name")?.Value ?? string.Empty,
        ["KeyValues"] = e => e.Attribute("key")?.Value ?? string.Empty,
        ["Scripts"] = e => e.Name.LocalName,
    };

    /// <summary>The attribute <see cref="Expand(XElement, Func{string, XElement?}?, bool)"/> puts on elements copied from a template body.</summary>
    public const string InheritedAttribute = "runeforgeTemplate";

    public static void Expand(XElement root, Func<string, XElement?>? external) => Expand(root, external, markInherited: false);

    /// <summary>
    /// Expands templates as <see cref="Expand(XElement, Func{string, XElement?}?)"/> does; with
    /// <paramref name="markInherited"/>, every element copied from a template body carries
    /// <see cref="InheritedAttribute"/> naming the template, so a reader can tell what the client recreates from it.
    /// </summary>
    public static void Expand(XElement root, Func<string, XElement?>? external, bool markInherited)
    {
        var local = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var element in root.Descendants().Where(IsVirtual))
        {
            if (element.Attribute("name")?.Value is { Length: > 0 } name)
                local[name] = element;
        }

        XElement? Resolve(string name) => local.TryGetValue(name, out var found) ? found : external?.Invoke(name);

        foreach (var element in root.Descendants().Where(e => e.Attribute("inherits") is not null && !IsVirtual(e)).ToList())
            ExpandElement(element, Resolve, [], 0, markInherited);

        foreach (var definition in root.Descendants().Where(IsVirtual).ToList())
            definition.Remove();
        foreach (var element in root.DescendantsAndSelf().Where(e => e.Attribute(Marker) is not null))
            element.Attribute(Marker)!.Remove();
    }

    private static bool IsVirtual(XElement element) =>
        string.Equals(element.Attribute("virtual")?.Value, "true", StringComparison.OrdinalIgnoreCase);

    private static void ExpandElement(XElement element, Func<string, XElement?> resolve, HashSet<string> stack, int depth, bool markInherited)
    {
        if (element.Attribute(Marker) is not null || depth > MaxDepth)
            return;
        element.SetAttributeValue(Marker, "1");

        if (element.Attribute("inherits")?.Value is { Length: > 0 } inherits)
        {
            // Later names take precedence, so they fill the element first; earlier ones only fill what is still missing.
            var names = inherits.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var name in names.Reverse())
            {
                if (stack.Contains(name) || resolve(name) is not { } template)
                    continue;

                var copy = new XElement(template);
                copy.Attribute("virtual")?.Remove();
                ExpandElement(copy, resolve, [.. stack, name], depth + 1, markInherited);
                if (markInherited)
                {
                    foreach (var inherited in copy.Descendants().Where(e => e.Attribute(InheritedAttribute) is null))
                        inherited.SetAttributeValue(InheritedAttribute, name);
                }

                Merge(element, copy);
            }
        }

        foreach (var child in element.Descendants().Where(e => e.Attribute("inherits") is not null).ToList())
            ExpandElement(child, resolve, stack, depth + 1, markInherited);
    }

    private static void Merge(XElement element, XElement template)
    {
        foreach (var attribute in template.Attributes())
        {
            var name = attribute.Name.LocalName;
            if (name is "name" or "virtual" or "inherits" or Marker or InheritedAttribute || element.Attribute(attribute.Name) is not null)
                continue;
            element.SetAttributeValue(attribute.Name, attribute.Value);
        }

        foreach (var child in template.Elements().Reverse())
        {
            var local = child.Name.LocalName;
            var existing = element.Elements().FirstOrDefault(e => e.Name.LocalName == local);
            if (existing is null)
            {
                element.AddFirst(new XElement(child));
            }
            else if (Containers.Contains(local))
            {
                existing.AddFirst(child.Elements().Select(e => new XElement(e)));
            }
            else if (KeyedBlocks.TryGetValue(local, out var keyOf))
            {
                // Attributes, key values and script handlers combine entry by entry; an entry the instance declares wins.
                var declared = existing.Elements().Select(keyOf).ToHashSet(StringComparer.Ordinal);
                existing.AddFirst(child.Elements().Where(e => !declared.Contains(keyOf(e))).Select(e => new XElement(e)));
            }
        }
    }
}
