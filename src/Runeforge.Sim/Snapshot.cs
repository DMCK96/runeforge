using Runeforge.Core.Geometry;
using Runeforge.Core.Models;

namespace Runeforge.Sim;

public sealed partial class SimWorld
{
    /// <summary>The project-internal name of a frame or region: its global name, or a stable generated one.</summary>
    internal string InternalName(SimObject item) => item.UniqueName;

    /// <summary>
    /// Converts the live frame tree into a Runeforge project, so the renderer, inspector and exporters work on what the
    /// panel's Lua built. UIParent is the screen, so it is not a frame of the project.
    /// </summary>
    public Project Snapshot() => Build(0, clip: false);

    /// <summary>
    /// Like <see cref="Snapshot()"/> but only for objects created at or after <paramref name="fromSerial"/> (the value of
    /// <c>Objects.Count</c> taken before loading a panel). Parents and anchor targets outside that set become the screen.
    /// </summary>
    public Project Snapshot(int fromSerial) => Build(fromSerial, clip: true);

    private Project Build(int fromSerial, bool clip)
    {
        var frames = new List<FrameDef>();
        var included = _objects.Where(o => o != UIParent && o.Serial >= fromSerial).ToHashSet();
        foreach (var item in _objects.Where(included.Contains))
        {
            var primary = item.Points.Count > 0 ? item.Points[0] : null;
            var scale = clip ? EffectiveScale(item) : 1.0;
            var extra = item.Points.Skip(1).Select(p => FrameAnchor.Create(
                Parse(p.Point), AnchorTarget(item, p, included), Parse(p.RelativePoint), p.X * scale, p.Y * scale)).ToArray();

            frames.Add(new FrameDef
            {
                Name = InternalName(item),
                Parent = item.Parent is null || !included.Contains(item.Parent) ? null : InternalName(item.Parent),
                Kind = KindOf(item.Kind),
                WidgetType = item.Tag is { } tag ? tag : WidgetTypeOf(item.Kind),
                Width = item.Width * scale,
                Height = item.Height * scale,
                Point = primary is null ? AnchorPoint.TOPLEFT : Parse(primary.Point),
                RelativeTo = primary is null ? null : AnchorTarget(item, primary, included),
                RelativePoint = primary is null ? AnchorPoint.TOPLEFT : Parse(primary.RelativePoint),
                OffsetX = (primary?.X ?? 0) * scale,
                OffsetY = (primary?.Y ?? 0) * scale,
                ExtraAnchors = extra,
                SetAllPoints = item.SetAllPoints,
                Visible = item.Shown,
                Anonymous = item.Name is null,
                Inherits = item.Inherits,
                Stratum = item.Strata is { } s && Enum.TryParse<Stratum>(s, out var parsed) ? parsed : null,
                Level = item.Level,
                Visual = VisualOf(item),
            });
        }

        var project = new Project { Name = "Simulation", Screen = Screen, Frames = frames };
        return clip ? HideClipped(project, included) : project;
    }

    /// <summary>
    /// A scroll frame clips its scroll child, so content scrolled out of view is not drawn by the client. The editor draws
    /// every frame, which would show the pages of a paged panel side by side; frames that lie wholly outside the scroll
    /// frame they sit in are marked hidden in the snapshot (the live simulation is untouched).
    /// </summary>
    private Project HideClipped(Project project, HashSet<SimObject> included)
    {
        var scrollFrames = included.Where(o => o.Kind == SimKind.ScrollFrame).ToArray();
        if (scrollFrames.Length == 0)
            return project;

        var layout = LayoutResolver.Resolve(project);
        var hidden = new HashSet<string>();
        foreach (var item in included)
        {
            for (var ancestor = item.Parent; ancestor is not null; ancestor = ancestor.Parent)
            {
                if (ancestor.Kind != SimKind.ScrollFrame)
                    continue;

                if (layout.Rects.TryGetValue(InternalName(ancestor), out var view) && view.Right > view.Left
                    && layout.Rects.TryGetValue(InternalName(item), out var rect)
                    && (rect.Right <= view.Left || rect.Left >= view.Right))
                {
                    hidden.Add(InternalName(item));
                }

                break;
            }
        }

        return hidden.Count == 0
            ? project
            : project with { Frames = [.. project.Frames.Select(f => hidden.Contains(f.Name) ? f with { Visible = false } : f)] };
    }

