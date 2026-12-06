using Runeforge.Core.Editing;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Core.Tests;

/// <summary>Turning one runtime row into a virtual template and dropping the other copies.</summary>
public class MakeTemplateTests
{
    private static Project Rows() => new()
    {
        Name = "p",
        Frames =
        [
            new FrameDef { Name = "List" },
            new FrameDef { Name = "Row1", Parent = "List", Width = 200, Height = 30, OffsetY = 0 },
            new FrameDef { Name = "Row1Icon", Parent = "Row1", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24 },
            new FrameDef { Name = "Row2", Parent = "List", Width = 200, Height = 30, OffsetY = -30 },
            new FrameDef { Name = "Row2Icon", Parent = "Row2", ParentKey = "Icon", Kind = FrameKind.TEXTURE, Width = 24, Height = 24 },
        ],
    };

    [Fact]
    public void TheSubtreeBecomesAVirtualTemplateAndTheSourceAnInstance()
    {
        var result = new MakeTemplate("Row1", "CoARowTemplate", ["Row2"]).Apply(Rows());

        var template = result.Find("CoARowTemplate")!;
        Assert.True(template.Virtual);
        Assert.Null(template.Parent);
        Assert.Equal(200, template.Width);
        Assert.Contains(result.Frames, f => f.Parent == "CoARowTemplate" && f.ParentKey == "Icon" && f.Width == 24);

        var instance = result.Find("Row1")!;
        Assert.Equal("CoARowTemplate", instance.Inherits);
        Assert.True(result.Find("Row1Icon")!.FromTemplate);
        Assert.False(result.Contains("Row2"));
        Assert.False(result.Contains("Row2Icon"));
    }

    [Fact]
    public void ANameInUseOrAMissingSourceIsRejected()
    {
        Assert.Throws<CommandRejectedException>(() => new MakeTemplate("Row1", "Row2", []).Apply(Rows()));
        Assert.Throws<CommandRejectedException>(() => new MakeTemplate("Nope", "T", []).Apply(Rows()));
    }

    [Fact]
    public void ItIsOneUndoStep()
    {
        var document = new Document(Rows());

        document.Execute(new MakeTemplate("Row1", "CoARowTemplate", ["Row2"]));
        Assert.True(document.Undo());

        Assert.Equal(Rows(), document.Project);
    }
}
