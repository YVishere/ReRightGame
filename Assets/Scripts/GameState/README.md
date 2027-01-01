# GameState - Game-Wide State Objects

This directory holds game-wide state that other systems read, compiled as its own assembly (`GameState.asmdef`, auto-referenced by Assembly-CSharp and referenced by `LLMEngine`). It has no UI and no dependency on any other game script.

## Core Components

### GameClock.cs
**In-game clock** that other systems stamp their metadata with.

- **`GameClock` (MonoBehaviour, singleton)**
  - `Instance` throws `InvalidOperationException` if no `GameClock` component has woken up in the scene.
  - Inspector: `startDay` (1-based), `startHour`, `startMinute`, `gameSecondsPerRealSecond` (must be positive; `Awake` throws otherwise).
  - Advances in `Update` by `Time.deltaTime * gameSecondsPerRealSecond`, so it pauses with `Time.timeScale = 0`.
  - `Now` returns the current `GameTimestamp`, truncated to whole seconds.
  - `OnGameMinutePassed(GameTimestamp now)` fires once per frame in which the game minute changes.
  - `AdvanceBy(long gameSeconds)` jumps forward (throws `ArgumentOutOfRangeException` unless positive) and fires `OnGameMinutePassed` once with the new time, so the memory sweep sees the jump.
  - `Paused` / `SetPaused(bool)` stop `Update` from advancing time; `AdvanceBy` still works while paused.

### GameClockDebugKeys.cs
**Debug keybinds for the clock**, for testing memory decay without waiting.
- Inspector keys: `togglePauseKey` (F5), `advanceMinuteKey` (F6), `advanceHourKey` (F7), `advanceDayKey` (F8).
- Each press logs `GameClock <action> -> Day N HH:MM`.
- Active only when `Debug.isDebugBuild` (Editor and development builds); in release builds it logs once and disables itself.
- Uses `GameClock.Instance`, so it needs a `GameClock` in the scene.
- **`GameTimestamp` (readonly struct)**
  - Stores `TotalSeconds` since Day 1 00:00:00 (seconds precision); negative values throw.
  - `Day`, `Hour`, `Minute`, `Second`, `TotalMinutes`.
  - `FromDayHourMinuteSecond(...)` validates each field.
  - `SecondsSince(earlier)` throws if `earlier` is later.
  - `ToMinutePrecisionString()` → `Day 3 14:05` (for a future UI); `ToString()` includes seconds.
  - Equality, ordering and comparison operators.

### PersistentId.cs
**Ids that stay the same across runs and save files.**
- `PersistentId.Parse(raw, owner)` turns a saved id string into a `Guid`. It throws `InvalidOperationException` naming the owner if the id is blank, not a GUID, or the empty GUID.
- `PersistentIdRegistry.Claim(id, owner)` throws if another object already holds the id, naming both (duplicating an object in the Editor copies its id). `Release(id, owner)` throws if the id is unclaimed or held by someone else. `IsClaimed(id)`.

### Saves/ (save store, #24)
**Per-save-slot JSON files.** Plain .NET, no Unity calls: the game passes the root folder in (intended: `Application.persistentDataPath/saves`).

```
<root>/<slot>/world.json   format_version, created_utc, game_time_seconds
<root>/<slot>/npcs.json    format_version, npcs: [ { id, display_name, persona, memory_half_life_game_minutes }, ... ]
```

A slot is always two files, however many NPCs it holds. `npcs.json` is read once when the slot opens and kept in memory. Every save rewrites the whole file, ordered by id so diffs stay stable. Profiles are about 1 KB each, so even a few hundred NPCs make a file well under a megabyte.

- **`SaveStore(rootPath)`**: the root must be absolute.
  - `CreateNewGame(slot, createdUtc, startsAt)` throws if the slot folder already exists.
  - `Continue(slot)` throws if it does not exist.
  - `SlotExists`, `SlotNames()` (only folders with a `world.json`).
  - Slot names: letters, digits, `-`, `_`, at most 40 characters.
- **`SaveSlot`**:
  - `World`, `SaveWorld(WorldSave)`.
  - `HasNpc(id)`, `LoadNpc(id)` (throws `SaveDataException` if the slot has no record), `NpcIds()`: served from the roster loaded at open.
  - `SaveNpc(NpcSave)` adds or replaces one record and rewrites `npcs.json`.
  - `SaveNpcs(npcs)` does the same for a batch in one write (use it at new game). An empty batch, a null entry or the same id twice throws `ArgumentException` and changes nothing.
- **`WorldSave(createdUtc, gameTime)`**: creation time must be UTC; `At(gameTime)` returns a copy at a new game time.
- **`NpcSave(id, displayName, persona, memoryHalfLifeGameMinutes)`**: the profile record #23 will fill; validates like `NPCProfile.Validate`.
- **Reading is strict** (`SaveJson`). Each of these throws `SaveDataException` with the file path:
  - a missing or unknown field, a wrong JSON type, or a blank string;
  - a negative or zero number where it must be positive;
  - a format version other than this build's;
  - a non-UTC timestamp;
  - two NPC records with the same id, an NPC record that is not a JSON object, or malformed JSON.

  Errors inside the roster start with `NPC record <index>:` so the broken entry can be found (`SaveDataException.Reason` holds the message without the path).

  Nothing is defaulted.
- **Writing is atomic**: each file is written to `<file>.partial`, then swapped in with `File.Replace`/`File.Move`, so a crash mid-write leaves the previous file intact.
- Not wired into the game yet: the new-game flow (#23 step 5) will create and continue slots. NPC memory state is not saved yet.

## Current Consumers
- `NPC/LLM_NPCController.getDialog` stamps every `NPCRequest` with `GameClock.Instance.Now`.
- The LLM engine stores each NPC's `LastConversationAt` from that stamp and uses it for memory decay.
- `GameController` subscribes to `OnGameMinutePassed` and calls `UnityLLM.Instance.ApplyMemoryDecay(now)`.
- `NPC/NPCController` parses its saved `persistentId` with `PersistentId.Parse` and claims it in `PersistentIdRegistry`.
- `UI/GameClockDisplay` subscribes to `OnGameMinutePassed` and shows `ToMinutePrecisionString()` in the top-right corner.

## Testing Outside Unity
`Tests/` at the repository root compiles `GameClock.cs`, `PersistentId.cs` and `Saves/`. It drives the clock with `AdvanceBy` and tests the store in temporary folders (`Suites/SaveTests.cs`); see `Tests/README.md`.

## Scene Setup
Add one `GameClock` component to a persistent GameObject in the scene (for example the one holding `GameController`).

Optionally add `GameClockDebugKeys` to the same GameObject for F5-F8 time controls.
