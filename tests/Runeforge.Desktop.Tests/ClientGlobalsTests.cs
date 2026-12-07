using Runeforge.Desktop.Assets;
using Xunit;

namespace Runeforge.Desktop.Tests;

/// <summary>The names the client's own UI files define, so an export can refuse to reuse one.</summary>
public sealed class ClientGlobalsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"runeforge-globals-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private void Write(string relative, string text)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void NamesFromTheBaseUiAreReturnedAndParentRelativeAndAddonNamesAreNot()
    {
        Write("Interface/FrameXML/Templates.xml", """
            <Ui><Button name="GameMenuButtonTemplate" virtual="true"><Frames><Button name="$parentInner"/></Frames></Button>
              <Font name="GameFontNormal"/></Ui>
            """);
        Write("Interface/SharedXML/Shared.xml", """<Ui><Frame name="SharedPanelFrame"/></Ui>""");
        Write("Interface/AddOns/CoAItemProbe/Window.xml", """<Ui><Frame name="CoAEnchantingFrame"/></Ui>""");

        var names = ClientGlobals.Scan(_root);

        Assert.Contains("GameMenuButtonTemplate", names);
        Assert.Contains("GameFontNormal", names);
        Assert.Contains("SharedPanelFrame", names);
        Assert.DoesNotContain("$parentInner", names);
        Assert.DoesNotContain("CoAEnchantingFrame", names);
    }
}
