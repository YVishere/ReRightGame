using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public sealed class SaveSlot
{
    internal const string WorldFileName = "world.json";
    internal const string NpcFolderName = "npcs";
    private const string NpcFileExtension = ".json";

    public string Name { get; }
    public string FolderPath { get; }
    public WorldSave World { get; private set; }

    private string WorldPath => Path.Combine(FolderPath, WorldFileName);
    private string NpcFolderPath => Path.Combine(FolderPath, NpcFolderName);

    private SaveSlot(string name, string folderPath, WorldSave world)
    {
        Name = name;
        FolderPath = folderPath;
        World = world;
    }

    internal static SaveSlot Create(string name, string folderPath, WorldSave world)
    {
        Directory.CreateDirectory(folderPath);
        SaveSlot slot = new SaveSlot(name, folderPath, world);
        Directory.CreateDirectory(slot.NpcFolderPath);
        slot.SaveWorld(world);
        return slot;
    }

    internal static SaveSlot Open(string name, string folderPath)
    {
        string worldPath = Path.Combine(folderPath, WorldFileName);
        using (JsonDocument document = SaveJson.ReadDocument(worldPath))
        {
            SaveSlot slot = new SaveSlot(name, folderPath, WorldSave.ReadFrom(document.RootElement, worldPath));
            if (!Directory.Exists(slot.NpcFolderPath))
                throw new SaveDataException(slot.NpcFolderPath, $"Save slot '{name}' has no {NpcFolderName} folder.");
            return slot;
        }
    }

    public void SaveWorld(WorldSave world)
    {
        if (world == null)
            throw new ArgumentNullException(nameof(world));
        SaveJson.WriteAtomically(WorldPath, world.WriteTo);
        World = world;
    }

    public bool HasNpc(Guid id) => File.Exists(NpcPath(id));

    public NpcSave LoadNpc(Guid id)
    {
        string path = NpcPath(id);
        if (!File.Exists(path))
            throw new SaveDataException(path, $"Save slot '{Name}' has no record for NPC {id}.");
        using (JsonDocument document = SaveJson.ReadDocument(path))
        {
            NpcSave npc = NpcSave.ReadFrom(document.RootElement, path);
            if (npc.Id != id)
                throw new SaveDataException(path, $"NPC file for {id} holds the record of NPC {npc.Id}.");
            return npc;
        }
    }

    public void SaveNpc(NpcSave npc)
    {
        if (npc == null)
            throw new ArgumentNullException(nameof(npc));
        SaveJson.WriteAtomically(NpcPath(npc.Id), npc.WriteTo);
    }

    public IReadOnlyList<Guid> NpcIds()
    {
        var ids = new List<Guid>();
        foreach (string path in Directory.GetFiles(NpcFolderPath, "*" + NpcFileExtension))
        {
            string stem = Path.GetFileNameWithoutExtension(path);
            if (!Guid.TryParseExact(stem, "D", out Guid id))
                throw new SaveDataException(path, $"Save slot '{Name}' has an NPC file whose name is not a GUID.");
            ids.Add(id);
        }
        return ids.OrderBy(id => id).ToList();
    }

    private string NpcPath(Guid id)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("NPC id cannot be the empty GUID.", nameof(id));
        return Path.Combine(NpcFolderPath, id.ToString("D") + NpcFileExtension);
    }
}
