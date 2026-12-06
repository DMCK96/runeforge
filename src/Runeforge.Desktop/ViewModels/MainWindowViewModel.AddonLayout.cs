using Runeforge.Core.Editing;
using Runeforge.Core.Export;
using Runeforge.Core.Models;

namespace Runeforge.Desktop.ViewModels;

/// <summary>Editing an addon layout: frames a template made stay locked, templates are made from runtime frames, and bindings are listed.</summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>Loads a simulated addon. Frames its templates made are locked: the client recreates them from the template.</summary>
    public void LoadAddonSimulation(Project project, string status)
    {
        Load(WithTemplateFramesLocked(project), null, status);
        OnPropertyChanged(nameof(BindingsText));
        OnPropertyChanged(nameof(BindingProblems));
    }

    /// <summary>Makes <paramref name="templateName"/> from <paramref name="source"/> and drops <paramref name="copies"/>; false, with the reason in the status, when refused.</summary>
    public bool MakeTemplate(string source, string templateName, IReadOnlyList<string> copies)
    {
        Project next;
        try
        {
            next = WithTemplateFramesLocked(new MakeTemplate(source, templateName, copies).Apply(Project));
        }
        catch (CommandRejectedException ex)
        {
            Status = ex.Message;
            return false;
        }

        var status = $"Made template {templateName} from {source}.";
        SetProject(next, status);
        IsDirty = true;
        RefreshGroups(next);
        RelaidOut(next, source, status);
        return true;
    }

    /// <summary>Sets the selected frame's parentKey (empty clears it); false, with the reason in the status, when refused or nothing is selected.</summary>
    public bool SetParentKey(string key)
    {
        if (SelectedName is not { } name)
        {
            Status = "Select a frame to set its parentKey.";
            return false;
        }

        Project next;
        try
        {
            next = new SetParentKey(name, key.Trim()).Apply(Project);
        }
        catch (CommandRejectedException ex)
        {
            Status = ex.Message;
            return false;
        }

        var status = string.IsNullOrWhiteSpace(key) ? $"Cleared the parentKey of {name}." : $"{name} is now reached as parent.{key.Trim()}.";
        SetProject(next, status);
        IsDirty = true;
        RelaidOut(next, name, status);
        OnPropertyChanged(nameof(BindingProblems));
        return true;
    }

    /// <summary>The bindings, one path per line; setting it records the edit and revalidates.</summary>
    public string BindingsText
    {
        get => string.Join('\n', Project.Editor.Bindings);
        set
        {
            var paths = (value ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (paths.SequenceEqual(Project.Editor.Bindings))
                return;

            UpdateEditor(Project.Editor with { Bindings = paths }, $"Bindings: {paths.Length} path(s).");
            OnPropertyChanged();
            OnPropertyChanged(nameof(BindingProblems));
        }
    }

    /// <summary>One line per binding the layout no longer has.</summary>
    public string BindingProblems => string.Join('\n', BindingValidator.Validate(Project).Select(d => d.Message));

    private static Project WithTemplateFramesLocked(Project project)
    {
        var locked = project.Frames.Where(f => f.FromTemplate).Select(f => f.Name);
        return project with
        {
            Editor = project.Editor with { LockedElements = [.. project.Editor.LockedElements.Union(locked, StringComparer.Ordinal)] },
        };
    }
}
