using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>The frames and templates the controllers look up must exist before a layout is exported.</summary>
public class BindingValidatorTests
{
    private static Project With(string[] bindings, params FrameDef[] frames) =>
        new() { Name = "p", Frames = frames, Editor = new EditorMetadata { Bindings = bindings } };

    [Fact]
    public void PathsResolveThroughNamesThenParentKeys()
    {
        var project = With(["Win.Workbench.List", "RowTemplate.Icon"],
            new FrameDef { Name = "Win" },
            new FrameDef { Name = "Win.Workbench", Parent = "Win", ParentKey = "Workbench" },
            new FrameDef { Name = "Win.Workbench.List", Parent = "Win.Workbench", ParentKey = "List" },
            new FrameDef { Name = "RowTemplate", Virtual = true },
            new FrameDef { Name = "RowTemplate.Icon", Parent = "RowTemplate", ParentKey = "Icon", Kind = FrameKind.TEXTURE });

        Assert.Empty(BindingValidator.Validate(project));
    }

    [Fact]
    public void AMissingPathIsAnErrorNamingThePath()
    {
        var project = With(["Win.Ledger"], new FrameDef { Name = "Win" });

        var diagnostic = Assert.Single(BindingValidator.Validate(project));
        Assert.Equal(ExportSeverity.Error, diagnostic.Severity);
        Assert.Equal("binding-missing", diagnostic.Code);
        Assert.Contains("Win.Ledger", diagnostic.Message);
    }

    [Fact]
    public void BindingsFollowParentKeysOnly()
    {
        var project = With(["Win.Panel.Button"],
            new FrameDef { Name = "Win" },
            new FrameDef { Name = "Win.Panel", Parent = "Win" },
            new FrameDef { Name = "Win.Panel.Button", Parent = "Win.Panel", ParentKey = "Button" });

        Assert.Single(BindingValidator.Validate(project));
    }

    [Fact]
    public void BindingsRoundTripThroughTheCodec()
    {
        var project = With(["A.B"], new FrameDef { Name = "A" });

        var parsed = Runeforge.Core.Serialization.ProjectCodec.Parse(Runeforge.Core.Serialization.ProjectCodec.Serialize(project));

        Assert.Equal(["A.B"], parsed.Project!.Editor.Bindings);
        Assert.Equal(project, parsed.Project);
    }
}
