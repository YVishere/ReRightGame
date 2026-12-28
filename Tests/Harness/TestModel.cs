using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ReRightTests.Harness
{
    internal sealed class UnitTest
    {
        internal string Name { get; }
        internal Action Body { get; }

        internal UnitTest(string name, Action body)
        {
            Name = name;
            Body = body;
        }
    }

    internal sealed class LlmScenario
    {
        internal string Name { get; }
        internal string Purpose { get; }
        internal double RequiredPassRate { get; }
        internal string KnownIssue { get; }
        internal Func<ScenarioRun, Task> Body { get; }

        internal LlmScenario(string name, string purpose, Func<ScenarioRun, Task> body, double requiredPassRate = 2.0 / 3.0, string knownIssue = null)
        {
            Name = name;
            Purpose = purpose;
            Body = body;
            RequiredPassRate = requiredPassRate;
            KnownIssue = knownIssue;
        }
    }

    internal sealed class ScenarioRun
    {
        private readonly List<NpcUnderTest> spawned = new List<NpcUnderTest>();

        internal ReplyExpectations Expect { get; } = new ReplyExpectations();
        internal IReadOnlyList<NpcUnderTest> Npcs => spawned;

        internal NpcUnderTest Spawn(NPCProfile profile)
        {
            NpcUnderTest npc = NpcUnderTest.Spawn(profile);
            spawned.Add(npc);
            return npc;
        }

        internal void DespawnAll()
        {
            foreach (NpcUnderTest npc in spawned) npc.Despawn();
        }
    }
}
