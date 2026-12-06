using Runeforge.Core.Models;

namespace Runeforge.Desktop.Rendering;

/// <summary>A run of visible text drawn in one colour: <see cref="Color"/> is null for the font's own colour.</summary>
public sealed record WowTextRun(int Start, int Length, ColorRgba? Color);

/// <summary>
/// The client's inline text markup: <c>|cAARRGGBB</c> starts a colour, <c>|r</c> ends it, <c>|T...|t</c> embeds a texture
/// and <c>||</c> is a literal bar. The client draws the codes as colour, never as characters, so the preview strips them
/// and colours the runs they cover.
/// </summary>
public static class WowTextMarkup
{
    public static (string Text, IReadOnlyList<WowTextRun> Runs) Parse(string source)
    {
        var text = new System.Text.StringBuilder(source.Length);
        var runs = new List<WowTextRun>();
        ColorRgba? current = null;
        var runStart = 0;

        void Close()
        {
            if (text.Length > runStart)
                runs.Add(new WowTextRun(runStart, text.Length - runStart, current));
            runStart = text.Length;
        }

        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] != '|' || i + 1 >= source.Length)
            {
                text.Append(source[i]);
                continue;
            }

            var code = source[i + 1];
            if (code == '|')
            {
                text.Append('|');
                i++;
            }
            else if ((code == 'c' || code == 'C') && i + 9 < source.Length && IsHex(source.AsSpan(i + 2, 8)))
            {
                Close();
                current = ParseColor(source.AsSpan(i + 2, 8));
                i += 9;
            }
            else if (code == 'r' || code == 'R')
            {
                Close();
                current = null;
                i++;
            }
            else if (code == 'T' && source.IndexOf("|t", i + 2, StringComparison.Ordinal) is var end and >= 0)
            {
                i = end + 1;
            }
            else
            {
                text.Append(source[i]);
            }
        }

        Close();
        return (text.ToString(), runs);
    }

    private static bool IsHex(ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (!Uri.IsHexDigit(c))
                return false;
        }

        return true;
    }

    private static ColorRgba ParseColor(ReadOnlySpan<char> hex)
    {
        var value = Convert.ToUInt32(hex.ToString(), 16);
        double Channel(int shift) => ((value >> shift) & 0xFF) / 255.0;
        return new ColorRgba(Channel(16), Channel(8), Channel(0), Channel(24));
    }
}
