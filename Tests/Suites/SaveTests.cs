using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ReRightTests.Harness;

namespace ReRightTests.Suites
{
    internal static class SaveTests
    {
        private static readonly DateTime createdUtc = new DateTime(2027, 1, 1, 9, 30, 0, DateTimeKind.Utc);
        private static readonly GameTimestamp dayOneMorning = GameTimestamp.FromDayHourMinuteSecond(1, 8, 0, 0);

        internal static IEnumerable<UnitTest> All()
        {
            yield return new UnitTest("persistent_id_parse_rejects_missing_or_malformed_ids", () =>
            {
                Guid id = Guid.NewGuid();
                Check.Equal(id, PersistentId.Parse(id.ToString("D"), "NPC 'Mira'"), "a GUID string parses");
                Check.True(Check.Throws<InvalidOperationException>(() => PersistentId.Parse("", "NPC 'Mira'"), "blank id").Message.Contains("NPC 'Mira'"), "the error names the owner");
                Check.Throws<InvalidOperationException>(() => PersistentId.Parse("mira-01", "NPC 'Mira'"), "not a GUID");
                Check.Throws<InvalidOperationException>(() => PersistentId.Parse(Guid.Empty.ToString("D"), "NPC 'Mira'"), "empty GUID");
            });

            yield return new UnitTest("persistent_id_registry_rejects_duplicates_and_releases", () =>
            {
                Guid id = Guid.NewGuid();
                PersistentIdRegistry.Claim(id, "NPC 'Mira'");
                string duplicate = Check.Throws<InvalidOperationException>(() => PersistentIdRegistry.Claim(id, "NPC 'Mira (1)'"), "a duplicated NPC claims the same id").Message;
                Check.True(duplicate.Contains("NPC 'Mira'") && duplicate.Contains("NPC 'Mira (1)'"), "the error names both NPCs: " + duplicate);
                Check.Throws<InvalidOperationException>(() => PersistentIdRegistry.Release(id, "NPC 'Tobin'"), "releasing someone else's id");
                PersistentIdRegistry.Release(id, "NPC 'Mira'");
                Check.True(!PersistentIdRegistry.IsClaimed(id), "released");
                Check.Throws<InvalidOperationException>(() => PersistentIdRegistry.Release(id, "NPC 'Mira'"), "releasing twice");
                PersistentIdRegistry.Claim(id, "NPC 'Mira'");
                PersistentIdRegistry.Release(id, "NPC 'Mira'");
            });

            yield return new UnitTest("save_new_game_then_continue_round_trips_world_and_npcs", () => WithSaveRoot(root =>
            {
                SaveStore store = new SaveStore(root);
                Check.True(!store.SlotExists("dev"), "no slot yet");
                SaveSlot created = store.CreateNewGame("dev", createdUtc, dayOneMorning);
                NpcSave mira = new NpcSave(Guid.NewGuid(), "Mira", "You are a retired mapmaker who says \"aye\" and loves the café.\nSecond line.", 240);
                NpcSave tobin = new NpcSave(Guid.NewGuid(), "Tobin", "You are a fisherman.", 30);
                created.SaveNpc(mira);
                created.SaveNpc(tobin);
                created.SaveWorld(created.World.At(GameTimestamp.FromDayHourMinuteSecond(2, 13, 45, 10)));

                SaveSlot continued = new SaveStore(root).Continue("dev");
                Check.Equal(createdUtc, continued.World.CreatedUtc, "creation time");
                Check.Equal(GameTimestamp.FromDayHourMinuteSecond(2, 13, 45, 10), continued.World.GameTime, "saved game time");
                Check.Equal(2, continued.NpcIds().Count, "two NPC records");
                Check.True(continued.HasNpc(mira.Id) && continued.HasNpc(tobin.Id), "both NPCs found by id");
                NpcSave loaded = continued.LoadNpc(mira.Id);
                Check.Equal(mira.DisplayName, loaded.DisplayName, "display name");
                Check.Equal(mira.Persona, loaded.Persona, "persona with quotes, accents and a newline");
                Check.Equal(240, loaded.MemoryHalfLifeGameMinutes, "half-life");
                Check.True(Directory.GetFiles(root, "*.partial", SearchOption.AllDirectories).Length == 0, "no partial files left behind");
                Check.Equal("dev", store.SlotNames().Single(), "slot listed");
            }));

            yield return new UnitTest("save_npc_overwrite_keeps_one_record", () => WithSaveRoot(root =>
            {
                SaveSlot slot = new SaveStore(root).CreateNewGame("dev", createdUtc, dayOneMorning);
                Guid id = Guid.NewGuid();
                slot.SaveNpc(new NpcSave(id, "Mira", "First persona.", 240));
                slot.SaveNpc(new NpcSave(id, "Mira", "Second persona.", 120));
                Check.Equal(1, slot.NpcIds().Count, "one record per NPC");
                Check.Equal("Second persona.", slot.LoadNpc(id).Persona, "latest save wins");
            }));

            yield return new UnitTest("save_slot_rules_are_enforced", () => WithSaveRoot(root =>
            {
                SaveStore store = new SaveStore(root);
                store.CreateNewGame("dev", createdUtc, dayOneMorning);
                Check.Throws<InvalidOperationException>(() => store.CreateNewGame("dev", createdUtc, dayOneMorning), "new game over an existing slot");
                Check.Throws<InvalidOperationException>(() => store.Continue("missing"), "continuing a slot that does not exist");
                Check.Throws<ArgumentException>(() => store.SlotExists("../escape"), "path characters in the slot name");
                Check.Throws<ArgumentException>(() => store.SlotExists(" "), "blank slot name");
                Check.Throws<ArgumentException>(() => store.SlotExists(new string('a', SaveStore.MaxSlotNameLength + 1)), "slot name too long");
                Check.Throws<ArgumentException>(() => new SaveStore("relative/saves"), "relative save root");
                Check.Throws<ArgumentException>(() => new WorldSave(DateTime.Now, dayOneMorning), "local creation time");
                Check.Throws<ArgumentOutOfRangeException>(() => new NpcSave(Guid.NewGuid(), "Mira", "Persona.", 0), "zero half-life");
                Check.Throws<ArgumentException>(() => new NpcSave(Guid.Empty, "Mira", "Persona.", 240), "empty id");
                SaveSlot slot = store.Continue("dev");
                Check.Throws<SaveDataException>(() => slot.LoadNpc(Guid.NewGuid()), "loading an NPC the save never met");
            }));

            yield return new UnitTest("save_files_that_were_tampered_with_are_rejected", () => WithSaveRoot(root =>
            {
                SaveStore store = new SaveStore(root);
                SaveSlot slot = store.CreateNewGame("dev", createdUtc, dayOneMorning);
                Guid id = Guid.NewGuid();
                slot.SaveNpc(new NpcSave(id, "Mira", "Persona.", 240));
                string npcPath = Path.Combine(slot.FolderPath, "npcs", id.ToString("D") + ".json");
                string worldPath = Path.Combine(slot.FolderPath, "world.json");
                string goodNpc = File.ReadAllText(npcPath);
                string goodWorld = File.ReadAllText(worldPath);

                ExpectRejected(slot, id, npcPath, goodNpc.Replace("\"persona\"", "\"personality\""), "missing persona", "persona");
                ExpectRejected(slot, id, npcPath, goodNpc.Replace("\"format_version\": 1", "\"format_version\": 2"), "newer format version", "version is 2");
                ExpectRejected(slot, id, npcPath, goodNpc.Replace(": 240", ": \"240\""), "half-life written as text", "memory_half_life_game_minutes");
                ExpectRejected(slot, id, npcPath, goodNpc.Replace(": 240", ": -5"), "negative half-life", "positive");
                ExpectRejected(slot, id, npcPath, goodNpc.Replace("\"Mira\"", "\"  \""), "blank display name", "display_name");
                ExpectRejected(slot, id, npcPath, goodNpc.Replace(id.ToString("D"), Guid.NewGuid().ToString("D")), "record of another NPC", "holds the record");
                ExpectRejected(slot, id, npcPath, goodNpc.TrimEnd().TrimEnd('}'), "truncated file", "not valid JSON");
                ExpectRejected(slot, id, npcPath, "[]", "array instead of object", "JSON object");

                File.WriteAllText(worldPath, goodWorld.Replace("Z\"", "\""));
                Check.Throws<SaveDataException>(() => store.Continue("dev"), "world creation time without UTC marker");
                File.WriteAllText(worldPath, goodWorld.Replace("\"game_time_seconds\"", "\"clock\""));
                Check.Throws<SaveDataException>(() => store.Continue("dev"), "world missing game time");
                File.Delete(worldPath);
                Check.Throws<SaveDataException>(() => store.Continue("dev"), "slot folder without world.json");
                Check.True(!store.SlotNames().Contains("dev"), "a slot without world.json is not listed");
                File.WriteAllText(worldPath, goodWorld);
                File.WriteAllText(Path.Combine(slot.FolderPath, "npcs", "mira.json"), goodNpc);
                Check.Throws<SaveDataException>(() => store.Continue("dev").NpcIds(), "NPC file not named by GUID");
            }));
        }

        private static void ExpectRejected(SaveSlot slot, Guid id, string npcPath, string content, string what, string messageShouldMention)
        {
            File.WriteAllText(npcPath, content);
            SaveDataException thrown = Check.Throws<SaveDataException>(() => slot.LoadNpc(id), what);
            Check.True(thrown.Message.Contains(messageShouldMention), $"{what}: the error should mention '{messageShouldMention}': {thrown.Message}");
            Check.Equal(npcPath, thrown.FilePath, what + " names the file");
        }

        private static void WithSaveRoot(Action<string> body)
        {
            string root = Path.Combine(Path.GetTempPath(), "ReRightTests-saves-" + Guid.NewGuid().ToString("N"));
            try
            {
                body(root);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }
        }
    }
}
