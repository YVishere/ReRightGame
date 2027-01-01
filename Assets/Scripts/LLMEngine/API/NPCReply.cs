using System;

public sealed class NPCReply
{
    public Guid NpcId { get; }
    public string Text { get; }
    public bool WasCutByTokenLimit { get; }
    public int GeneratedTokenCount { get; }

    public NPCReply(Guid npcId, string text, bool wasCutByTokenLimit, int generatedTokenCount)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new LLMEngineException(LLMFailure.EmptyReply, $"Model produced no usable text after {generatedTokenCount} tokens.", npcId);

        NpcId = npcId;
        Text = text;
        WasCutByTokenLimit = wasCutByTokenLimit;
        GeneratedTokenCount = generatedTokenCount;
    }
}
