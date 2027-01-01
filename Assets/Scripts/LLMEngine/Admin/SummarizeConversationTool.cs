using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using LLama.Common;
using UnityEngine;

internal sealed class SummarizeConversationTool : AdminTool
{
    internal const string ToolName = "summarize_conversation";
    internal const string NotesField = "notes";
    private const string playerSpeaker = "player";
    private const string npcSpeaker = "npc";

    internal static readonly AdminJsonGrammar NotesGrammar = AdminJsonGrammar.Object(AdminJsonField.Text(NotesField, LLMConstData._LLM_SUMMARY_MAX_CHARS));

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

        string argumentsJson = AdminJsonWriter.Object(writer =>
        {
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
        });
        return new AdminToolCall(ToolName, npcId, argumentsJson);
    }

    internal static Arguments ParseArguments(AdminToolCall call)
    {
        var reader = new AdminJsonReader($"{ToolName} arguments", LLMFailure.InvalidRequest, call.NpcId);
        using JsonDocument document = reader.ParseObject(call.ArgumentsJson);
        JsonElement root = document.RootElement;
        reader.RequireExactProperties(root, "npc_name", "earlier_summary", "lines");
        string npcName = reader.NonBlankString(root, "npc_name");
        string earlierSummary = reader.String(root, "earlier_summary");
        var lines = new List<Line>();
        foreach (JsonElement line in reader.Array(root, "lines").EnumerateArray())
        {
            if (line.ValueKind != JsonValueKind.Object)
                throw reader.Fail($"each line should be a JSON object but one is a {line.ValueKind}.");
            reader.RequireExactProperties(line, "speaker", "text");
            string speaker = reader.String(line, "speaker");
            if (speaker != playerSpeaker && speaker != npcSpeaker)
                throw reader.Fail($"speaker must be '{playerSpeaker}' or '{npcSpeaker}', got '{speaker}'.");
            lines.Add(new Line(speaker, reader.String(line, "text")));
        }
        if (lines.Count == 0)
            throw reader.Fail("lines is empty.");
        return new Arguments(npcName, earlierSummary, lines);
    }

    internal static string ReadNotes(AdminToolResult result)
    {
        AdminJsonReader reader = result.Reader(ToolName);
        using JsonDocument document = reader.ParseObject(result.ResultJson);
        reader.RequireExactProperties(document.RootElement, NotesField);
        return reader.NonBlankString(document.RootElement, NotesField);
    }

    internal static string ReadModelNotes(string modelJson, Guid npcId)
    {
        var reader = new AdminJsonReader($"Admin model ({LLMAdmin.settings}) {ToolName} output", LLMFailure.SummaryFailed, npcId);
        using JsonDocument document = reader.ParseObject(modelJson);
        reader.RequireExactProperties(document.RootElement, NotesField);
        return reader.NonBlankString(document.RootElement, NotesField);
    }

    internal static string NotesJson(string notes) => AdminJsonWriter.Object(writer => writer.WriteString(NotesField, notes));

    internal static string FinishNotes(string notes) => notes.Length >= LLMConstData._LLM_SUMMARY_MAX_CHARS ? NPCHistoryManager.TrimToLastCompleteSentence(notes) : notes;

    public async Task<AdminToolResult> Run(AdminToolCall call)
    {
        Arguments arguments = ParseArguments(call);
        List<string> sourceLines = arguments.Lines.Select(line => line.Text).ToList();
        float[] attemptTemperatures = { LLMConstData._LLM_SUMMARY_TEMPERATURE, LLMConstData._LLM_SUMMARY_RETRY_TEMPERATURE };

        string lastNotes = "";
        int lastCopiedRun = 0;
        for (int attempt = 0; attempt < attemptTemperatures.Length; attempt++)
        {
            AdminCompletion completion = await LLMAdmin.Complete(BuildRequest(arguments), attemptTemperatures[attempt], NotesGrammar, call.NpcId);
            lastNotes = FinishNotes(ReadModelNotes(completion.Json, call.NpcId));

            lastCopiedRun = NPCCopyGuard.LongestSharedRun(lastNotes, sourceLines);
            if (lastCopiedRun < LLMConstData._LLM_COPY_MAX_SHARED_WORDS)
                return new AdminToolResult(ToolName, call.NpcId, NotesJson(lastNotes));

            Debug.LogWarning($"Admin {ToolName} attempt {attempt + 1} for {arguments.NpcName} copied {lastCopiedRun} words in a row from the conversation: {lastNotes}");
        }

        throw new LLMEngineException(LLMFailure.SummaryFailed,
            $"Admin model ({LLMAdmin.settings}) copied the conversation instead of summarising it on all {attemptTemperatures.Length} attempts ({lastCopiedRun} words in a row; the limit is {LLMConstData._LLM_COPY_MAX_SHARED_WORDS - 1}). Last attempt: {lastNotes}", call.NpcId);
    }

    private static ChatHistory BuildRequest(Arguments arguments)
    {
        var request = new ChatHistory();
        request.AddMessage(AuthorRole.System, Instruction());
        request.AddMessage(AuthorRole.User, RequestBody(exampleNpcName, "", exampleConversation));
        request.AddMessage(AuthorRole.Assistant, NotesJson(exampleNotes));
        request.AddMessage(AuthorRole.User, RequestBody(arguments.NpcName, arguments.EarlierSummary, Transcript(arguments)));
        return request;
    }

    private static string Instruction()
    {
        return $"You keep memory notes for a character in a game. Read the conversation and write notes of at most {LLMConstData._LLM_SUMMARY_MAX_WORDS} words, in the third person, in your own words. " +
               "Never copy sentences from the conversation. Merge the earlier notes in. Start with what you learned about the player: their name, what they like, what they asked for. Then keep places, plans, promises, secrets and how the player treated the character. " +
               "If the player never said their name, call them \"the player\"; never invent one. " +
               $"The first example is about other people ({exampleNpcName} and Pell); never use its names or details in your notes. " +
               $"Drop greetings and small talk. Answer only with JSON in the form {{\"{NotesField}\": \"...\"}}.";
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
