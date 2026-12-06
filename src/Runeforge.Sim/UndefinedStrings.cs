using System.Text.RegularExpressions;

namespace Runeforge.Sim;

/// <summary>
/// Finds the global strings a panel's sources read that nothing defines. The client resolves names like
/// <c>LIVE_REALMS</c> from its string tables; when a client build lacks one, the simulator stands in the name itself so
/// the panel can still be laid out, and lists it so the real text can be supplied as mock data.
/// </summary>
public static partial class UndefinedStrings
{
    [GeneratedRegex(@"(?<![\w.:""'])([A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+)\b(?!\s*\()")]
    private static partial Regex Constant();

    [GeneratedRegex(@"(?:\bif|\bnot|\band|\bor|\belseif|\bwhile)\s+([A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+)\b")]
    private static partial Regex Condition();

    [GeneratedRegex(@"(?:^|[^\w.])([A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+)\s*=(?!=)", RegexOptions.Multiline)]
    private static partial Regex Assignment();

    [GeneratedRegex(@"--\[(=*)\[.*?\]\1\]|--[^\n]*|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'", RegexOptions.Singleline)]
    private static partial Regex CommentsAndStrings();

    /// <summary>
    /// The names, in order of first use, that look like global string constants (upper case with an underscore), are read
    /// by <paramref name="luaSources"/>, are not assigned there and are not defined according to <paramref name="isDefined"/>.
    /// A name tested in a condition (<c>if PTR_CLIENT then</c>) is a flag, not text, and is left undefined.
    /// </summary>
    public static IReadOnlyList<string> Find(IEnumerable<string> luaSources, Func<string, bool> isDefined)
    {
        var code = luaSources.Select(source => CommentsAndStrings().Replace(source, " ")).ToArray();
        var flags = code.SelectMany(c => Condition().Matches(c)).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var assigned = code.SelectMany(c => Assignment().Matches(c)).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var match in code.SelectMany(c => Constant().Matches(c)))
        {
            var name = match.Groups[1].Value;
            if (seen.Add(name) && !flags.Contains(name) && !assigned.Contains(name) && !isDefined(name))
                found.Add(name);
        }

        return found;
    }
}
