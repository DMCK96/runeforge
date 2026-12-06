namespace Runeforge.Core.Models;

/// <summary>Addon identity the exporters use for the .toc file and the Lua namespace.</summary>
public sealed record AddonMetadata
{
    public string Title { get; init; } = string.Empty;

    public string Version { get; init; } = "1.0.0";

    public string? Author { get; init; }

    /// <summary>The client interface number written to the .toc; 30300 is WoW 3.3.5a.</summary>
    public int Interface { get; init; } = 30300;

    /// <summary>The Lua global table the generated addon keeps its frames in.</summary>
    public string Namespace { get; init; } = string.Empty;
}
