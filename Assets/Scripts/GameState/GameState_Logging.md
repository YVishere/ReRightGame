# GameState System Logging File

This file is used by agentic models to log analysis, observations, and insights about the game-wide state objects (game clock and related metadata).

## Log Format
- **Timestamp**: Date and time of log entry
- **Component**: Specific script or system being analyzed
- **Observation**: What was observed or analyzed
- **Impact**: How this affects the game state systems
- **Recommendations**: Suggested improvements or changes

---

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
