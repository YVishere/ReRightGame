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

## Scene Setup
Add one `GameClock` component to a persistent GameObject in the scene (for example the one holding `GameController`).
