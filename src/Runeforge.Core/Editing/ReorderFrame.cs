using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>How a frame moves among its siblings; the last sibling is drawn in front.</summary>
public enum ReorderMode
{
    Forward,
    Backward,
    ToFront,
    ToBack,
}

/// <summary>Changes a frame's draw order among the frames that share its parent.</summary>
public sealed record ReorderFrame(string Name, ReorderMode Mode) : ProjectCommand
{
    public override string Description => $"Reorder {Name}";

    public override Project Apply(Project project)
    {
        var frame = CommandGuards.Editable(project, Name);
        var list = project.Frames.ToList();
        var slots = Enumerable.Range(0, list.Count).Where(i => list[i].Parent == frame.Parent).ToList();
        var position = slots.FindIndex(i => list[i].Name == Name);

        switch (Mode)
        {
            case ReorderMode.Forward:
            case ReorderMode.ToFront:
                if (position == slots.Count - 1)
                    throw new CommandRejectedException($"'{Name}' is already at the front.");
                break;
            default:
                if (position == 0)
                    throw new CommandRejectedException($"'{Name}' is already at the back.");
                break;
        }

        switch (Mode)
        {
            case ReorderMode.Forward:
                (list[slots[position]], list[slots[position + 1]]) = (list[slots[position + 1]], list[slots[position]]);
                break;
            case ReorderMode.Backward:
                (list[slots[position]], list[slots[position - 1]]) = (list[slots[position - 1]], list[slots[position]]);
                break;
            case ReorderMode.ToFront:
                list.RemoveAt(slots[position]);
                list.Insert(slots[^1], frame);
                break;
            default:
                list.RemoveAt(slots[position]);
                list.Insert(slots[0], frame);
                break;
        }

        return project with { Frames = list };
    }
}
