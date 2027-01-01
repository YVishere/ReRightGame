using System;
using System.Text.Json;

internal sealed class AdminToolResult
{
    public string ToolName { get; }
    public Guid NpcId { get; }
    public string ResultJson { get; }

    public AdminToolResult(string toolName, Guid npcId, string resultJson)
    {
        if (string.IsNullOrWhiteSpace(toolName))
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Admin tool result has no tool name.", npcId);
        using (new AdminJsonReader($"Admin tool result '{toolName}'", LLMFailure.InvalidRequest, npcId).ParseObject(resultJson)) { }

        ToolName = toolName;
        NpcId = npcId;
        ResultJson = resultJson;
    }

    public AdminJsonReader Reader(string expectedToolName)
    {
        if (ToolName != expectedToolName)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Expected a result from admin tool '{expectedToolName}' but got one from '{ToolName}'.", NpcId);
        return new AdminJsonReader($"Admin tool result '{ToolName}'", LLMFailure.InvalidRequest, NpcId);
    }

    public string ToJson() => AdminJsonWriter.Object(writer =>
    {
        writer.WriteString("tool", ToolName);
        writer.WriteString("npc_id", NpcId.ToString("D"));
        writer.WritePropertyName("result");
        writer.WriteRawValue(ResultJson);
    });

    public static AdminToolResult Parse(string json)
    {
        var reader = new AdminJsonReader("Admin tool result", LLMFailure.InvalidRequest, Guid.Empty);
        using JsonDocument document = reader.ParseObject(json);
        JsonElement root = document.RootElement;
        reader.RequireExactProperties(root, "tool", "npc_id", "result");
        return new AdminToolResult(reader.NonBlankString(root, "tool"), reader.Guid(root, "npc_id"), reader.Object(root, "result").GetRawText());
    }
}
