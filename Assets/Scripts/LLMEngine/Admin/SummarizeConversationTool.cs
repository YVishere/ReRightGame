using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using LLama.Common;
using UnityEngine;

internal sealed class SummarizeConversationTool : AdminTool
{
    internal const string ToolName = "summarize_conversation";
    private const string playerSpeaker = "player";
    private const string npcSpeaker = "npc";

    private const string exampleNpcName = "Brannoc";
    private const string exampleConversation =
        "Brannoc: Morning! Got a parcel for the baker.\n" +
        "Player: I'm Pell. Is the bakery open yet?\n" +
        "Brannoc: Opens at nine, Pell. Want me to walk you there?\n" +
        "Player: Yes please, I love rye bread.";
    private const string exampleNotes =
        "The player is called Pell and loves rye bread. Brannoc told Pell the bakery opens at nine and offered to walk Pell there.";

    public string Name => ToolName;

    internal sealed class Line
    {
        public string Speaker { get; }
        public string Text { get; }

        public Line(string speaker, string text)
        {
            Speaker = speaker;
            Text = text;
        }
    }

    internal sealed class Arguments
    {
        public string NpcName { get; }
        public string EarlierSummary { get; }
        public IReadOnlyList<Line> Lines { get; }

        public Arguments(string npcName, string earlierSummary, IReadOnlyList<Line> lines)
        {
            NpcName = npcName;
            EarlierSummary = earlierSummary;
            Lines = lines;
        }
    }

