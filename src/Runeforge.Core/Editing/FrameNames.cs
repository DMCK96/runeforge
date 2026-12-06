using System.Text.RegularExpressions;
using Runeforge.Core.Models;

namespace Runeforge.Core.Editing;

/// <summary>Naming rules for frames created or renamed through commands.</summary>
public static partial class FrameNames
{
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();

    /// <summary>True for a non-null identifier of letters, digits and underscores that does not start with a digit.</summary>
    public static bool IsValid(string? name) => name is not null && IdentifierPattern().IsMatch(name);

    private static readonly HashSet<string> LuaKeywords = new(StringComparer.Ordinal)
    {
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "if", "in", "local", "nil", "not",
        "or", "repeat", "return", "then", "true", "until", "while",
    };

    /// <summary>A valid identifier that is not a Lua keyword, so it can be written as <c>NS.Hooks.Name</c>.</summary>
    public static bool IsValidHook(string? name) => IsValid(name) && !LuaKeywords.Contains(name!);

    /// <summary>The base name when free, otherwise the base name followed by the first unused counter from 2.</summary>
    public static string Unique(Project project, string baseName)
    {
        if (!project.Contains(baseName))
            return baseName;
        for (var counter = 2; ; counter++)
        {
            var candidate = baseName + counter;
            if (!project.Contains(candidate))
                return candidate;
        }
    }
}
