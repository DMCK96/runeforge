using System.Text.RegularExpressions;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>The view model changes the project in exactly one place, so no edit can bypass the undo history.</summary>
public sealed class ProjectFunnelAuditTests
{
    private const string Funnel = "SetProject";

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

    [Fact]
    public void OnlyTheFunnelAssignsTheProject()
    {
        var source = ViewModelSource();
        var funnelStart = source.IndexOf($"private void {Funnel}(", StringComparison.Ordinal);
        Assert.True(funnelStart >= 0, "The funnel method was not found.");
        var open = source.IndexOf('{', funnelStart);
        var depth = 0;
        var funnelEnd = open;
        for (; funnelEnd < source.Length; funnelEnd++)
        {
            if (source[funnelEnd] == '{')
                depth++;
            else if (source[funnelEnd] == '}' && --depth == 0)
                break;
        }

        var assignment = new Regex(@"^\s*_?[Pp]roject\s*=(?!=)", RegexOptions.Multiline);
        var offenders = assignment.Matches(source)
            .Where(match => match.Index < open || match.Index > funnelEnd)
            .Select(match => source[..match.Index].Count(c => c == '\n') + 1)
            .ToList();

        Assert.True(offenders.Count == 0, "Project is assigned outside the funnel at lines: " + string.Join(", ", offenders));
    }

    [Fact]
    public void TheProjectPropertyHasAPrivateSetter()
    {
        Assert.Matches(@"public\s+Project\s+Project\s*\{\s*get\s*=>\s*_project;\s*private\s+set", ViewModelSource());
    }
}
