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

## Current Consumers
- `NPC/LLM_NPCController.getDialog` stamps every `NPCRequest` with `GameClock.Instance.Now`.
- The LLM engine stores each NPC's `LastConversationAt` from that stamp and uses it for memory decay.
- `GameController` subscribes to `OnGameMinutePassed` and calls `UnityLLM.Instance.ApplyMemoryDecay(now)`.
- `UI/GameClockDisplay` subscribes to `OnGameMinutePassed` and shows `ToMinutePrecisionString()` in the top-right corner.

## Testing Outside Unity
`Tests/` at the repository root compiles `GameClock.cs` and drives it with `AdvanceBy`; see `Tests/README.md`.

## Scene Setup
Add one `GameClock` component to a persistent GameObject in the scene (for example the one holding `GameController`).

Optionally add `GameClockDebugKeys` to the same GameObject for F5-F8 time controls.
