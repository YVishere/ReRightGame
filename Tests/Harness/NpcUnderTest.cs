using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ReRightTests.Harness
{
    internal sealed class Interaction
    {
        internal bool Resumed { get; }
        internal string NpcLine { get; }
        internal NPCReply Reply { get; }

        internal Interaction(bool resumed, string npcLine, NPCReply reply)
        {
            Resumed = resumed;
            NpcLine = npcLine;
            Reply = reply;
        }
    }

    internal sealed class NpcUnderTest
    {
        private string lastNpcLine;

        internal Guid Id { get; } = Guid.NewGuid();
        internal NPCProfile Profile { get; }
        internal List<string> Transcript { get; } = new List<string>();

        private NpcUnderTest(NPCProfile profile)
        {
            Profile = profile;
        }

        internal NPCContext_intf Memory => UnityLLMContextHasher.Instance.getNPCContext(Id);

        internal static NpcUnderTest Spawn(NPCProfile profile)
        {
            var npc = new NpcUnderTest(profile);
            string personality = profile.BuildSystemPrompt();
            GameWorld.Engine.CreateNPCContext(npc.Id, personality, NPCMemoryTrait.FromGameMinutes(profile.MemoryHalfLifeGameMinutes));
            npc.Transcript.Add($"[{GameWorld.Clock.Now}] spawned {profile.DisplayName} (half-life {profile.MemoryHalfLifeGameMinutes} game min)");
            return npc;
        }

        internal async Task<Interaction> Interact()
        {
            if (GameWorld.Engine.CanResumeConversation(Id, GameWorld.Clock.Now))
            {
                Transcript.Add($"[{GameWorld.Clock.Now}] (resumed) {Profile.DisplayName}: {lastNpcLine}");
                return new Interaction(true, lastNpcLine, null);
            }
            NPCReply greeting = await Say(constData._NPC_CONVERSATION_OPENER);
            return new Interaction(false, greeting.Text, greeting);
        }

        internal async Task<NPCReply> Say(string playerMessage)
        {
            Transcript.Add($"[{GameWorld.Clock.Now}] Player: {playerMessage}");
            NPCReply reply = await GameWorld.Engine.talk2LLMWithContext(new NPCRequest(Id, playerMessage, GameWorld.Clock.Now));
            lastNpcLine = reply.Text;
            Transcript.Add($"[{GameWorld.Clock.Now}] {Profile.DisplayName}: {reply.Text}");
            return reply;
        }

        internal void Note(string line)
        {
            Transcript.Add($"[{GameWorld.Clock.Now}] -- {line}");
        }

        internal void Despawn()
        {
            if (GameWorld.Engine.containsNPC(Id)) GameWorld.Engine.CloseNPCContext(Id);
        }
    }
}
