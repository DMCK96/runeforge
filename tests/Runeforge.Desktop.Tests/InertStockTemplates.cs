using Runeforge.Core.Models;
using Runeforge.Desktop.Assets;
using Runeforge.Desktop.Templates;

namespace Runeforge.Desktop.Tests;

/// <summary>A stock-template resolver that resolves nothing, so tests never touch a WoW client.</summary>
internal sealed class InertStockTemplates : IStockTemplateResolver
{
    public int Generation => 1;
    public IReadOnlyList<StockDefinitionDiagnostic> Diagnostics => [];
    public IReadOnlyList<AssetMaterializationResult> MaterializeRequired(WowClientValidation client) => [];
    public void Reload() { }
    public Project ApplyEffectiveGeometry(Project declaredProject) => declaredProject;
    public StockFontStyle? ResolveFont(string? name) => null;
    public StockButtonStyle? ResolveButton(string? name) => null;
    public StockExternalFrameStyle? ResolveExternalFrame(string? name) => null;
    public IReadOnlyList<string> Describe(FrameDef frame) => [];
    public IReadOnlyList<string> ExpandedChildNames(string instanceName, StockButtonStyle style) => [];
    public double MeasureText(StockFontStyle style, string text) => text.Length * 6;
}
