using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

internal static class SaveJson
{
    private const string PartialWriteSuffix = ".partial";

    internal static void WriteAtomically(string path, Action<Utf8JsonWriter> writeObjectBody)
    {
        string partialPath = path + PartialWriteSuffix;
        using (FileStream stream = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None))
        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writeObjectBody(writer);
            writer.WriteEndObject();
        }
        if (File.Exists(path))
            File.Replace(partialPath, path, null);
        else
            File.Move(partialPath, path);
    }

    internal static JsonDocument ReadDocument(string path)
    {
        if (!File.Exists(path))
            throw new SaveDataException(path, "Save file is missing.");
        try
        {
            JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new SaveDataException(path, "Save file does not hold a JSON object.");
            }
            return document;
        }
        catch (JsonException malformed)
        {
            throw new SaveDataException(path, $"Save file is not valid JSON: {malformed.Message}", malformed);
        }
    }

    internal static void RequireExactProperties(JsonElement root, string path, params string[] expected)
    {
        string[] present = root.EnumerateObject().Select(property => property.Name).ToArray();
        string[] missing = expected.Except(present).ToArray();
        string[] unknown = present.Except(expected).ToArray();
        if (missing.Length > 0)
            throw new SaveDataException(path, $"Save file is missing {string.Join(", ", missing)}.");
        if (unknown.Length > 0)
            throw new SaveDataException(path, $"Save file has unknown fields {string.Join(", ", unknown)}.");
    }

    internal static void RequireFormatVersion(JsonElement root, string path, int expected)
    {
        int found = Int(root, path, "format_version");
        if (found != expected)
            throw new SaveDataException(path, $"Save file format version is {found}; this build reads version {expected}.");
    }

    internal static string String(JsonElement root, string path, string name)
    {
        JsonElement value = Property(root, path, name, JsonValueKind.String);
        string text = value.GetString();
        if (string.IsNullOrWhiteSpace(text))
            throw new SaveDataException(path, $"Save field {name} is blank.");
        return text;
    }

    internal static int Int(JsonElement root, string path, string name)
    {
        JsonElement value = Property(root, path, name, JsonValueKind.Number);
        if (!value.TryGetInt32(out int number))
            throw new SaveDataException(path, $"Save field {name} is not a whole number: {value.GetRawText()}.");
        return number;
    }

    internal static long Long(JsonElement root, string path, string name)
    {
        JsonElement value = Property(root, path, name, JsonValueKind.Number);
        if (!value.TryGetInt64(out long number))
            throw new SaveDataException(path, $"Save field {name} is not a whole number: {value.GetRawText()}.");
        return number;
    }

    internal static Guid Guid(JsonElement root, string path, string name)
    {
        string text = String(root, path, name);
        if (!System.Guid.TryParseExact(text, "D", out Guid id) || id == System.Guid.Empty)
            throw new SaveDataException(path, $"Save field {name} is not a non-empty GUID: '{text}'.");
        return id;
    }

    internal static DateTime UtcDateTime(JsonElement root, string path, string name)
    {
        string text = String(root, path, name);
        if (!DateTime.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime moment) || moment.Kind != DateTimeKind.Utc)
            throw new SaveDataException(path, $"Save field {name} is not a UTC round-trip timestamp: '{text}'.");
        return moment;
    }

    internal static JsonElement Array(JsonElement root, string path, string name) => Property(root, path, name, JsonValueKind.Array);

    internal static string UtcText(DateTime moment) => moment.ToString("O", CultureInfo.InvariantCulture);

    private static JsonElement Property(JsonElement root, string path, string name, JsonValueKind kind)
    {
        if (!root.TryGetProperty(name, out JsonElement value))
            throw new SaveDataException(path, $"Save file is missing {name}.");
        if (value.ValueKind != kind)
            throw new SaveDataException(path, $"Save field {name} should be a {kind} but is a {value.ValueKind}.");
        return value;
    }
}
