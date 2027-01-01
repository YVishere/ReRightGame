using UnityEngine;

public class GameClockDebugKeys : MonoBehaviour
{
    [SerializeField] KeyCode togglePauseKey = KeyCode.F5;
    [SerializeField] KeyCode advanceMinuteKey = KeyCode.F6;
    [SerializeField] KeyCode advanceHourKey = KeyCode.F7;
    [SerializeField] KeyCode advanceDayKey = KeyCode.F8;

    private void Awake()
    {
        if (Debug.isDebugBuild) return;
        Debug.Log("GameClockDebugKeys: disabled because this is not a development build.");
        enabled = false;
    }

    private void Update()
    {
        GameClock clock = GameClock.Instance;
        if (Input.GetKeyDown(togglePauseKey))
        {
            clock.SetPaused(!clock.Paused);
            Report(clock, clock.Paused ? "paused" : "resumed");
        }
        if (Input.GetKeyDown(advanceMinuteKey)) Advance(clock, GameTimestamp.SecondsPerMinute, "+1 minute");
        if (Input.GetKeyDown(advanceHourKey)) Advance(clock, GameTimestamp.SecondsPerHour, "+1 hour");
        if (Input.GetKeyDown(advanceDayKey)) Advance(clock, GameTimestamp.SecondsPerDay, "+1 day");
    }

    private static void Advance(GameClock clock, long gameSeconds, string label)
    {
        clock.AdvanceBy(gameSeconds);
        Report(clock, label);
    }

    private static void Report(GameClock clock, string action)
    {
        Debug.Log($"GameClock {action} -> {clock.Now.ToMinutePrecisionString()}");
    }
}
