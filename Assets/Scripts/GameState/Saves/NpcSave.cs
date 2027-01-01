using System;
using System.Text.Json;

public sealed class NpcSave
{
    public const int FormatVersion = 1;

    public Guid Id { get; }
    public string DisplayName { get; }
    public string Persona { get; }
    public int MemoryHalfLifeGameMinutes { get; }

    public NpcSave(Guid id, string displayName, string persona, int memoryHalfLifeGameMinutes)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("A saved NPC needs a non-empty id.", nameof(id));
        if (string.IsNullOrWhiteSpace(displayName))
            throw new ArgumentException($"Saved NPC {id} has no display name.", nameof(displayName));
        if (string.IsNullOrWhiteSpace(persona))
            throw new ArgumentException($"Saved NPC {displayName} ({id}) has no persona.", nameof(persona));
        if (memoryHalfLifeGameMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(memoryHalfLifeGameMinutes), memoryHalfLifeGameMinutes, $"Saved NPC {displayName} ({id}) needs a positive memory half-life.");
        Id = id;
        DisplayName = displayName;
        Persona = persona;
        MemoryHalfLifeGameMinutes = memoryHalfLifeGameMinutes;
    }

    internal void WriteTo(Utf8JsonWriter writer)
    {
        writer.WriteNumber("format_version", FormatVersion);
        writer.WriteString("id", Id.ToString("D"));
        writer.WriteString("display_name", DisplayName);
        writer.WriteString("persona", Persona);
        writer.WriteNumber("memory_half_life_game_minutes", MemoryHalfLifeGameMinutes);
    }

    internal static NpcSave ReadFrom(JsonElement root, string path)
    {
        SaveJson.RequireExactProperties(root, path, "format_version", "id", "display_name", "persona", "memory_half_life_game_minutes");
        SaveJson.RequireFormatVersion(root, path, FormatVersion);
        int halfLife = SaveJson.Int(root, path, "memory_half_life_game_minutes");
        if (halfLife <= 0)
            throw new SaveDataException(path, $"Save field memory_half_life_game_minutes must be positive, got {halfLife}.");
        return new NpcSave(SaveJson.Guid(root, path, "id"), SaveJson.String(root, path, "display_name"), SaveJson.String(root, path, "persona"), halfLife);
    }
}
