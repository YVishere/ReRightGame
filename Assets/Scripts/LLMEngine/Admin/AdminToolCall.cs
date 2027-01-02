using System;
using System.Text.Json;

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
        using (new AdminJsonReader($"Admin tool call '{toolName}' arguments", LLMFailure.InvalidRequest, npcId).ParseObject(argumentsJson)) { }

        ToolName = toolName;
        NpcId = npcId;
        ArgumentsJson = argumentsJson;
    }

    public string ToJson() => AdminJsonWriter.Object(writer =>
    {
        writer.WriteString("tool", ToolName);
        writer.WriteString("npc_id", NpcId.ToString("D"));
        writer.WritePropertyName("arguments");
        writer.WriteRawValue(ArgumentsJson);
    });

    public static AdminToolCall Parse(string json)
    {
        var reader = new AdminJsonReader("Admin tool call", LLMFailure.InvalidRequest, Guid.Empty);
        using JsonDocument document = reader.ParseObject(json);
        JsonElement root = document.RootElement;
        reader.RequireExactProperties(root, "tool", "npc_id", "arguments");
        return new AdminToolCall(reader.NonBlankString(root, "tool"), reader.Guid(root, "npc_id"), reader.Object(root, "arguments").GetRawText());
    }
}
