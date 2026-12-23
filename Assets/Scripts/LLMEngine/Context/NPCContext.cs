using UnityEngine;
using LLama;
using LLama.Common;
using LLama.Transformers;
using System;
using System.Collections.Generic;

internal class NPCContext : NPCContext_intf
{
    public Guid NpcId { get; set; }
    public ChatHistory History { get; set; }
    public InteractiveExecutor Executor { get; set; }
    public ChatSession Session { get; set; }
    public InferenceParams InferenceParams { get; set; }
    public string SystemPrompt { get; set; }
    public NPCMemoryTrait MemoryTrait { get; }
    public GameTimestamp? LastConversationAt { get; set; }
    public MemoryDecayStage DecayStage { get; set; } = MemoryDecayStage.Fresh;
    public bool ConversationInFlight { get; set; }
    public string ConversationSummary { get; set; } = "";
    public List<string> RememberedFacts { get; } = new List<string>();
    public List<string> FadingKeywords { get; } = new List<string>();

    public NPCContext(Guid npcId, ChatHistory history, InteractiveExecutor executor, ChatSession session,  InferenceParams inferenceParams, string systemPrompt, NPCMemoryTrait memoryTrait)
    {
        NpcId = npcId;
        History = history;
        Executor = executor;
        Session = session;
        InferenceParams = inferenceParams;
        SystemPrompt = systemPrompt;
        MemoryTrait = memoryTrait ?? throw new ArgumentNullException(nameof(memoryTrait));
    }

    private void OnDestroy()
    {
        Close();
    }

    public void Close()
    {
        Executor?.Context?.Dispose();
        Session = null;
        Executor = null;
        History = null;
        ConversationSummary = "";
        RememberedFacts.Clear();
        FadingKeywords.Clear();
        Debug.Log("NPCContext closed for NPC ID: " + NpcId);
        LastConversationAt = null;
    }
}