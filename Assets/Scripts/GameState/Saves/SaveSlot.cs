using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public sealed class SaveSlot
{
    internal const string WorldFileName = "world.json";
    internal const string NpcRosterFileName = "npcs.json";

    public string Name { get; }
    public string FolderPath { get; }
    public WorldSave World { get; private set; }

    private Dictionary<Guid, NpcSave> npcRoster;

    private string WorldPath => Path.Combine(FolderPath, WorldFileName);
    private string NpcRosterPath => Path.Combine(FolderPath, NpcRosterFileName);

    private SaveSlot(string name, string folderPath, WorldSave world, Dictionary<Guid, NpcSave> npcRoster)
    {
        Name = name;
        FolderPath = folderPath;
        World = world;
        this.npcRoster = npcRoster;
    }

    internal static SaveSlot Create(string name, string folderPath, WorldSave world)
    {
        Directory.CreateDirectory(folderPath);
        SaveSlot slot = new SaveSlot(name, folderPath, world, new Dictionary<Guid, NpcSave>());
        NpcRosterFile.Write(slot.NpcRosterPath, slot.npcRoster);
        slot.SaveWorld(world);
        return slot;
    }

    internal static SaveSlot Open(string name, string folderPath)
    {
        string worldPath = Path.Combine(folderPath, WorldFileName);
        WorldSave world;
        using (JsonDocument document = SaveJson.ReadDocument(worldPath))
            world = WorldSave.ReadFrom(document.RootElement, worldPath);
        Dictionary<Guid, NpcSave> npcRoster = NpcRosterFile.Read(Path.Combine(folderPath, NpcRosterFileName));
        return new SaveSlot(name, folderPath, world, npcRoster);
    }

    public void SaveWorld(WorldSave world)
    {
        if (world == null)
            throw new ArgumentNullException(nameof(world));
        SaveJson.WriteAtomically(WorldPath, world.WriteTo);
        World = world;
    }

    public bool HasNpc(Guid id) => npcRoster.ContainsKey(RequireNpcId(id));

    public NpcSave LoadNpc(Guid id)
    {
        if (!npcRoster.TryGetValue(RequireNpcId(id), out NpcSave npc))
            throw new SaveDataException(NpcRosterPath, $"Save slot '{Name}' has no record for NPC {id}.");
        return npc;
    }

    public void SaveNpc(NpcSave npc)
    {
        if (npc == null)
            throw new ArgumentNullException(nameof(npc));
        SaveNpcs(new[] { npc });
    }

    public void SaveNpcs(IReadOnlyCollection<NpcSave> npcs)
    {
        if (npcs == null)
            throw new ArgumentNullException(nameof(npcs));
        if (npcs.Count == 0)
            throw new ArgumentException("SaveNpcs was given no NPCs.", nameof(npcs));
        var updated = new Dictionary<Guid, NpcSave>(npcRoster);
        var inThisBatch = new HashSet<Guid>();
        foreach (NpcSave npc in npcs)
        {
            if (npc == null)
                throw new ArgumentException("SaveNpcs was given a null NPC.", nameof(npcs));
            if (!inThisBatch.Add(npc.Id))
                throw new ArgumentException($"SaveNpcs was given NPC {npc.Id} more than once.", nameof(npcs));
            updated[npc.Id] = npc;
        }
        NpcRosterFile.Write(NpcRosterPath, updated);
        npcRoster = updated;
    }

    public IReadOnlyList<Guid> NpcIds() => npcRoster.Keys.OrderBy(id => id).ToList();

    private static Guid RequireNpcId(Guid id)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("NPC id cannot be the empty GUID.", nameof(id));
        return id;
    }
}
