using System;

public enum LLMFailure
{
    EngineNotInScene,
    ModelNotLoaded,
    NativeBackendMissing,
    ContextNotFound,
    ContextAlreadyExists,
    EngineShuttingDown,
    InvalidRequest,
    InferenceFailed,
    EmptyReply,
    ContextOverflow,
    SummaryFailed,
    ConversationInFlight,
    InvalidMemoryState
}

public sealed class LLMEngineException : Exception
{
    public LLMFailure Failure { get; }
    public Guid NpcId { get; }

    public LLMEngineException(LLMFailure failure, string message, Exception innerException = null)
        : this(failure, message, Guid.Empty, innerException)
    {
    }

    public LLMEngineException(LLMFailure failure, string message, Guid npcId, Exception innerException = null)
        : base(DescribeFailure(failure, message, npcId), innerException)
    {
        Failure = failure;
        NpcId = npcId;
    }

    private static string DescribeFailure(LLMFailure failure, string message, Guid npcId)
    {
        return npcId == Guid.Empty ? $"[{failure}] {message}" : $"[{failure}] NPC {npcId}: {message}";
    }
}
