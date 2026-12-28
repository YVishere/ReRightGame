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
        await FinishMemoryWork(ctx);
        if (SummaryIsDue(ctx, StageAt(ctx, now)))
        {
            await SummarizeVerbatimTurns(ctx);
            return;
        }
        ApplyDecayThatNeedsNoInference(ctx, now);
    }

    internal static void ApplySweep(NPCContext_intf ctx, GameTimestamp now)
    {
        if (ctx.ConversationInFlight) return;
        if (ctx.MemoryWork != null)
        {
            if (!ctx.MemoryWork.IsCompleted || ctx.MemoryWork.IsFaulted) return;
            ctx.MemoryWork = null;
        }

        if (SummaryIsDue(ctx, StageAt(ctx, now)))
        {
            ctx.MemoryWork = SummarizeInBackground(ctx);
            return;
        }
        ApplyDecayThatNeedsNoInference(ctx, now);
    }

    private static bool SummaryIsDue(NPCContext_intf ctx, MemoryDecayStage stage)
    {
        return CanRewriteHistory && stage == MemoryDecayStage.Summarized && ctx.DecayStage < MemoryDecayStage.Summarized;
    }

    private static async Task FinishMemoryWork(NPCContext_intf ctx)
    {
        Task work = ctx.MemoryWork;
        if (work == null) return;
        ctx.MemoryWork = null;
        await work;
    }

    private static async Task SummarizeInBackground(NPCContext_intf ctx)
    {
        try
        {
            await SummarizeVerbatimTurns(ctx);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            throw;
        }
    }

    private static async Task SummarizeVerbatimTurns(NPCContext_intf ctx)
    {
        await NPCHistoryManager.FoldAllVerbatimTurnsIntoMemory(ctx);
        if (ctx.History == null) return;
        MarkStage(ctx, MemoryDecayStage.Summarized);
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
        ctx.PendingOpening = null;
        if (LLMConstData._llmDebug)
        {
            Debug.Log($"Memory decay {ctx.NpcName} ({ctx.NpcId}): {stage} | last conversation: {ctx.LastConversationAt} | half-life: {ctx.MemoryTrait.HalfLifeGameSeconds}s\n" +
                      $"facts: {DescribeList(ctx.RememberedFacts)}\n" +
                      $"keywords: {DescribeList(ctx.FadingKeywords)}\n" +
                      $"summary: {(string.IsNullOrEmpty(ctx.ConversationSummary) ? "(none)" : ctx.ConversationSummary)}");
        }
    }

    private static string DescribeList(System.Collections.Generic.List<string> items)
    {
        return items.Count == 0 ? "(none)" : string.Join("; ", items);
    }
}
