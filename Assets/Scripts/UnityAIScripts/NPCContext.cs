using UnityEngine;
using LLama;
using LLama.Common;
using LLama.Transformers;
using System;
using System.Collections.Generic;
using UnityEditor;

public class NPCContext : NPCContext_intf
{
    public GUID NpcId { get; set; }
    public ChatHistory History { get; set; }
    public InteractiveExecutor Executor { get; set; }
    public ChatSession Session { get; set; }
    public InferenceParams InferenceParams { get; set; }
    public string SystemPrompt { get; set; }
    public DateTime LastAccessed { get; set; }
    public string ConversationSummary { get; set; } = "";
    public List<string> RememberedFacts { get; } = new List<string>();
    public List<string> FadingKeywords { get; } = new List<string>();

    public NPCContext(GUID npcId, ChatHistory history, InteractiveExecutor executor, ChatSession session,  InferenceParams inferenceParams, string systemPrompt)
    {
        NpcId = npcId;
        History = history;
        Executor = executor;
        Session = session;
        InferenceParams = inferenceParams;
        SystemPrompt = systemPrompt;
        LastAccessed = DateTime.Now;
    }

    public void updateNPC()
    {
        LastAccessed = DateTime.Now;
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
        LastAccessed = DateTime.MinValue;
    }
}