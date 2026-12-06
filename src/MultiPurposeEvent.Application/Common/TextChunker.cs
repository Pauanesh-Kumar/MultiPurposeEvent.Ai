namespace MultiPurposeEvent.Application.Common;

public static class TextChunker
{
    /// <summary>Splits text into overlapping chunks, preferring sentence or line boundaries.</summary>
    public static IEnumerable<string> Split(string text, int maxChars = 800, int overlap = 100)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxChars);
        if (overlap < 0 || overlap >= maxChars)
            throw new ArgumentOutOfRangeException(nameof(overlap), "Overlap must be non-negative and less than the chunk size.");

        text = text.Trim();
        var start = 0;
        while (start < text.Length)
        {
            var end = Math.Min(start + maxChars, text.Length);
            if (end < text.Length)
            {
                var cut = text.LastIndexOfAny(['.', '\n'], end - 1, end - start);
                if (cut > start + maxChars / 2) end = cut + 1;
            }

            var chunk = text[start..end].Trim();
            if (chunk.Length > 0) yield return chunk;

            if (end >= text.Length) yield break;
            start = Math.Max(end - overlap, start + 1);
        }
    }
}
