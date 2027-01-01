using UnityEngine;
using LLama;
using LLama.Common;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

internal interface NPCContext_intf
{
    Guid NpcId { get; set; }
    string NpcName { get; }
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
    Task MemoryWork { get; set; }
    NPCPendingOpening PendingOpening { get; set; }

    public void Close();
}