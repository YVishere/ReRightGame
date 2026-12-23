using System;
using System.Collections.Generic;
using UnityEngine;

public class UnityLLMContextHasher : MonoBehaviour
{
    private readonly Dictionary<Guid, NPCContext_intf> npcContext = new Dictionary<Guid, NPCContext_intf>();
    private static UnityLLMContextHasher instance;
    internal static UnityLLMContextHasher Instance => instance is not null
        ? instance
        : throw new LLMEngineException(LLMFailure.EngineNotInScene, "No UnityLLMContextHasher component has woken up in the scene.");

    internal bool contextsReleasedOnQuit { get; private set; }

    public void Awake()
    {
        instance = this;
        contextsReleasedOnQuit = false;
    }

    internal bool containsNPC(Guid npcID)
    {
        return npcContext.ContainsKey(npcID);
    }

    internal NPCContext_intf getNPCContext(Guid npcID)
    {
        if (!npcContext.TryGetValue(npcID, out NPCContext_intf context))
            throw new LLMEngineException(LLMFailure.ContextNotFound, "No context is hashed for this NPC.", npcID);
        return context;
    }

    internal void HashNPC(Guid npcID, NPCContext_intf npcContextEntry)
    {
        if (contextsReleasedOnQuit)
            throw new LLMEngineException(LLMFailure.EngineShuttingDown, "Contexts were already released for application quit.", npcID);
        if (containsNPC(npcID))
            throw new LLMEngineException(LLMFailure.ContextAlreadyExists, "A context is already hashed for this NPC.", npcID);

        npcContext[npcID] = npcContextEntry;
        Debug.Log("Hashing NPC with ID: " + npcID);
        Debug.Log("Client hashed with NPC context: " + npcContextEntry.SystemPrompt);
    }

    internal NPCContext_intf removeNPC(Guid npcID)
    {
        NPCContext_intf context = getNPCContext(npcID);
        npcContext.Remove(npcID);
        return context;
    }

    internal void ApplyMemoryDecay(GameTimestamp now)
    {
        foreach (NPCContext_intf context in npcContext.Values)
        {
            if (context.ConversationInFlight) continue;
            NPCMemoryDecay.ApplyDecayThatNeedsNoInference(context, now);
        }
    }

    private void displayHashedNPCs()
    {
        foreach (KeyValuePair<Guid, NPCContext_intf> kvp in npcContext)
        {
            Debug.Log("Key: " + kvp.Key + " Value: " + kvp.Value.SystemPrompt);
        }
    }

    void OnApplicationQuit()
    {
        foreach (KeyValuePair<Guid, NPCContext_intf> kvp in npcContext)
        {
            kvp.Value.Close();
        }
        npcContext.Clear();
        contextsReleasedOnQuit = true;
        Debug.Log("Hasher cleared");
    }
}
