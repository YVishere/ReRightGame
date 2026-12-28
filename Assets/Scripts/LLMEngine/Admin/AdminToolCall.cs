using System;

internal sealed class AdminToolCall
{
    public string ToolName { get; }
    public Guid NpcId { get; }
    public string ArgumentsJson { get; }

    public AdminToolCall(string toolName, Guid npcId, string argumentsJson)
    {
        if (string.IsNullOrWhiteSpace(toolName))
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin tool call has no tool name.", npcId);
        if (string.IsNullOrWhiteSpace(argumentsJson))
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Admin tool call '{toolName}' has no arguments.", npcId);

        ToolName = toolName;
        NpcId = npcId;
        ArgumentsJson = argumentsJson;
    }
}
