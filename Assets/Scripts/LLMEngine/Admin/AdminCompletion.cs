internal sealed class AdminCompletion
{
    public string Json { get; }
    public int GeneratedTokenCount { get; }

    public AdminCompletion(string json, int generatedTokenCount)
    {
        Json = json;
        GeneratedTokenCount = generatedTokenCount;
    }
}
