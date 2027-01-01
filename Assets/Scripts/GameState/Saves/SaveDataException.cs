using System;

public sealed class SaveDataException : Exception
{
    public string FilePath { get; }
    public string Reason { get; }

    public SaveDataException(string filePath, string reason) : base($"{reason} ({filePath})")
    {
        FilePath = filePath;
        Reason = reason;
    }

    public SaveDataException(string filePath, string reason, Exception inner) : base($"{reason} ({filePath})", inner)
    {
        FilePath = filePath;
        Reason = reason;
    }
}
