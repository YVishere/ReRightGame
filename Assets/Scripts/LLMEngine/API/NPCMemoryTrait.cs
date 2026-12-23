public sealed class NPCMemoryTrait
{
    public long HalfLifeGameSeconds { get; }

    public NPCMemoryTrait(long halfLifeGameSeconds)
    {
        if (halfLifeGameSeconds <= 0)
            throw new LLMEngineException(LLMFailure.InvalidRequest, $"Memory half-life must be positive, got {halfLifeGameSeconds} game seconds.");
        HalfLifeGameSeconds = halfLifeGameSeconds;
    }

    public static NPCMemoryTrait FromGameMinutes(int halfLifeGameMinutes)
    {
        return new NPCMemoryTrait(halfLifeGameMinutes * GameTimestamp.SecondsPerMinute);
    }
}
