using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LLama;
using LLama.Common;
using LLama.Abstractions;
using LLama.Sampling;
using LLama.Transformers;
using UnityEngine;

internal static class NPCHistoryManager
{
    private static readonly List<string> outputStreamHeaders = new List<string>
    {
        "User:", "Player:", "Assistant:", "Server:", "<|eot_id|>", "<|start_header_id|>"
    };

    private static readonly char[] sentenceEnders = { '.', '!', '?', '…' };
    private static readonly char[] trailingClosers = { '"', '\'', '*', ')' };

    private static StatelessExecutor summarizer;

    private static readonly InferenceParams summaryInferenceParams = new InferenceParams
    {
        MaxTokens = LLMConstData._LLM_SUMMARY_MAX_WORDS * 2,
        AntiPrompts = new List<string> { "<|eot_id|>" },
        SamplingPipeline = new DefaultSamplingPipeline
        {
            Temperature = LLMConstData._LLM_SUMMARY_TEMPERATURE,
            RepeatPenalty = LLMConstData._LLM_SUMMARY_REPEAT_PENALTY
        }
    };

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

    public static async Task<string> BuildPrompt(NPCContext_intf ctx)
    {
        IHistoryTransform transform = new PromptTemplateTransformer(UnityLLM.model, withAssistant: true);
        int budget = LLMConstData._LLM_CONTEXT_SIZE_TOKENS - LLMConstData._USER_LLM_OUTPUT_TOKEN_LIM;

        string prompt = Compose(ctx, transform, 0);
        if (TokenCount(prompt) > budget * LLMConstData._LLM_FOLD_TRIGGER_FRACTION)
        {
            await FoldOldestTurnsIntoMemory(ctx, transform, (int)(budget * LLMConstData._LLM_FOLD_TARGET_FRACTION));
            prompt = Compose(ctx, transform, 0);
        }

        int promptTokens = TokenCount(prompt);
        if (promptTokens > budget)
            throw new LLMEngineException(LLMFailure.ContextOverflow,
                $"Prompt needs {promptTokens} tokens but the budget is {budget} after folding down to {VerbatimMessageCount(ctx)} verbatim messages.", ctx.NpcId);

        return prompt;
    }

    private static async Task FoldOldestTurnsIntoMemory(NPCContext_intf ctx, IHistoryTransform transform, int targetTokens)
    {
        int evictCount = CountOldestMessagesToEvict(ctx, transform, targetTokens);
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
        string summary = await SummarizeConversation(ctx.NpcId, ctx.ConversationSummary, evictedMessages);

        ctx.History.Messages.RemoveRange(1, evictCount);
        NPCMemoryExtractor.RememberFacts(ctx.RememberedFacts, evictedMessages);
        NPCMemoryExtractor.RememberKeywords(ctx.FadingKeywords, evictedMessages);
        ctx.ConversationSummary = summary;
        LogMemoryFold(ctx, evictCount);
    }

    private static int CountOldestMessagesToEvict(NPCContext_intf ctx, IHistoryTransform transform, int targetTokens)
    {
        int evictCount = 0;
        while (VerbatimMessageCount(ctx) - evictCount > LLMConstData._LLM_MIN_VERBATIM_MESSAGES
               && TokenCount(Compose(ctx, transform, evictCount)) > targetTokens)
        {
            evictCount++;
        }
        return evictCount;
    }

    private static int VerbatimMessageCount(NPCContext_intf ctx)
    {
        return ctx.History.Messages.Count - 1;
    }

    private static string Compose(NPCContext_intf ctx, IHistoryTransform transform, int skippedOldestMessages)
    {
        var promptHistory = new ChatHistory();
        promptHistory.AddMessage(AuthorRole.System, SystemPromptWithMemory(ctx));
        for (int i = 1 + skippedOldestMessages; i < ctx.History.Messages.Count; i++)
        {
            promptHistory.Messages.Add(ctx.History.Messages[i]);
        }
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
            system.Append("\n\nEarlier in this conversation: ").Append(ctx.ConversationSummary);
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
        return raw.Trim();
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

    private static async Task<string> SummarizeConversation(Guid npcId, string previousSummary, IReadOnlyList<ChatHistory.Message> evictedMessages)
    {
        string summary;
        try
        {
            summarizer ??= new StatelessExecutor(UnityLLM.model, UnityLLM.parameters);

            var request = new ChatHistory();
            request.AddMessage(AuthorRole.System, SummaryInstruction());
            request.AddMessage(AuthorRole.User, SummaryRequestBody(previousSummary, evictedMessages));
            string prompt = new PromptTemplateTransformer(UnityLLM.model, withAssistant: true).HistoryToText(request);

            var rawSummary = new StringBuilder();
            await foreach (string token in summarizer.InferAsync(prompt, summaryInferenceParams))
            {
                rawSummary.Append(token);
            }
            summary = CleanOutput(rawSummary.ToString());
        }
        catch (Exception e)
        {
            throw new LLMEngineException(LLMFailure.SummaryFailed, $"Summarising {evictedMessages.Count} evicted messages threw: {e.Message}", npcId, e);
        }

        if (string.IsNullOrWhiteSpace(summary))
            throw new LLMEngineException(LLMFailure.SummaryFailed, $"Summariser returned no text for {evictedMessages.Count} evicted messages.", npcId);
        return summary;
    }

    private static string SummaryInstruction()
    {
        return $"You maintain an NPC's memory. Merge the earlier summary and the new lines into one summary of at most {LLMConstData._LLM_SUMMARY_MAX_WORDS} words. " +
               "Address the NPC as 'you' and call the other person 'the player'. Keep names, numbers, secrets, promises and how the player treated you. " +
               "Drop greetings and small talk. Output only the summary.";
    }

    private static string SummaryRequestBody(string previousSummary, IReadOnlyList<ChatHistory.Message> evictedMessages)
    {
        var body = new StringBuilder();
        if (!string.IsNullOrEmpty(previousSummary))
        {
            body.Append("Earlier summary: ").Append(previousSummary).Append("\n\n");
        }
        body.Append("New lines:\n");
        foreach (var message in evictedMessages)
        {
            body.Append(SpeakerLabel(message.AuthorRole)).Append(" said: ").Append(message.Content).Append('\n');
        }
        return body.ToString();
    }

    private static string SpeakerLabel(AuthorRole role)
    {
        return role == AuthorRole.User ? "The player" : "You";
    }

    private static void LogMemoryFold(NPCContext_intf ctx, int evictedCount)
    {
        if (LLMConstData._llmDebug)
        {
            Debug.Log($"Memory fold {ctx.NpcId}: evicted {evictedCount} | facts: {string.Join("; ", ctx.RememberedFacts)} | keywords: {string.Join(", ", ctx.FadingKeywords)} | summary: {ctx.ConversationSummary}");
        }
    }
}
