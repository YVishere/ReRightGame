using UnityEngine;
using LLama;
using LLama.Common;
using System;
using System.Collections.Generic;
using UnityEditor;

public interface NPCContext_intf
{
    GUID NpcId { get; set; }
    ChatHistory History { get; set; }
    InteractiveExecutor Executor { get; set; }
    ChatSession Session { get; set; }
    InferenceParams InferenceParams { get; set; }
    string SystemPrompt { get; set; }
    DateTime LastAccessed { get; set; }
    string ConversationSummary { get; set; }
    List<string> RememberedFacts { get; }
    List<string> FadingKeywords { get; }

    public void Close();
}