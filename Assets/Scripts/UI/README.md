# UI - Heads-Up Display

On-screen elements that are not part of the dialog system. Scripts here build their visuals in code at runtime, so the scene only stores the component and the assets it needs.

## Core Components

### GameClockDisplay.cs
**Game clock HUD** in the top-right corner, showing `GameTimestamp.ToMinutePrecisionString()` (for example `Day 1 08:00`).

- **Where it lives**: on the `Canvas` GameObject in `SampleScene` (`[RequireComponent(typeof(Canvas))]`).
- **Inspector**:
  - `font`: `Assets/Text/Orange kid SDF`, the same TMP font as `DialogText`
  - `boxSprite`: `Assets/Art/gfx/dialog-plain`, the same white bordered 9-slice sprite as `DialogBox`
  - `boxSize` (150 × 36), `screenMargin` (8, 8), `textPadding` (8, 4), `fontSize` (28, the auto-size maximum). Units are the canvas reference resolution (800 × 600, Scale With Screen Size)
- **Awake**: throws `InvalidOperationException` naming the GameObject if `font` or `boxSprite` is missing, then builds:
  - `GameClockBox`: `RectTransform` anchored and pivoted top-right, sliced `Image`, white tint, no raycasts
  - `GameClockText`: `TextMeshProUGUI` stretched inside the box with padding, black, centered, auto-sized between 8 and `fontSize`
- **Start**: subscribes to `GameClock.Instance.OnGameMinutePassed` and shows the current time. `GameClock.Instance` throws if there is no `GameClock` in the scene.
- **Updates** only when the game minute changes (including `AdvanceBy` jumps from the F6/F7/F8 debug keys), not every frame.
- **OnDestroy**: unsubscribes from the clock it subscribed to.
