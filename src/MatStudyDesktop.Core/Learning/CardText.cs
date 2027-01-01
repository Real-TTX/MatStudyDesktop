// Copied from MatStudy/src/MatStudy.Domain/Cards/CardText.cs, only the namespace is another one: change it there first.
namespace MatStudyDesktop.Core.Learning;

/// <summary>What a pasted text holds; <paramref name="BadLines"/>: the numbers (from 1) of the lines that are no card.</summary>
public sealed record CardLines(IReadOnlyList<(string Front, string Back)> Cards, IReadOnlyList<int> BadLines);

/// <summary>
/// Cards from a text, one a line. Between front and back stands a tab (a table), a semicolon, or an equals sign or a dash with blanks around it. A tab always counts;
/// of the others the first in the line, so the back may hold more of them.
/// </summary>
public static class CardText
{
    private static readonly string[] Separators = [";", " = ", " – ", " - "];

    /// <param name="maxFront">A longer front (or back) is no card.</param>
    public static CardLines Read(string? text, int maxFront = int.MaxValue, int maxBack = int.MaxValue)
    {
        var cards = new List<(string, string)>();
        var bad = new List<int>();
        var lines = (text ?? string.Empty).ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            if (Split(lines[i]) is { } card && card.Front.Length <= maxFront && card.Back.Length <= maxBack)
            {
                cards.Add(card);
            }
            else
            {
                bad.Add(i + 1);
            }
        }

        return new CardLines(cards, bad);
    }

    private static (string Front, string Back)? Split(string line)
    {
        var (at, length) = line.IndexOf('\t') is >= 0 and var tab
            ? (tab, 1)
            : Separators.Select(s => (At: line.IndexOf(s, StringComparison.Ordinal), s.Length)).Where(s => s.At >= 0).DefaultIfEmpty((At: -1, Length: 0)).MinBy(s => s.At);
        if (at < 0)
        {
            return null;
        }

        var (front, back) = (line[..at].Trim(), line[(at + length)..].Trim());
        return front.Length == 0 || back.Length == 0 ? null : (front, back);
    }
}
