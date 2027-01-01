using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

internal static class NpcRosterFile
{
    internal const int FormatVersion = 1;

    internal static void Write(string path, IReadOnlyDictionary<Guid, NpcSave> roster)
    {
        SaveJson.WriteAtomically(path, writer =>
        {
            writer.WriteNumber("format_version", FormatVersion);
            writer.WriteStartArray("npcs");
            foreach (NpcSave npc in roster.Values.OrderBy(npc => npc.Id))
                npc.WriteTo(writer);
            writer.WriteEndArray();
        });
    }

    internal static Dictionary<Guid, NpcSave> Read(string path)
    {
        using (JsonDocument document = SaveJson.ReadDocument(path))
        {
            JsonElement root = document.RootElement;
            SaveJson.RequireExactProperties(root, path, "format_version", "npcs");
            SaveJson.RequireFormatVersion(root, path, FormatVersion);
            var roster = new Dictionary<Guid, NpcSave>();
            int index = 0;
            foreach (JsonElement record in SaveJson.Array(root, path, "npcs").EnumerateArray())
            {
                NpcSave npc = ReadRecord(record, path, index);
                if (roster.TryGetValue(npc.Id, out NpcSave earlier))
                    throw new SaveDataException(path, $"NPC record {index} repeats id {npc.Id}, already used by {earlier.DisplayName}.");
                roster.Add(npc.Id, npc);
                index++;
            }
            return roster;
        }
    }

    private static NpcSave ReadRecord(JsonElement record, string path, int index)
    {
        if (record.ValueKind != JsonValueKind.Object)
            throw new SaveDataException(path, $"NPC record {index} should be a JSON object but is a {record.ValueKind}.");
        try
        {
            return NpcSave.ReadFrom(record, path);
        }
        catch (SaveDataException invalid)
        {
            throw new SaveDataException(path, $"NPC record {index}: {invalid.Reason}", invalid);
        }
    }
}
