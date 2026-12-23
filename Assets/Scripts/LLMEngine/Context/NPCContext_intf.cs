using UnityEngine;
using LLama;
using LLama.Common;
using System;
using System.Collections.Generic;

internal interface NPCContext_intf
{
    Guid NpcId { get; set; }
    ChatHistory History { get; set; }
    InteractiveExecutor Executor { get; set; }
    ChatSession Session { get; set; }
    InferenceParams InferenceParams { get; set; }
    string SystemPrompt { get; set; }
    NPCMemoryTrait MemoryTrait { get; }
    GameTimestamp? LastConversationAt { get; set; }
    MemoryDecayStage DecayStage { get; set; }
    bool ConversationInFlight { get; set; }
    string ConversationSummary { get; set; }
    List<string> RememberedFacts { get; }
    List<string> FadingKeywords { get; }

    public void Close();
}