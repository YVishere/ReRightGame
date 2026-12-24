using System;
using System.Threading.Tasks;
using UnityEngine;

internal enum MemoryDecayStage
{
    Fresh,
    Summarized,
    Faded,
    Forgotten
}

internal static class NPCMemoryDecay
{
    private static bool CanRewriteHistory => !LLMConstData._useKvCache;

    internal static MemoryDecayStage StageAt(NPCContext_intf ctx, GameTimestamp now)
    {
        if (!ctx.LastConversationAt.HasValue) return MemoryDecayStage.Fresh;

        GameTimestamp lastConversation = ctx.LastConversationAt.Value;
        if (now < lastConversation)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Game time {now} is earlier than the last conversation at {lastConversation}.", ctx.NpcId);

        double halfLivesElapsed = (double)now.SecondsSince(lastConversation) / ctx.MemoryTrait.HalfLifeGameSeconds;
        if (halfLivesElapsed >= LLMConstData._MEMORY_FORGET_AFTER_HALF_LIVES) return MemoryDecayStage.Forgotten;
        if (halfLivesElapsed >= LLMConstData._MEMORY_FADE_AFTER_HALF_LIVES) return MemoryDecayStage.Faded;
        if (halfLivesElapsed >= LLMConstData._MEMORY_SUMMARIZE_AFTER_HALF_LIVES) return MemoryDecayStage.Summarized;
        return MemoryDecayStage.Fresh;
    }

    internal static bool CanResume(NPCContext_intf ctx, GameTimestamp now)
    {
        return ctx.LastConversationAt.HasValue && StageAt(ctx, now) == MemoryDecayStage.Fresh;
    }

    internal static async Task ApplyBeforeConversation(NPCContext_intf ctx, GameTimestamp now)
    {
        MemoryDecayStage stage = StageAt(ctx, now);
        bool verbatimTurnsAreDueForSummary = stage == MemoryDecayStage.Summarized && ctx.DecayStage < MemoryDecayStage.Summarized;
        if (verbatimTurnsAreDueForSummary && CanRewriteHistory)
        {
            await NPCHistoryManager.FoldAllVerbatimTurnsIntoMemory(ctx);
            MarkStage(ctx, MemoryDecayStage.Summarized);
            return;
        }
        ApplyDecayThatNeedsNoInference(ctx, now);
    }

    internal static void ApplyDecayThatNeedsNoInference(NPCContext_intf ctx, GameTimestamp now)
    {
        MemoryDecayStage stage = StageAt(ctx, now);
        if (stage <= ctx.DecayStage) return;

        if (stage == MemoryDecayStage.Forgotten)
            Forget(ctx);
        else if (stage == MemoryDecayStage.Faded && CanRewriteHistory)
            Fade(ctx);
    }

    internal static void MarkConversationHappened(NPCContext_intf ctx, GameTimestamp conversationTime)
    {
        ctx.LastConversationAt = conversationTime;
        ctx.DecayStage = MemoryDecayStage.Fresh;
    }

    private static void Fade(NPCContext_intf ctx)
    {
        NPCHistoryManager.DropVerbatimTurnsKeepingFacts(ctx);
        ctx.ConversationSummary = "";
        int keptKeywordCount = (int)Math.Ceiling(ctx.FadingKeywords.Count * LLMConstData._MEMORY_FADED_KEYWORD_FRACTION);
        NPCMemoryExtractor.DropOldest(ctx.FadingKeywords, keptKeywordCount);
        MarkStage(ctx, MemoryDecayStage.Faded);
    }

    private static void Forget(NPCContext_intf ctx)
    {
        NPCHistoryManager.ResetToPersona(ctx);
        if (!CanRewriteHistory) UnityLLM.RebuildKvSession(ctx);
        MarkStage(ctx, MemoryDecayStage.Forgotten);
    }

    private static void MarkStage(NPCContext_intf ctx, MemoryDecayStage stage)
    {
        ctx.DecayStage = stage;
        if (LLMConstData._llmDebug)
        {
            Debug.Log($"Memory decay {ctx.NpcId}: {stage} | last conversation: {ctx.LastConversationAt} | half-life: {ctx.MemoryTrait.HalfLifeGameSeconds}s | facts: {ctx.RememberedFacts.Count} | keywords: {ctx.FadingKeywords.Count} | summary: {ctx.ConversationSummary.Length} chars");
        }
    }
}
