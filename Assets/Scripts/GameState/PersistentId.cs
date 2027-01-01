using System;
using System.Collections.Generic;

public static class PersistentId
{
    public static Guid Parse(string raw, string owner)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException($"{owner} has no persistent id. Select it in the Editor so one is assigned, or use its 'Regenerate persistent id' context menu.");
        if (!Guid.TryParseExact(raw, "D", out Guid id))
            throw new InvalidOperationException($"{owner} has a persistent id that is not a GUID: '{raw}'.");
        if (id == Guid.Empty)
            throw new InvalidOperationException($"{owner} has the empty GUID as its persistent id.");
        return id;
    }
}

public static class PersistentIdRegistry
{
    private static readonly Dictionary<Guid, string> owners = new Dictionary<Guid, string>();

    public static void Claim(Guid id, string owner)
    {
        if (owners.TryGetValue(id, out string existingOwner))
            throw new InvalidOperationException($"{owner} and {existingOwner} share the persistent id {id}. Duplicated objects copy their id: use 'Regenerate persistent id' on the copy.");
        owners.Add(id, owner);
    }

    public static void Release(Guid id, string owner)
    {
        if (!owners.TryGetValue(id, out string existingOwner))
            throw new InvalidOperationException($"{owner} released persistent id {id}, which nothing had claimed.");
        if (existingOwner != owner)
            throw new InvalidOperationException($"{owner} released persistent id {id}, which belongs to {existingOwner}.");
        owners.Remove(id);
    }

    public static bool IsClaimed(Guid id) => owners.ContainsKey(id);
}
