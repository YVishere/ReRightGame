# GameState System Logging File

This file is used by agentic models to log analysis, observations, and insights about the game-wide state objects (game clock and related metadata).

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects the game state systems
- **Recommendations**: Suggested improvements or changes

---

## 2027-01-01 - Claude Code (Opus 5.5) - Persistent ids and save store (#24)

**Component:** PersistentId.cs, Saves/ (SaveStore, SaveSlot, WorldSave, NpcSave, SaveJson, SaveDataException)

**Observation:** NPC ids were `Guid.NewGuid()` each run, so nothing could be saved per NPC. #23 (generated profiles, per save file) needs stable ids and a store.

**Changes Made:**
- `PersistentId.Parse` and `PersistentIdRegistry` (duplicate ids throw, naming both owners).
- JSON save store, one folder per slot: `world.json` and `npcs/<guid>.json`.
  - Written with `Utf8JsonWriter`, read with `JsonDocument`, no reflection serializer.
  - Strict validation: no defaults, format version checked, every error names the file.
  - Atomic writes.

**Impact:** 6 new unit tests in `Tests/Suites/SaveTests.cs`; the unit suite is 37/37. The store has no in-game caller yet.

**Recommendations:** Wire slot creation into the new-game flow with #23. Save NPC memory state (history, notes, facts, last conversation time) next to the profile as a later format version.

## 2026-12-28 - Claude Code (Opus 5.5) - Clock jumps and debug keybinds

### Component: GameClock.cs, GameClockDebugKeys.cs (NEW)
**Changes Made**:
- `GameClock.AdvanceBy(long gameSeconds)` (positive only, fires `OnGameMinutePassed` once) and `Paused`/`SetPaused`.
- `GameClockDebugKeys`: F5 pause/resume, F6 +1 minute, F7 +1 hour, F8 +1 day; development builds only.

**Impact**: Memory decay stages can be reached in seconds in the Editor and in the `Tests/` harness.

**Recommendations**: Add `GameClockDebugKeys` next to `GameClock` in the scene.

## 2026-12-23 - Claude Code (Opus 5.5) - GameClock created

### Component: GameClock.cs, GameState.asmdef (NEW)
**Observation**: NPC memory decay (#6/#7) needs game time rather than wall-clock time, so forgetting is tunable and pauses with the game.

**Changes Made**:
- `GameTimestamp` readonly struct: seconds-precision game time, field accessors, validated factory, `SecondsSince`, `ToMinutePrecisionString()`, comparison operators.
- `GameClock` MonoBehaviour singleton: inspector start day/hour/minute and `gameSecondsPerRealSecond`, `Now`, `OnGameMinutePassed`.
- Own assembly so `LLMEngine` can use `GameTimestamp` without depending on Assembly-CSharp.

**Impact**: NPCs stamp conversations with game time; the engine stores it as `LastConversationAt` metadata per NPC.

**Recommendations**:
- Add a `GameClock` component to the scene before playing.
- When a save system exists, add a way to restore `elapsedGameSeconds` from saved data.