    /// <summary>
    /// The product of the scales from the frame up to the screen. The editor's layout has no scale, so the editor snapshot
    /// bakes it into sizes and offsets: a frame scaled by 2 is drawn twice as big and moves twice as far for the same offset.
    /// </summary>
    private static double EffectiveScale(SimObject item)
    {
        var scale = 1.0;
        for (var at = item; at is not null; at = at.Parent)
            scale *= at.Scale > 0 ? at.Scale : 1;
        return scale;
    }

    private string? AnchorTarget(SimObject item, SimPoint point, HashSet<SimObject>? included = null)
    {
        if (point.RelativeTo is null || (included is not null && point.RelativeTo != UIParent && !included.Contains(point.RelativeTo)))
            return null;
        if (point.RelativeTo == UIParent)
            return item.Parent == UIParent || item.Parent is null ? null : "UIParent";
        return InternalName(point.RelativeTo);
    }

    private static AnchorPoint Parse(string point) => Enum.Parse<AnchorPoint>(point, ignoreCase: true);

    private static FrameKind KindOf(SimKind kind) => kind switch
    {
        SimKind.Frame => FrameKind.FRAME,
        SimKind.Button or SimKind.CheckButton => FrameKind.BUTTON,
        SimKind.StatusBar => FrameKind.STATUSBAR,
        SimKind.Texture => FrameKind.TEXTURE,
        SimKind.FontString => FrameKind.FONTSTRING,
        _ => FrameKind.OTHER,
    };

    private static string? WidgetTypeOf(SimKind kind) => kind switch
    {
        SimKind.Frame or SimKind.Button or SimKind.StatusBar or SimKind.Texture or SimKind.FontString => null,
        _ => kind.ToString(),
    };

    private static FrameVisual? VisualOf(SimObject item)
    {
        TextureVisual? texture = null;
        TextVisual? text = null;
        StatusBarVisual? bar = null;

        if (item.Kind == SimKind.Texture && (item.Texture is not null || item.Color is not null))
        {
            var coords = item.TexCoords is { Length: 4 } c ? new TexCoords(c[0], c[1], c[2], c[3]) : TexCoords.Full;
            var color = item.Color is { Length: 4 } k ? new ColorRgba(k[0], k[1], k[2], k[3]) : (ColorRgba?)null;
            texture = new TextureVisual(item.Texture, coords, color, item.Alpha < 1 ? item.Alpha : null, null, item.BlendMode);
        }

        if (item.Kind == SimKind.FontString || (item.Kind is SimKind.Button or SimKind.CheckButton && item.ButtonFontString is null && (item.Text is not null || item.FontObject is not null)))
            text = new TextVisual(item.Text, item.JustifyH, item.JustifyV, item.Kind == SimKind.FontString ? item.FontObject : null);

        if (item.Kind == SimKind.StatusBar)
        {
            var color = item.Color is { Length: 4 } k ? new ColorRgba(k[0], k[1], k[2], k[3]) : (ColorRgba?)null;
            bar = new StatusBarVisual(item.Min, item.Max, item.Value, item.BarTexture, color);
        }

        var visual = new FrameVisual
        {
            Texture = texture,
            Text = text,
            StatusBar = bar,
            DrawLayer = item.IsRegion ? item.DrawLayer : null,
            Id = item.Id != 0 ? item.Id : null,
        };
        return visual.IsEmpty ? null : visual;
    }
}
