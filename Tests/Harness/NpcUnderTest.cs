using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ReRightTests.Harness
{
    internal sealed class Interaction
    {
        internal NPCOpening Opening { get; }
        internal NPCOpeningKind Kind => Opening.Kind;
        internal bool IsRepeat => Opening.IsRepeat;
        internal string NpcLine => Opening.Text;

        internal Interaction(NPCOpening opening)
        {
            Opening = opening;
        }
    }

    internal sealed class NpcUnderTest
    {
        internal Guid Id { get; } = Guid.NewGuid();
        internal NPCProfile Profile { get; }
        internal List<string> Transcript { get; } = new List<string>();
        internal List<string> NpcLines { get; } = new List<string>();

        private NpcUnderTest(NPCProfile profile)
        {
            Profile = profile;
        }

        internal NPCContext_intf Memory => UnityLLMContextHasher.Instance.getNPCContext(Id);

        internal static NpcUnderTest Spawn(NPCProfile profile)
        {
            var npc = new NpcUnderTest(profile);
            string personality = profile.BuildSystemPrompt();
            GameWorld.Engine.CreateNPCContext(npc.Id, profile.DisplayName, personality, NPCMemoryTrait.FromGameMinutes(profile.MemoryHalfLifeGameMinutes));
            npc.Transcript.Add($"[{GameWorld.Clock.Now}] spawned {profile.DisplayName} (half-life {profile.MemoryHalfLifeGameMinutes} game min)");
            return npc;
        }

        internal async Task<Interaction> Interact()
        {
            NPCOpening opening = await GameWorld.Engine.openConversationWithContext(new NPCOpeningRequest(Id, GameWorld.Clock.Now));
            string repeat = opening.IsRepeat ? ", repeated" : "";
            Transcript.Add($"[{GameWorld.Clock.Now}] (walks up: {opening.Kind}{repeat}) {Profile.DisplayName}: {opening.Text}");
            if (!opening.IsRepeat) NpcLines.Add(opening.Text);
            return new Interaction(opening);
        }

        internal async Task<NPCReply> Say(string playerMessage)
        {
            Transcript.Add($"[{GameWorld.Clock.Now}] Player: {playerMessage}");
            NPCReply reply = await GameWorld.Engine.talk2LLMWithContext(new NPCRequest(Id, playerMessage, GameWorld.Clock.Now));
            Transcript.Add($"[{GameWorld.Clock.Now}] {Profile.DisplayName}: {reply.Text}");
            NpcLines.Add(reply.Text);
            return reply;
        }

        internal async Task SettleMemory()
        {
            Task work = Memory.MemoryWork;
            if (work == null) return;
            await work;
            Note($"memory now {Memory.DecayStage}; summary: {(Memory.ConversationSummary.Length == 0 ? "(none)" : Memory.ConversationSummary)}");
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
