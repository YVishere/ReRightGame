using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LLama;
using LLama.Common;
using LLama.Abstractions;
using LLama.Transformers;
using UnityEngine;

internal static class NPCHistoryManager
{
    private static readonly List<string> outputStreamHeaders = new List<string>
    {
        "User:", "Player:", "Assistant:", "Server:", "<|eot_id|>", "<|start_header_id|>", "<|im_end|>", "<|im_start|>"
    };

    private static readonly IReadOnlyList<ChatHistory.Message> noUncommittedMessages = Array.Empty<ChatHistory.Message>();

    private static readonly char[] sentenceEnders = { '.', '!', '?', '…' };
    private static readonly char[] trailingClosers = { '"', '\'', '*', ')' };

    public static void Append(NPCContext_intf ctx, AuthorRole role, string text)
    {
        ctx.History.AddMessage(role, text);
    }

    public static void RemoveLastMessage(NPCContext_intf ctx)
    {
        ctx.History.Messages.RemoveAt(ctx.History.Messages.Count - 1);
    }

    public static string WithReplyStyle(string persona)
    {
        return persona + $" Stay in character. Reply in at most {LLMConstData._NPC_REPLY_MAX_SENTENCES} short sentences and under {LLMConstData._NPC_REPLY_MAX_WORDS} words.";
    }

    public static Task<string> BuildPrompt(NPCContext_intf ctx)
    {
        return BuildPrompt(ctx, noUncommittedMessages);
    }

    public static async Task<string> BuildPrompt(NPCContext_intf ctx, IReadOnlyList<ChatHistory.Message> uncommittedMessages)
    {
        IHistoryTransform transform = new PromptTemplateTransformer(UnityLLM.model, withAssistant: true);
        int budget = LLMConstData._LLM_CONTEXT_SIZE_TOKENS - LLMConstData._USER_LLM_OUTPUT_TOKEN_LIM;

        string prompt = Compose(ctx, transform, 0, uncommittedMessages);
        if (!LLMConstData._useKvCache && TokenCount(prompt) > budget * LLMConstData._LLM_FOLD_TRIGGER_FRACTION)
        {
            await FoldOldestTurnsIntoMemory(ctx, transform, (int)(budget * LLMConstData._LLM_FOLD_TARGET_FRACTION), uncommittedMessages);
            prompt = Compose(ctx, transform, 0, uncommittedMessages);
        }

        int promptTokens = TokenCount(prompt);
        if (promptTokens > budget)
            throw new LLMEngineException(LLMFailure.ContextOverflow,
                $"Prompt needs {promptTokens} tokens but the budget is {budget} after folding down to {VerbatimMessageCount(ctx)} verbatim messages.", ctx.NpcId);

        LogPrompt(ctx, prompt, promptTokens);
        return prompt;
    }

    public static IEnumerable<string> LinesTheReplyMustNotCopy(NPCContext_intf ctx)
    {
        IEnumerable<string> ownLines = ctx.History.Messages.Skip(1)
            .Where(message => message.AuthorRole == AuthorRole.Assistant)
            .Select(message => message.Content);
        return string.IsNullOrEmpty(ctx.ConversationSummary) ? ownLines : ownLines.Append(ctx.ConversationSummary);
    }

    private static async Task FoldOldestTurnsIntoMemory(NPCContext_intf ctx, IHistoryTransform transform, int targetTokens, IReadOnlyList<ChatHistory.Message> uncommittedMessages)
    {
        int evictCount = CountOldestMessagesToEvict(ctx, transform, targetTokens, uncommittedMessages);
        if (evictCount == 0) return;
        await FoldOldestMessagesIntoMemory(ctx, evictCount);
    }

    public static async Task FoldAllVerbatimTurnsIntoMemory(NPCContext_intf ctx)
    {
        int verbatimCount = VerbatimMessageCount(ctx);
        if (verbatimCount == 0) return;
        await FoldOldestMessagesIntoMemory(ctx, verbatimCount);
    }

