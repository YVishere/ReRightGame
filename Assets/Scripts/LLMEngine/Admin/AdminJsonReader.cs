using System;
using System.Linq;
using System.Text.Json;

internal sealed class AdminJsonReader
{
    private readonly string what;
    private readonly LLMFailure failure;
    private readonly Guid npcId;

    internal AdminJsonReader(string what, LLMFailure failure, Guid npcId)
    {
        this.what = what;
        this.failure = failure;
        this.npcId = npcId;
    }

    internal JsonDocument ParseObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw Fail("is blank.");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException malformed)
        {
            throw new LLMEngineException(failure, $"{what}: is not valid JSON: {malformed.Message} Text: {json}", npcId, malformed);
        }
        JsonValueKind rootKind = document.RootElement.ValueKind;
        if (rootKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw Fail($"should be a JSON object but is a {rootKind}. Text: {json}");
        }
        return document;
    }

    internal void RequireExactProperties(JsonElement element, params string[] expected)
    {
        string[] present = element.EnumerateObject().Select(property => property.Name).ToArray();
        string[] missing = expected.Except(present).ToArray();
        string[] unknown = present.Except(expected).ToArray();
        if (missing.Length > 0)
            throw Fail($"is missing {string.Join(", ", missing)}.");
        if (unknown.Length > 0)
            throw Fail($"has unknown fields {string.Join(", ", unknown)}.");
    }

    internal string String(JsonElement element, string name) => Property(element, name, JsonValueKind.String).GetString();

    internal string NonBlankString(JsonElement element, string name)
    {
        string text = String(element, name);
        if (string.IsNullOrWhiteSpace(text))
            throw Fail($"'{name}' is blank.");
        return text;
    }

    internal JsonElement Array(JsonElement element, string name) => Property(element, name, JsonValueKind.Array);

    internal JsonElement Object(JsonElement element, string name) => Property(element, name, JsonValueKind.Object);

    internal Guid Guid(JsonElement element, string name)
    {
        string text = String(element, name);
        if (!System.Guid.TryParseExact(text, "D", out Guid id))
            throw Fail($"'{name}' is not a GUID: '{text}'.");
        return id;
    }

    internal LLMEngineException Fail(string problem) => new LLMEngineException(failure, $"{what}: {problem}", npcId);

    private JsonElement Property(JsonElement element, string name, JsonValueKind kind)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
            throw Fail($"is missing '{name}'.");
        if (value.ValueKind != kind)
            throw Fail($"'{name}' should be a {kind} but is a {value.ValueKind}.");
        return value;
    }
}
