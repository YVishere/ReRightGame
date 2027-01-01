using System;

public sealed class NPCOpeningRequest
{
    public Guid NpcId { get; }
    public GameTimestamp At { get; }

    public NPCOpeningRequest(Guid npcId, GameTimestamp at)
    {
        if (npcId == Guid.Empty)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "NPC id is empty.");
        NpcId = npcId;
        At = at;
    }
}