    public static void DropVerbatimTurnsKeepingFacts(NPCContext_intf ctx)
    {
        int verbatimCount = VerbatimMessageCount(ctx);
        List<ChatHistory.Message> droppedMessages = ctx.History.Messages.GetRange(1, verbatimCount);
        ctx.History.Messages.RemoveRange(1, verbatimCount);
        NPCMemoryExtractor.RememberFacts(ctx.RememberedFacts, droppedMessages);
        NPCMemoryExtractor.RememberKeywords(ctx.FadingKeywords, droppedMessages);
    }

    public static void ResetToPersona(NPCContext_intf ctx)
    {
        ctx.History.Messages.RemoveRange(1, VerbatimMessageCount(ctx));
        ctx.ConversationSummary = "";
        ctx.RememberedFacts.Clear();
        ctx.FadingKeywords.Clear();
    }

    private static async Task FoldOldestMessagesIntoMemory(NPCContext_intf ctx, int evictCount)
    {
        List<ChatHistory.Message> evictedMessages = ctx.History.Messages.GetRange(1, evictCount);
        string summary = await SummarizeConversation(ctx, evictedMessages);
        if (ctx.History == null)
        {
            Debug.Log($"Memory fold for {ctx.NpcName} ({ctx.NpcId}) finished after the NPC was closed; the summary was discarded.");
            return;
        }

        ctx.History.Messages.RemoveRange(1, evictCount);
        NPCMemoryExtractor.RememberFacts(ctx.RememberedFacts, evictedMessages);
        NPCMemoryExtractor.RememberKeywords(ctx.FadingKeywords, evictedMessages);
        ctx.ConversationSummary = summary;
        LogMemoryFold(ctx, evictCount);
    }

    private static int CountOldestMessagesToEvict(NPCContext_intf ctx, IHistoryTransform transform, int targetTokens, IReadOnlyList<ChatHistory.Message> uncommittedMessages)
    {
        int evictCount = 0;
        while (VerbatimMessageCount(ctx) - evictCount > LLMConstData._LLM_MIN_VERBATIM_MESSAGES
               && TokenCount(Compose(ctx, transform, evictCount, uncommittedMessages)) > targetTokens)
        {
            evictCount++;
        }
        return evictCount;
    }

    private static int VerbatimMessageCount(NPCContext_intf ctx)
    {
        return ctx.History.Messages.Count - 1;
    }

    private static string Compose(NPCContext_intf ctx, IHistoryTransform transform, int skippedOldestMessages, IReadOnlyList<ChatHistory.Message> uncommittedMessages)
    {
        var promptHistory = new ChatHistory();
        promptHistory.AddMessage(AuthorRole.System, SystemPromptWithMemory(ctx));
        for (int i = 1 + skippedOldestMessages; i < ctx.History.Messages.Count; i++)
        {
            promptHistory.Messages.Add(ctx.History.Messages[i]);
        }
        promptHistory.Messages.AddRange(uncommittedMessages);
        return transform.HistoryToText(promptHistory);
    }

    private static string SystemPromptWithMemory(NPCContext_intf ctx)
    {
        var system = new StringBuilder(ctx.SystemPrompt);
        if (ctx.RememberedFacts.Count > 0)
        {
            system.Append("\n\nYou know for certain: ").Append(string.Join("; ", ctx.RememberedFacts)).Append('.');
        }
        if (!string.IsNullOrEmpty(ctx.ConversationSummary))
        {
            system.Append("\n\nNotes about your earlier talk with the player (written about you in the third person; use your own words and never repeat them word for word): ").Append(ctx.ConversationSummary);
        }
        if (ctx.FadingKeywords.Count > 0)
        {
            system.Append("\n\nFaint memories: ").Append(string.Join(", ", ctx.FadingKeywords)).Append('.');
        }
        return system.ToString();
    }

    private static int TokenCount(string text)
    {
        return UnityLLM.model.NativeHandle.Tokenize(text, true, true, Encoding.UTF8).Length;
    }

