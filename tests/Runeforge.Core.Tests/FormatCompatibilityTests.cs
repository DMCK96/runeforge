using Runeforge.Core.Models;
using Runeforge.Core.Serialization;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>The Runeforge project format reads every v1 file the upstream editor wrote and adds only optional keys.</summary>
public class FormatCompatibilityTests
{
    private static string UpstreamExample()
    {
        var assembly = typeof(FormatCompatibilityTests).Assembly;
        using var stream = assembly.GetManifestResourceStream("Runeforge.Core.Tests.fixtures.native-hunts.fforge.json")
            ?? throw new InvalidOperationException("The embedded upstream example is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void TheFormatIdAndExtensionsAreTheRuneforgeOnes()
    {
        Assert.Equal("runeforge-project", Project.FormatId);
        Assert.Equal(1, Project.FormatVersion);
        Assert.Equal(".runeforge.json", ProjectCodec.FileExtension);
        Assert.Equal(".fforge.json", ProjectCodec.LegacyFileExtension);
        Assert.Equal("frameforge-project", ProjectCodec.LegacyFormatId);
    }

    [Fact]
    public void BothExtensionsAreProjectPathsAndXmlIsNot()
    {
        Assert.True(ProjectCodec.IsProjectPath("a.runeforge.json"));
        Assert.True(ProjectCodec.IsProjectPath("a.fforge.json"));
        Assert.False(ProjectCodec.IsProjectPath("a.xml"));
        Assert.True(ProjectCodec.CanSaveTo("a.runeforge.json"));
        Assert.True(ProjectCodec.CanSaveTo("a.fforge.json"));
        Assert.False(ProjectCodec.CanSaveTo("a.xml"));
    }

    [Fact]
    public void AnUpstreamFileWithTheOldFormatIdStillLoads()
    {
        var text = UpstreamExample();
        Assert.Contains("frameforge-project", text);

        var result = ProjectCodec.Parse(text);

        Assert.True(result.Ok, result.ErrorText);
    }

    [Fact]
    public void SavingWritesTheNewFormatIdAndTheResultLoadsAgainUnchanged()
    {
        var original = ProjectCodec.Parse(UpstreamExample()).Project!;

        var saved = ProjectCodec.Serialize(original);
        var reloaded = ProjectCodec.Parse(saved);

        Assert.Contains("\"runeforge-project\"", saved);
        Assert.DoesNotContain("frameforge-project", saved);
        Assert.True(reloaded.Ok, reloaded.ErrorText);
        Assert.Equal(original, reloaded.Project);
        Assert.Equal(saved, ProjectCodec.Serialize(reloaded.Project!));
    }

    [Fact]
    public void AnUnknownFormatIdIsRefused()
    {
        var text = UpstreamExample().Replace("frameforge-project", "something-else");

        Assert.False(ProjectCodec.Parse(text).Ok);
    }

    [Fact]
    public void UnknownKeysAreStillIgnored()
    {
        var text = ProjectCodec.Serialize(new Project { Name = "t", Frames = [new FrameDef { Name = "A" }] })
            .Replace("\"frames\"", "\"futureThing\": {\"x\": 1}, \"frames\"");

        Assert.True(ProjectCodec.Parse(text).Ok);
    }

    [Fact]
    public void HookAndAddonRoundTripAndAreOmittedWhenAbsent()
    {
        var plain = new Project { Name = "t", Frames = [new FrameDef { Name = "A" }] };
        Assert.DoesNotContain("\"hook\"", ProjectCodec.Serialize(plain));
        Assert.DoesNotContain("\"addon\"", ProjectCodec.Serialize(plain));

        var rich = plain with
        {
            Frames = [new FrameDef { Name = "A", Hook = "Extract" }],
            Addon = new AddonMetadata { Title = "Demo", Version = "2.0.1", Author = "Me", Interface = 30300, Namespace = "Demo" },
        };

        var text = ProjectCodec.Serialize(rich);
        var back = ProjectCodec.Parse(text);

        Assert.Contains("\"hook\"", text);
        Assert.Contains("\"addon\"", text);
        Assert.True(back.Ok, back.ErrorText);
        Assert.Equal("Extract", back.Project!.Find("A")!.Hook);
        Assert.Equal(rich.Addon, back.Project.Addon);
    }

    [Fact]
    public void DeepCopyAndEqualityIncludeHookAndAddon()
    {
        var project = new Project
        {
            Name = "t",
            Frames = [new FrameDef { Name = "A", Hook = "X" }],
            Addon = new AddonMetadata { Title = "Demo", Namespace = "Demo" },
        };

        var copy = project.DeepCopy();

        Assert.Equal(project, copy);
        Assert.Equal("X", copy.Find("A")!.Hook);
        Assert.Equal("Demo", copy.Addon!.Title);
        Assert.NotEqual(project, project with { Addon = null });
        Assert.NotEqual(project, project with { Frames = [new FrameDef { Name = "A", Hook = "Y" }] });
    }
}
