using System.Linq;
using LLama.Common;

internal static class NPCOpeningDirector
{
    internal const string SayItInNewWordsDirection =
        "Stage direction: that reply repeated words you already said. Answer again in one short line with completely new words.";

    internal static NPCOpeningKind ChooseKind(NPCContext_intf ctx)
    {
        if (!ctx.LastConversationAt.HasValue) return NPCOpeningKind.FirstMeeting;

        switch (ctx.DecayStage)
        {
            case MemoryDecayStage.Forgotten:
                return NPCOpeningKind.StrangerAgain;
            case MemoryDecayStage.Faded:
                return NPCOpeningKind.ReturnAfterFading;
            case MemoryDecayStage.Summarized:
                return NPCOpeningKind.ReturnAfterSummary;
            default:
                if (LastNpcLine(ctx) == null)
                    throw new LLMEngineException(LLMFailure.InvalidMemoryState,
                        $"{ctx.NpcName} has talked to the player (last at {ctx.LastConversationAt}) and its memory is Fresh, but it has no line of its own to pick up from.", ctx.NpcId);
                return NPCOpeningKind.PickUpWhereLeftOff;
        }
    }

    internal static string BuildStageDirection(NPCContext_intf ctx, NPCOpeningKind kind, GameTimestamp now)
    {
        switch (kind)
        {
            case NPCOpeningKind.FirstMeeting:
                return "Stage direction: a stranger has just walked up to you. Greet them in one short line.";
            case NPCOpeningKind.ReturnAfterSummary:
                return $"Stage direction: the player you talked with {DescribeElapsed(SecondsSinceLastConversation(ctx, now))} ago has come back. " +
                       "Greet them in one short line that shows you remember them. Use your own words; do not repeat anything word for word.";
            case NPCOpeningKind.ReturnAfterFading:
                return $"Stage direction: someone you met {DescribeElapsed(SecondsSinceLastConversation(ctx, now))} ago has come back. " +
                       "You only vaguely remember them. Greet them in one short line.";
            case NPCOpeningKind.StrangerAgain:
                return "Stage direction: someone walks up to you. You do not remember ever meeting them. Greet them in one short line.";
            default:
                throw new LLMEngineException(LLMFailure.InvalidRequest, $"No stage direction is written for opening kind {kind}.", ctx.NpcId);
        }
    }

    internal static string DescribeElapsed(long seconds)
    {
        if (seconds < GameTimestamp.SecondsPerMinute) return "less than a minute";
        long minutes = seconds / GameTimestamp.SecondsPerMinute;
        if (minutes == 1) return "a minute";
        if (minutes < 60) return $"about {minutes} minutes";
        long hours = (seconds + GameTimestamp.SecondsPerHour / 2) / GameTimestamp.SecondsPerHour;
        if (hours < 24) return hours == 1 ? "about an hour" : $"about {hours} hours";
        long days = (seconds + GameTimestamp.SecondsPerDay / 2) / GameTimestamp.SecondsPerDay;
        return days == 1 ? "about a day" : $"about {days} days";
    }

    internal static string LastNpcLine(NPCContext_intf ctx)
    {
        return ctx.History.Messages.Skip(1).LastOrDefault(message => message.AuthorRole == AuthorRole.Assistant)?.Content;
    }

    internal static NPCReply LastLineShownAgain(NPCContext_intf ctx)
    {
        string lastLine = LastNpcLine(ctx);
        if (lastLine == null)
            throw new LLMEngineException(LLMFailure.InvalidMemoryState, $"{ctx.NpcName} has no line of its own to show again.", ctx.NpcId);
        return new NPCReply(ctx.NpcId, lastLine, false, 0);
    }

    internal static void CommitPendingOpening(NPCContext_intf ctx)
    {
        NPCPendingOpening pending = ctx.PendingOpening;
        if (pending == null) return;
        NPCHistoryManager.Append(ctx, AuthorRole.System, pending.StageDirection);
        NPCHistoryManager.Append(ctx, AuthorRole.Assistant, pending.Line.Text);
        ctx.PendingOpening = null;
    }

    private static long SecondsSinceLastConversation(NPCContext_intf ctx, GameTimestamp now)
    {
        return now.SecondsSince(ctx.LastConversationAt.Value);
    }
}
