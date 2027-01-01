using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal static class NPCCopyGuard
{
    private static readonly Regex wordPattern = new Regex(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

    internal static bool Copies(string candidate, IEnumerable<string> sources)
    {
        return LongestSharedRun(candidate, sources) >= LLMConstData._LLM_COPY_MAX_SHARED_WORDS;
    }

    internal static int LongestSharedRun(string candidate, IEnumerable<string> sources)
    {
        string[] candidateWords = Words(candidate);
        int longest = 0;
        foreach (string source in sources)
        {
            longest = Math.Max(longest, LongestSharedRun(candidateWords, Words(source)));
        }
        return longest;
    }

    internal static string[] Words(string text)
    {
        if (string.IsNullOrEmpty(text)) return Array.Empty<string>();
        string withoutApostrophes = text.Replace("'", "").Replace("\u2019", "");
        return wordPattern.Matches(withoutApostrophes.ToLowerInvariant()).Cast<Match>().Select(match => match.Value).ToArray();
    }

    private static int LongestSharedRun(string[] first, string[] second)
    {
        int longest = 0;
        var previousRow = new int[second.Length + 1];
        var currentRow = new int[second.Length + 1];
        for (int i = 1; i <= first.Length; i++)
        {
            for (int j = 1; j <= second.Length; j++)
            {
                currentRow[j] = first[i - 1] == second[j - 1] ? previousRow[j - 1] + 1 : 0;
                if (currentRow[j] > longest) longest = currentRow[j];
            }
            (previousRow, currentRow) = (currentRow, previousRow);
            Array.Clear(currentRow, 0, currentRow.Length);
        }
        return longest;
    }
}
