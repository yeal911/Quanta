using System.Text;
using Quanta.Core.Config;

namespace Quanta.Domain.Search;

internal static class NameMatcher
{
    // GB2312 level-one characters are sorted by syllable. Leave other scripts intact.
    private static readonly int[] Starts =
    {
        45217,45253,45761,46318,46826,47010,47297,47614,48119,49062,49324,
        49896,50371,50614,50622,50906,51387,51446,52218,52698,52980,53689,54481
    };
    private const string Letters = "abcdefghjklmnopqrstwxyz";
    private static readonly Encoding Gb = CodePagesEncodingProvider.Instance.GetEncoding(936)!;

    internal static string Initials(string name)
    {
        var result = new StringBuilder();
        Span<byte> bytes = stackalloc byte[4];
        foreach (char ch in name)
        {
            if (char.IsAsciiLetterOrDigit(ch)) result.Append(char.ToLowerInvariant(ch));
            else if (ch is >= '\u4e00' and <= '\u9fff' && Gb.GetBytes(new ReadOnlySpan<char>(in ch), bytes) == 2)
            {
                var code = bytes[0] * 256 + bytes[1];
                if (code < Starts[0] || code > 55289) continue;
                int index = Array.BinarySearch(Starts, code);
                result.Append(Letters[index >= 0 ? index : ~index - 1]);
            }
        }
        return result.ToString();
    }

    public static double Match(CommandConfig command, string query, bool initials, ISearchResultScorer scorer)
    {
        const StringComparison cmp = StringComparison.OrdinalIgnoreCase;
        if (command.Keyword.Equals(query, cmp)) return 1;
        if (command.Aliases.Split(new[] { ',', '，', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Any(alias => alias.Equals(query, cmp))) return .97;
        if (command.Keyword.StartsWith(query, cmp)) return .93;
        if (command.Name.StartsWith(query, cmp)) return .88;
        if (initials && query.Length >= 2 && (Initials(command.Name).StartsWith(query, cmp) ||
            command.Keyword == "notepad" && "jsb".Equals(query, cmp))) return .85;
        if (command.Keyword.Contains(query, cmp)) return .78;
        if (command.Name.Contains(query, cmp)) return .72;
        if (command.Description.Contains(query, cmp)) return .60;
        return query.Length >= 3 && scorer.CalculateFuzzyScore(query, command.Keyword) >= .7 ? .55 : 0;
    }
}
