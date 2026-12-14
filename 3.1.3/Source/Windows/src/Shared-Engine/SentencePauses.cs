namespace SilentTyper.Core;

// Keep pause selection independent of the random draws for mistakes and key timing.
public static class SentencePauses
{
    private static readonly string[] Titles = ["Mr", "Mrs", "Ms", "Dr", "Prof", "Sr", "Jr", "e.g", "i.e"];

    public static IEnumerable<(int Offset, int Roll)> Boundaries(string text, int seed)
    {
        var random = new Random(seed ^ 0x5354);
        for (var i = 0; i < text.Length; i++)
        {
            if (!Ends(text[i])) continue;
            var start = i;
            while (i + 1 < text.Length && Ends(text[i + 1])) i++;
            var wide = text[i] is '。' or '！' or '？';
            if (start == i && text[i] == '.' && IsAbbreviation(text, i)) continue;
            while (i + 1 < text.Length && text[i + 1] is '"' or '\'' or '”' or '’' or ')' or ']' or '»' or '」') i++;
            if (!wide && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1])) continue;
            while (i + 1 < text.Length && char.IsWhiteSpace(text[i + 1])) i++;
            if (i + 1 < text.Length) yield return (i + 1, random.Next(100));
        }
    }

    private static bool Ends(char c) => c is '.' or '?' or '!' or '…' or '。' or '！' or '？';

    private static bool IsAbbreviation(string text, int end)
    {
        var start = end;
        while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] == '.')) start--;
        var word = text.AsSpan(start, end - start);
        foreach (var title in Titles)
            if (word.Equals(title, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    internal static HashSet<int> Select(string text, IReadOnlyList<string> elements, int seed, TypingOptions options)
    {
        HashSet<int> indices = [];
        if (options.SentencePauseMs == 0 || options.SentencePauseChance == 0) return indices;
        int offset = 0, index = 0;
        foreach (var boundary in Boundaries(text, seed))
        {
            if (boundary.Roll >= options.SentencePauseChance) continue;
            while (offset < boundary.Offset) offset += elements[index++].Length;
            indices.Add(index);
        }
        return indices;
    }
}
