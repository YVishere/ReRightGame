using System;
using System.Text.Json;

public sealed class WorldSave
{
    public const int FormatVersion = 1;

    public DateTime CreatedUtc { get; }
    public GameTimestamp GameTime { get; }

    public WorldSave(DateTime createdUtc, GameTimestamp gameTime)
    {
        if (createdUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException($"World creation time must be UTC, got {createdUtc.Kind}.", nameof(createdUtc));
        CreatedUtc = createdUtc;
        GameTime = gameTime;
    }

    public WorldSave At(GameTimestamp gameTime) => new WorldSave(CreatedUtc, gameTime);

    internal void WriteTo(Utf8JsonWriter writer)
    {
        writer.WriteNumber("format_version", FormatVersion);
        writer.WriteString("created_utc", SaveJson.UtcText(CreatedUtc));
        writer.WriteNumber("game_time_seconds", GameTime.TotalSeconds);
    }

    internal static WorldSave ReadFrom(JsonElement root, string path)
    {
        SaveJson.RequireExactProperties(root, path, "format_version", "created_utc", "game_time_seconds");
        SaveJson.RequireFormatVersion(root, path, FormatVersion);
        long gameSeconds = SaveJson.Long(root, path, "game_time_seconds");
        if (gameSeconds < 0)
            throw new SaveDataException(path, $"Save field game_time_seconds is negative: {gameSeconds}.");
        return new WorldSave(SaveJson.UtcDateTime(root, path, "created_utc"), new GameTimestamp(gameSeconds));
    }
}
