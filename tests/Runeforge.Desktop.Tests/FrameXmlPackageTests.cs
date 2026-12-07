using Runeforge.Core.Export;
using Runeforge.Core.Models;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>Writing a FrameXML layout with its owner art as BLP and the toc line to add.</summary>
public sealed class FrameXmlPackageTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("runeforge-fxml-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static Project Window(string? art) => new()
    {
        Name = "Win",
        Frames =
        [
            new FrameDef { Name = "CoAEnchantingFrame", Width = 600, Height = 450 },
            new FrameDef { Name = "CoAEnchantingFrame.Crest", Parent = "CoAEnchantingFrame", ParentKey = "Crest", Kind = FrameKind.TEXTURE, Width = 64, Height = 64 },
        ],
        Editor = art is null ? new EditorMetadata() : new EditorMetadata { DesignObjects = [new DesignObjectMetadata { FrameName = "CoAEnchantingFrame.Crest", DesignAsset = art }] },
    };

    [Fact]
    public void WritesTheXmlTheArtAsBlpAndTheTocLine()
    {
        var projectFolder = Path.Combine(_root, "project");
        Directory.CreateDirectory(Path.Combine(projectFolder, "art"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestAssets", "crest.png"), Path.Combine(projectFolder, "art", "crest.png"));
        var output = Path.Combine(_root, "out");

        var diagnostics = FrameXmlPackage.Write(Window("art/crest.png"), projectFolder, output, "CoAItemProbe", "CoAEnchantingWindow.xml");

        Assert.DoesNotContain(diagnostics, d => d.Severity == ExportSeverity.Error);
        Assert.Contains("CoAEnchantingFrame", File.ReadAllText(Path.Combine(output, "CoAEnchantingWindow.xml")));
        Assert.Equal("BLP2", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(output, "Art", "crest.blp")), 0, 4));
        Assert.Equal("CoAEnchantingWindow.xml", File.ReadAllText(Path.Combine(output, "toc-lines.txt")).Trim());
    }

    [Fact]
    public void MissingArtIsAnErrorAndNothingIsWritten()
    {
        var output = Path.Combine(_root, "out2");

        var diagnostics = FrameXmlPackage.Write(Window("art/none.png"), _root, output, "CoAItemProbe", "W.xml");

        Assert.Contains(diagnostics, d => d.Code == "art-missing");
        Assert.False(File.Exists(Path.Combine(output, "W.xml")));
    }

    [Fact]
    public void ANameTheClientAlreadyDefinesStopsTheExportAndNothingIsWritten()
    {
        var output = Path.Combine(_root, "out3");

        var diagnostics = FrameXmlPackage.Write(Window(null), _root, output, "CoAItemProbe", "W.xml", name => name == "CoAEnchantingFrame");

        Assert.Contains(diagnostics, d => d.Code == "name-taken" && d.Severity == ExportSeverity.Error);
        Assert.False(File.Exists(Path.Combine(output, "W.xml")));
    }

    private static string Repository()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, "Runeforge.slnx")))
                return at.FullName;
        }

        throw new DirectoryNotFoundException("The repository root was not found above the test output.");
    }

    [Fact]
    public void TheEnchantingSeedExportsAndReadsBackWithItsFramesAndTexts()
    {
        var seedFolder = Path.Combine(Repository(), "examples", "coa-enchanting");
        var parsed = Runeforge.Core.Serialization.ProjectCodec.Parse(File.ReadAllText(Path.Combine(seedFolder, "CoAEnchantingWindow.runeforge.json")));
        Assert.True(parsed.Ok, parsed.ErrorText);
        var output = Path.Combine(_root, "seed");

        var diagnostics = FrameXmlPackage.Write(parsed.Project!, seedFolder, output, "CoAItemProbe", "CoAEnchantingWindow.xml");

        Assert.DoesNotContain(diagnostics, d => d.Severity == ExportSeverity.Error);
        var xml = File.ReadAllText(Path.Combine(output, "CoAEnchantingWindow.xml"));
        Assert.DoesNotContain("#", xml);
        var imported = Runeforge.Core.Import.FrameXmlImporter.Import(xml, "CoAEnchantingWindow.xml",
            new Runeforge.Core.Import.FrameXmlImportOptions { KeepTemplates = true });
        Assert.DoesNotContain(imported.Diagnostics, d => d.Severity == Runeforge.Core.Import.FrameXmlSeverity.Error);
        var window = imported.Project!.Find("CoAEnchantingFrame");
        Assert.Equal("ButtonFrameTemplate", window!.Inherits);
        var texts = imported.Project.Frames.Select(f => f.Visual?.Text?.Text).OfType<string>().ToArray();
        Assert.Contains("Workbench", texts);
        Assert.Contains("Aether Dust", texts);
    }
}