    public static string CleanOutput(string raw)
    {
        foreach (string header in outputStreamHeaders)
        {
            int idx = raw.IndexOf(header, StringComparison.Ordinal);
            if (idx >= 0) raw = raw.Substring(0, idx);
        }
        return WithoutWrappingQuotes(raw.Trim());
    }

    private static readonly char[] doubleQuoteMarks = { '"', '\u201C', '\u201D', '\u201E', '\u00AB', '\u00BB' };

    public static string WithoutWrappingQuotes(string text)
    {
        List<int> quotePositions = DoubleQuotePositions(text);
        bool opensWithQuote = quotePositions.Contains(0);
        bool closesWithQuote = text.Length > 1 && quotePositions.Contains(text.Length - 1);
        int wrappingQuotes = (opensWithQuote ? 1 : 0) + (closesWithQuote ? 1 : 0);
        bool quotesInsideTheLine = quotePositions.Count > wrappingQuotes;
        if (wrappingQuotes == 0 || quotesInsideTheLine) return text;

        int start = opensWithQuote ? 1 : 0;
        int end = closesWithQuote ? text.Length - 1 : text.Length;
        return text.Substring(start, end - start).Trim();
    }

    private static List<int> DoubleQuotePositions(string text)
    {
        var positions = new List<int>();
        for (int i = 0; i < text.Length; i++)
            if (Array.IndexOf(doubleQuoteMarks, text[i]) >= 0) positions.Add(i);
        return positions;
    }

    public static string TrimToLastCompleteSentence(string text)
    {
        if (string.IsNullOrEmpty(text) || IsCompleteReply(text)) return text;

        int cut = text.LastIndexOfAny(sentenceEnders);
        if (cut < text.Length / 3) return text.TrimEnd() + "…";

        cut++;
        while (cut < text.Length && Array.IndexOf(trailingClosers, text[cut]) >= 0) cut++;
        return text.Substring(0, cut);
    }

    private static bool IsCompleteReply(string text)
    {
        string core = text.TrimEnd(trailingClosers);
        bool endsWithSentenceEnder = core.Length > 0 && Array.IndexOf(sentenceEnders, core[^1]) >= 0;
        bool endsWithClosedAction = text.EndsWith("*") && text.Count(c => c == '*') % 2 == 0;
        return endsWithSentenceEnder || endsWithClosedAction;
    }

    private static async Task<string> SummarizeConversation(NPCContext_intf ctx, IReadOnlyList<ChatHistory.Message> evictedMessages)
    {
        try
        {
            AdminToolCall call = SummarizeConversationTool.Request(ctx.NpcId, ctx.NpcName, ctx.ConversationSummary, evictedMessages);
            return SummarizeConversationTool.ReadNotes(await LLMAdmin.Call(call));
        }
        catch (LLMEngineException)
        {
            throw;
        }
        catch (Exception e)
        {
            throw new LLMEngineException(LLMFailure.SummaryFailed, $"Summarising {evictedMessages.Count} evicted messages threw: {e.Message}", ctx.NpcId, e);
        }
    }

    private static void LogMemoryFold(NPCContext_intf ctx, int evictedCount)
    {
        if (LLMConstData._llmDebug)
        {
            Debug.Log($"Memory fold {ctx.NpcName} ({ctx.NpcId}): evicted {evictedCount} messages, summarised by admin model {LLMAdmin.settings}\n" +
                      $"facts: {string.Join("; ", ctx.RememberedFacts)}\n" +
                      $"keywords: {string.Join(", ", ctx.FadingKeywords)}\n" +
                      $"summary: {ctx.ConversationSummary}");
        }
    }

    private static void LogPrompt(NPCContext_intf ctx, string prompt, int promptTokens)
    {
        if (LLMConstData._llmDebugPrompts)
        {
#pragma warning disable CS0162
            Debug.Log($"Prompt for {ctx.NpcName} ({ctx.NpcId}), {promptTokens} tokens:\n{prompt}");
#pragma warning restore CS0162
        }
    }
}
