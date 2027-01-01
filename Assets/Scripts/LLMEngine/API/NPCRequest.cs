using System;

public sealed class NPCRequest
{
    public Guid NpcId { get; }
    public string PlayerMessage { get; }
    public GameTimestamp SentAt { get; }

    public NPCRequest(Guid npcId, string playerMessage, GameTimestamp sentAt)
    {
        if (npcId == Guid.Empty)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "NPC id is empty.");
        if (string.IsNullOrWhiteSpace(playerMessage))
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Player message is blank.", npcId);
        if (playerMessage.Length > LLMConstData._USER_LLM_INPUT_CHAR_LIM)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Player message has {playerMessage.Length} characters; the limit is {LLMConstData._USER_LLM_INPUT_CHAR_LIM}.", npcId);

        NpcId = npcId;
        PlayerMessage = playerMessage;
        SentAt = sentAt;
    }
}
