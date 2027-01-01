using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public sealed class SaveStore
{
    public const int MaxSlotNameLength = 40;
    private static readonly Regex slotNamePattern = new Regex("^[A-Za-z0-9_-]+$");

    public string RootPath { get; }

    public SaveStore(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
            throw new ArgumentException("Save root path is blank.", nameof(rootPath));
        if (!Path.IsPathRooted(rootPath))
            throw new ArgumentException($"Save root path must be absolute, got '{rootPath}'.", nameof(rootPath));
        RootPath = rootPath;
    }

    public bool SlotExists(string slotName) => File.Exists(Path.Combine(SlotFolder(slotName), SaveSlot.WorldFileName));

    public SaveSlot CreateNewGame(string slotName, DateTime createdUtc, GameTimestamp startsAt)
    {
        string folder = SlotFolder(slotName);
        if (Directory.Exists(folder))
            throw new InvalidOperationException($"Save slot '{slotName}' already exists at {folder}. Continue it, or choose another slot name.");
        return SaveSlot.Create(slotName, folder, new WorldSave(createdUtc, startsAt));
    }

    public SaveSlot Continue(string slotName)
    {
        string folder = SlotFolder(slotName);
        if (!Directory.Exists(folder))
            throw new InvalidOperationException($"Save slot '{slotName}' does not exist at {folder}.");
        return SaveSlot.Open(slotName, folder);
    }

    public IReadOnlyList<string> SlotNames()
    {
        if (!Directory.Exists(RootPath))
            return Array.Empty<string>();
        return Directory.GetDirectories(RootPath)
            .Select(Path.GetFileName)
            .Where(name => slotNamePattern.IsMatch(name) && SlotExists(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }

    private string SlotFolder(string slotName)
    {
        if (string.IsNullOrWhiteSpace(slotName))
            throw new ArgumentException("Save slot name is blank.", nameof(slotName));
        if (slotName.Length > MaxSlotNameLength)
            throw new ArgumentException($"Save slot name is longer than {MaxSlotNameLength} characters: '{slotName}'.", nameof(slotName));
        if (!slotNamePattern.IsMatch(slotName))
            throw new ArgumentException($"Save slot name may only use letters, digits, '-' and '_': '{slotName}'.", nameof(slotName));
        return Path.Combine(RootPath, slotName);
    }
}
