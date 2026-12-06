using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>The product is Runeforge: the old name survives only where attribution requires it.</summary>
public class BrandingTests
{
    private static readonly string[] Allowed =
    [
        "LICENSE", "NOTICE.md", "README.md", "docs/UPSTREAM.md", "docs/BASELINE.md", "RELEASE_NOTES.md",
        "THIRD_PARTY_NOTICES.md",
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
            if (relative.StartsWith(".git/") || relative.StartsWith(".superpowers/") || relative.StartsWith("dist/") || relative.Contains("/bin/")
                || relative.Contains("/obj/") || relative.StartsWith("third_party/") || relative.StartsWith("assets/")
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
        Assert.Contains("Kevin Smith", licence);
    }
}
