using System;
using System.Threading.Tasks;

public interface LLMEngine_intf
{
    void CreateNPCContext(Guid npcId, string npcName, string systemPrompt, NPCMemoryTrait memoryTrait);
    bool containsNPC(Guid npcId);
    Task<NPCOpening> openConversationWithContext(NPCOpeningRequest request);
    Task<NPCReply> talk2LLMWithContext(NPCRequest request);
    void ApplyMemoryDecay(GameTimestamp now);
    bool CanResumeConversation(Guid npcId, GameTimestamp now);
    void CloseNPCContext(Guid npcId);
}
