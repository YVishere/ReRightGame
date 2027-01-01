using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LLama.Common;

internal static class NPCMemoryExtractor
{
    private static readonly HashSet<string> stopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "but", "then", "for", "with", "about", "from", "are", "was", "were", "been", "being", "does", "did",
        "have", "has", "had", "will", "would", "can", "could", "should", "you", "your", "she", "they", "them", "this",
        "that", "these", "those", "there", "here", "what", "who", "why", "how", "when", "where", "yes", "not", "okay",
        "hello", "hey", "well", "just", "like", "really", "very", "know", "think", "want", "tell", "said", "say", "good",
        "great", "sure", "thank", "thanks", "its", "our", "his", "her", "him", "all", "any", "some", "now", "too", "also", "actually", "call", "maybe", "please", "sorry"
    };

    private static readonly (Regex pattern, string playerSubject, string npcSubject)[] factPatterns =
    {
        (new Regex(@"\bmy name is (\w+)", RegexOptions.IgnoreCase), "the player's name", "your name"),
        (new Regex(@"\bcall me (\w+)", RegexOptions.IgnoreCase), "the player's name", "your name"),
        (new Regex(@"\bsecret (?:word|code|password) is (\w+)", RegexOptions.IgnoreCase), "the secret word", "the secret word"),
        (new Regex(@"\bi(?:'m| am) from (\w+)", RegexOptions.IgnoreCase), "the player's home", "your home"),
    };

    public static void RememberFacts(List<string> rememberedFacts, IReadOnlyList<ChatHistory.Message> evictedMessages)
    {
        foreach (var message in evictedMessages.Where(IsSpoken))
        {
            bool spokenByPlayer = message.AuthorRole == AuthorRole.User;
            foreach (var (pattern, playerSubject, npcSubject) in factPatterns)
            {
                foreach (Match match in pattern.Matches(message.Content))
                {
                    string subject = spokenByPlayer ? playerSubject : npcSubject;
                    rememberedFacts.RemoveAll(fact => fact.StartsWith(subject + " is "));
                    rememberedFacts.Add(subject + " is " + match.Groups[1].Value);
                }
            }
        }
        DropOldest(rememberedFacts, LLMConstData._LLM_REMEMBERED_FACTS_CAPACITY);
    }

    public static void RememberKeywords(List<string> fadingKeywords, IReadOnlyList<ChatHistory.Message> evictedMessages)
    {
        var scores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var message in evictedMessages.Where(IsSpoken))
        {
            string[] words = Regex.Split(message.Content, @"[^\w']+");
            for (int i = 0; i < words.Length; i++)
            {
                string word = words[i].Trim('\'');
                if (word.Length < 3 || stopWords.Contains(word)) continue;
                int score = 1;
                if (char.IsUpper(word[0]) && i > 0) score += 2;
                if (word.Any(char.IsDigit)) score += 2;
                scores[word] = scores.TryGetValue(word, out int existing) ? existing + score : score;
            }
        }

        var strongestKeywords = scores.Where(pair => pair.Value >= LLMConstData._LLM_KEYWORD_MIN_SCORE)
                                      .OrderByDescending(pair => pair.Value)
                                      .Take(LLMConstData._LLM_KEYWORDS_PER_FOLD)
                                      .Select(pair => pair.Key);
        foreach (string keyword in strongestKeywords)
        {
            fadingKeywords.RemoveAll(existing => string.Equals(existing, keyword, StringComparison.OrdinalIgnoreCase));
            fadingKeywords.Add(keyword);
        }
        DropOldest(fadingKeywords, LLMConstData._LLM_FADING_KEYWORDS_CAPACITY);
    }

    private static bool IsSpoken(ChatHistory.Message message)
    {
        return message.AuthorRole != AuthorRole.System;
    }

    internal static void DropOldest(List<string> memories, int capacity)
    {
        if (memories.Count > capacity) memories.RemoveRange(0, memories.Count - capacity);
    }
}
