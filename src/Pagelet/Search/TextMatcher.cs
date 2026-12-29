using Pagelet.Selection;

namespace Pagelet.Search;

// Finds text as a reader sees it: line breaks count as spaces, and a word split by a hyphen at the end of a line is whole.
internal static class TextMatcher
{
    public static List<TextSpan> Find(string letters, string query, bool matchCase)
    {
        var matches = new List<TextSpan>();
        if (string.IsNullOrWhiteSpace(query))
        {
            return matches;
        }

        query = string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var starts = Variants(query[0], matchCase);
        var i = 0;
        while (true)
        {
            var found = letters.AsSpan(i).IndexOfAny(starts);
            if (found < 0)
            {
                return matches;
            }

            i += found;
            if (EndOfMatch(letters, i, query, matchCase) is { } end)
            {
                matches.Add(new TextSpan(i, end));
                i = end;
            }
            else
            {
                i++;
            }
        }
    }

    private static int? EndOfMatch(string letters, int start, string query, bool matchCase)
    {
        var at = start;
        foreach (var wanted in query)
        {
            if (wanted == ' ')
            {
                var before = at;
                while (at < letters.Length && char.IsWhiteSpace(letters[at]))
                {
                    at++;
                }

                if (at == before)
                {
                    return null;
                }

                continue;
            }

            at = SkipLineEnd(letters, at, wanted);
            if (at >= letters.Length || Fold(letters[at], matchCase) != Fold(wanted, matchCase))
            {
                return null;
            }

            at++;
        }

        return at;
    }

    private static int SkipLineEnd(string letters, int at, char wanted)
    {
        if (at + 1 < letters.Length && PageText.IsLineEnd(letters[at + 1]) && letters[at] != wanted && PageText.SplitsWord(letters, at + 1))
        {
            return at + 2;
        }

        return at < letters.Length && PageText.IsLineEnd(letters[at]) && PageText.WrapsWithoutSpace(letters, at) ? at + 1 : at;
    }

    private static string Variants(char letter, bool matchCase) => Fold(letter, matchCase) switch
    {
        '\'' => "'\u2018\u2019",
        '"' => "\"\u201C\u201D",
        var folded => matchCase ? $"{letter}" : $"{folded}{char.ToLowerInvariant(letter)}",
    };

    // Documents are set with curly quotes; keyboards have straight ones.
    private static char Fold(char letter, bool matchCase) => letter switch
    {
        '\u2018' or '\u2019' => '\'',
        '\u201C' or '\u201D' => '"',
        _ => matchCase ? letter : char.ToUpperInvariant(letter),
    };
}