    internal static AdminToolCall Request(Guid npcId, string npcName, string earlierSummary, IReadOnlyList<ChatHistory.Message> messages)
    {
        var spokenLines = messages.Where(message => message.AuthorRole != AuthorRole.System).ToList();
        if (spokenLines.Count == 0)
            throw new LLMEngineException(LLMFailure.InvalidRequest, "Asked to summarise a conversation with no spoken lines.", npcId);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("npc_name", npcName);
            writer.WriteString("earlier_summary", earlierSummary ?? "");
            writer.WriteStartArray("lines");
            foreach (ChatHistory.Message message in spokenLines)
            {
                writer.WriteStartObject();
                writer.WriteString("speaker", message.AuthorRole == AuthorRole.User ? playerSpeaker : npcSpeaker);
                writer.WriteString("text", message.Content);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return new AdminToolCall(ToolName, npcId, Encoding.UTF8.GetString(buffer.ToArray()));
    }

    internal static Arguments ParseArguments(AdminToolCall call)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(call.ArgumentsJson);
            JsonElement root = document.RootElement;
            string npcName = RequireString(root, "npc_name", call);
            string earlierSummary = RequireString(root, "earlier_summary", call);
            var lines = new List<Line>();
            foreach (JsonElement line in RequireProperty(root, "lines", call).EnumerateArray())
            {
                string speaker = RequireString(line, "speaker", call);
                if (speaker != playerSpeaker && speaker != npcSpeaker)
                    throw new LLMEngineException(LLMFailure.InvalidRequest, $"{ToolName}: speaker must be '{playerSpeaker}' or '{npcSpeaker}', got '{speaker}'.", call.NpcId);
                lines.Add(new Line(speaker, RequireString(line, "text", call)));
            }
            if (string.IsNullOrWhiteSpace(npcName))
                throw new LLMEngineException(LLMFailure.InvalidRequest, $"{ToolName}: npc_name is blank.", call.NpcId);
            if (lines.Count == 0)
                throw new LLMEngineException(LLMFailure.InvalidRequest, $"{ToolName}: lines is empty.", call.NpcId);
            return new Arguments(npcName, earlierSummary, lines);
        }
        catch (JsonException e)
        {
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"{ToolName}: arguments are not valid JSON: {e.Message}", call.NpcId, e);
        }
    }

    private static JsonElement RequireProperty(JsonElement element, string name, AdminToolCall call)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"{ToolName}: missing '{name}'.", call.NpcId);
        return value;
    }

    private static string RequireString(JsonElement element, string name, AdminToolCall call)
    {
        JsonElement value = RequireProperty(element, name, call);
        if (value.ValueKind != JsonValueKind.String)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"{ToolName}: '{name}' must be a string.", call.NpcId);
        return value.GetString();
    }

    public async Task<string> Run(AdminToolCall call)
    {
        Arguments arguments = ParseArguments(call);
        List<string> sourceLines = arguments.Lines.Select(line => line.Text).ToList();
        float[] attemptTemperatures = { LLMConstData._LLM_SUMMARY_TEMPERATURE, LLMConstData._LLM_SUMMARY_RETRY_TEMPERATURE };

        string lastSummary = "";
        int lastCopiedRun = 0;
        for (int attempt = 0; attempt < attemptTemperatures.Length; attempt++)
        {
            AdminCompletion completion = await LLMAdmin.Complete(BuildRequest(arguments), attemptTemperatures[attempt], LLMConstData._LLM_SUMMARY_MAX_WORDS * 2, call.NpcId);
            lastSummary = completion.WasCutByTokenLimit ? NPCHistoryManager.TrimToLastCompleteSentence(completion.Text) : completion.Text;
            if (string.IsNullOrWhiteSpace(lastSummary))
                throw new LLMEngineException(LLMFailure.SummaryFailed, $"Admin model ({LLMAdmin.settings}) returned no summary text after {completion.GeneratedTokenCount} tokens.", call.NpcId);

            lastCopiedRun = NPCCopyGuard.LongestSharedRun(lastSummary, sourceLines);
            if (lastCopiedRun < LLMConstData._LLM_COPY_MAX_SHARED_WORDS) return lastSummary;

            Debug.LogWarning($"Admin {ToolName} attempt {attempt + 1} for {arguments.NpcName} copied {lastCopiedRun} words in a row from the conversation: {lastSummary}");
        }

        throw new LLMEngineException(LLMFailure.SummaryFailed,
            $"Admin model ({LLMAdmin.settings}) copied the conversation instead of summarising it on all {attemptTemperatures.Length} attempts ({lastCopiedRun} words in a row; the limit is {LLMConstData._LLM_COPY_MAX_SHARED_WORDS - 1}). Last attempt: {lastSummary}", call.NpcId);
    }

    private static ChatHistory BuildRequest(Arguments arguments)
    {
        var request = new ChatHistory();
        request.AddMessage(AuthorRole.System, Instruction());
        request.AddMessage(AuthorRole.User, RequestBody(exampleNpcName, "", exampleConversation));
        request.AddMessage(AuthorRole.Assistant, exampleNotes);
        request.AddMessage(AuthorRole.User, RequestBody(arguments.NpcName, arguments.EarlierSummary, Transcript(arguments)));
        return request;
    }

    private static string Instruction()
    {
        return $"You keep memory notes for a character in a game. Read the conversation and write notes of at most {LLMConstData._LLM_SUMMARY_MAX_WORDS} words, in the third person, in your own words. " +
               "Never copy sentences from the conversation. Merge the earlier notes in. Start with what you learned about the player: their name, what they like, what they asked for. Then keep places, plans, promises, secrets and how the player treated the character. " +
               "If the player never said their name, call them \"the player\"; never invent one. " +
               $"The first example is about other people ({exampleNpcName} and Pell); never use its names or details in your notes. " +
               "Drop greetings and small talk. Output only the notes.";
    }

    private static string RequestBody(string npcName, string earlierSummary, string transcript)
    {
        var body = new StringBuilder();
        body.Append("Character: ").Append(npcName).Append('\n');
        body.Append("Earlier notes: ").Append(string.IsNullOrWhiteSpace(earlierSummary) ? "none" : earlierSummary).Append("\n\n");
        body.Append("Conversation:\n").Append(transcript);
        return body.ToString();
    }

    private static string Transcript(Arguments arguments)
    {
        var transcript = new StringBuilder();
        foreach (Line line in arguments.Lines)
        {
            transcript.Append(line.Speaker == npcSpeaker ? arguments.NpcName : "Player").Append(": ").Append(line.Text).Append('\n');
        }
        return transcript.ToString().TrimEnd('\n');
    }
}
