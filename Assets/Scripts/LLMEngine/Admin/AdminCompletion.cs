internal sealed class AdminCompletion
{
    public string Text { get; }
    public bool WasCutByTokenLimit { get; }
    public int GeneratedTokenCount { get; }

    public AdminCompletion(string text, bool wasCutByTokenLimit, int generatedTokenCount)
    {
        Text = text;
        WasCutByTokenLimit = wasCutByTokenLimit;
        GeneratedTokenCount = generatedTokenCount;
    }
}
