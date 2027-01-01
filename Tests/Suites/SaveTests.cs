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
                Check.Equal("npcs.json,world.json", string.Join(",", Directory.GetFiles(continued.FolderPath, "*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal)), "a slot is exactly two files however many NPCs it holds");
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
                Check.Equal("Second persona.", new SaveStore(root).Continue("dev").LoadNpc(id).Persona, "latest save wins on disk");
            }));

            yield return new UnitTest("save_npcs_batch_writes_one_roster_and_rejects_bad_batches", () => WithSaveRoot(root =>
            {
                SaveStore store = new SaveStore(root);
                SaveSlot slot = store.CreateNewGame("dev", createdUtc, dayOneMorning);
                List<NpcSave> village = Enumerable.Range(1, 300).Select(number => new NpcSave(Guid.NewGuid(), "Villager " + number, "You are villager number " + number + ".", 30 + number)).ToList();
                slot.SaveNpcs(village);
                SaveSlot continued = store.Continue("dev");
                Check.Equal(300, continued.NpcIds().Count, "all 300 NPCs saved in one roster");
                Check.Equal("Villager 123", continued.LoadNpc(village[122].Id).DisplayName, "any NPC found by id");
                Check.Equal(2, Directory.GetFiles(slot.FolderPath, "*", SearchOption.AllDirectories).Length, "still two files");

                string rosterBefore = File.ReadAllText(Path.Combine(slot.FolderPath, "npcs.json"));
                NpcSave renamed = new NpcSave(village[0].Id, "Renamed", "Changed.", 60);
                Check.Throws<ArgumentException>(() => slot.SaveNpcs(new[] { renamed, renamed }), "the same NPC twice in one batch");
                Check.Throws<ArgumentException>(() => slot.SaveNpcs(new NpcSave[] { renamed, null }), "a null NPC in the batch");
                Check.Throws<ArgumentException>(() => slot.SaveNpcs(new NpcSave[0]), "an empty batch");
                Check.Equal(rosterBefore, File.ReadAllText(Path.Combine(slot.FolderPath, "npcs.json")), "a rejected batch leaves the file untouched");
                Check.Equal("Villager 1", slot.LoadNpc(village[0].Id).DisplayName, "a rejected batch leaves the loaded roster untouched");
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
                Guid miraId = Guid.NewGuid();
                Guid tobinId = Guid.NewGuid();
                slot.SaveNpcs(new[] { new NpcSave(miraId, "Mira", "Persona.", 240), new NpcSave(tobinId, "Tobin", "Persona.", 30) });
                string rosterPath = Path.Combine(slot.FolderPath, "npcs.json");
                string worldPath = Path.Combine(slot.FolderPath, "world.json");
                string goodRoster = File.ReadAllText(rosterPath);
                string goodWorld = File.ReadAllText(worldPath);

                ExpectRejected(store, rosterPath, goodRoster, goodRoster.Replace("\"persona\"", "\"personality\""), "missing persona", "NPC record 0: Save file is missing persona");
                ExpectRejected(store, rosterPath, goodRoster, goodRoster.Replace("\"format_version\": 1", "\"format_version\": 2"), "newer format version", "version is 2");
                ExpectRejected(store, rosterPath, goodRoster, goodRoster.Replace(": 240", ": \"240\""), "half-life written as text", "memory_half_life_game_minutes");
                ExpectRejected(store, rosterPath, goodRoster, goodRoster.Replace(": 240", ": -5"), "negative half-life", "positive");
                ExpectRejected(store, rosterPath, goodRoster, goodRoster.Replace("\"Mira\"", "\"  \""), "blank display name", "display_name");
                ExpectRejected(store, rosterPath, goodRoster, goodRoster.Replace(tobinId.ToString("D"), miraId.ToString("D")), "two records with one id", "repeats id");
                ExpectRejected(store, rosterPath, goodRoster, goodRoster.Replace("\"npcs\"", "\"people\""), "roster list renamed", "npcs");
                ExpectRejected(store, rosterPath, goodRoster, "{\"format_version\": 1, \"npcs\": [42]}", "number instead of an NPC record", "NPC record 0 should be a JSON object");
                ExpectRejected(store, rosterPath, goodRoster, "{\"format_version\": 1, \"npcs\": {}}", "object instead of a list", "npcs should be a Array");
                ExpectRejected(store, rosterPath, goodRoster, goodRoster.TrimEnd().TrimEnd('}'), "truncated file", "not valid JSON");
                ExpectRejected(store, rosterPath, goodRoster, "[]", "array instead of object", "JSON object");
                File.Delete(rosterPath);
                Check.Equal(rosterPath, Check.Throws<SaveDataException>(() => store.Continue("dev"), "slot without npcs.json").FilePath, "missing roster names the file");
                File.WriteAllText(rosterPath, goodRoster);

                File.WriteAllText(worldPath, goodWorld.Replace("Z\"", "\""));
                Check.Throws<SaveDataException>(() => store.Continue("dev"), "world creation time without UTC marker");
                File.WriteAllText(worldPath, goodWorld.Replace("\"game_time_seconds\"", "\"clock\""));
                Check.Throws<SaveDataException>(() => store.Continue("dev"), "world missing game time");
                File.Delete(worldPath);
                Check.Throws<SaveDataException>(() => store.Continue("dev"), "slot folder without world.json");
                Check.True(!store.SlotNames().Contains("dev"), "a slot without world.json is not listed");
                File.WriteAllText(worldPath, goodWorld);
                Check.Equal(2, store.Continue("dev").NpcIds().Count, "restored files load again");
            }));
        }

        private static void ExpectRejected(SaveStore store, string rosterPath, string goodRoster, string content, string what, string messageShouldMention)
        {
            File.WriteAllText(rosterPath, content);
            SaveDataException thrown = Check.Throws<SaveDataException>(() => store.Continue("dev"), what);
            Check.True(thrown.Message.Contains(messageShouldMention), $"{what}: the error should mention '{messageShouldMention}': {thrown.Message}");
            Check.Equal(rosterPath, thrown.FilePath, what + " names the file");
            File.WriteAllText(rosterPath, goodRoster);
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
