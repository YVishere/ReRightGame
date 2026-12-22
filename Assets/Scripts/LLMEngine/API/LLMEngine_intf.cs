using System;
using System.Threading.Tasks;

public interface LLMEngine_intf
{
    void CreateNPCContext(Guid npcId, string systemPrompt);
    bool containsNPC(Guid npcId);
    Task<NPCReply> talk2LLMWithContext(NPCRequest request);
    void CloseNPCContext(Guid npcId);
}
