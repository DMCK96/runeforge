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
