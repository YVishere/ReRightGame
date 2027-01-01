using System;

public sealed class SaveDataException : Exception
{
    public string FilePath { get; }

    public SaveDataException(string filePath, string message) : base($"{message} ({filePath})")
    {
        FilePath = filePath;
    }

    public SaveDataException(string filePath, string message, Exception inner) : base($"{message} ({filePath})", inner)
    {
        FilePath = filePath;
    }
}
