using System;
using UnityEngine;

public readonly struct GameTimestamp : IEquatable<GameTimestamp>, IComparable<GameTimestamp>
{
    public const long SecondsPerMinute = 60;
    public const long SecondsPerHour = 60 * SecondsPerMinute;
    public const long SecondsPerDay = 24 * SecondsPerHour;

    public long TotalSeconds { get; }

    public GameTimestamp(long totalSeconds)
    {
        if (totalSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(totalSeconds), totalSeconds, "Game time cannot be negative.");
        TotalSeconds = totalSeconds;
    }

    public static GameTimestamp FromDayHourMinuteSecond(int day, int hour, int minute, int second)
    {
        if (day < 1) throw new ArgumentOutOfRangeException(nameof(day), day, "Days start at 1.");
        if (hour < 0 || hour > 23) throw new ArgumentOutOfRangeException(nameof(hour), hour, "Hour must be 0-23.");
        if (minute < 0 || minute > 59) throw new ArgumentOutOfRangeException(nameof(minute), minute, "Minute must be 0-59.");
        if (second < 0 || second > 59) throw new ArgumentOutOfRangeException(nameof(second), second, "Second must be 0-59.");
        return new GameTimestamp((day - 1) * SecondsPerDay + hour * SecondsPerHour + minute * SecondsPerMinute + second);
    }

    public int Day => (int)(TotalSeconds / SecondsPerDay) + 1;
    public int Hour => (int)(TotalSeconds % SecondsPerDay / SecondsPerHour);
    public int Minute => (int)(TotalSeconds % SecondsPerHour / SecondsPerMinute);
    public int Second => (int)(TotalSeconds % SecondsPerMinute);
    public long TotalMinutes => TotalSeconds / SecondsPerMinute;

    public long SecondsSince(GameTimestamp earlier)
    {
        if (earlier.TotalSeconds > TotalSeconds)
            throw new ArgumentException($"{earlier} is later than {this}.", nameof(earlier));
        return TotalSeconds - earlier.TotalSeconds;
    }

    public string ToMinutePrecisionString() => $"Day {Day} {Hour:00}:{Minute:00}";
    public override string ToString() => $"Day {Day} {Hour:00}:{Minute:00}:{Second:00}";

    public bool Equals(GameTimestamp other) => TotalSeconds == other.TotalSeconds;
    public override bool Equals(object obj) => obj is GameTimestamp other && Equals(other);
    public override int GetHashCode() => TotalSeconds.GetHashCode();
    public int CompareTo(GameTimestamp other) => TotalSeconds.CompareTo(other.TotalSeconds);

    public static bool operator ==(GameTimestamp left, GameTimestamp right) => left.TotalSeconds == right.TotalSeconds;
    public static bool operator !=(GameTimestamp left, GameTimestamp right) => left.TotalSeconds != right.TotalSeconds;
    public static bool operator <(GameTimestamp left, GameTimestamp right) => left.TotalSeconds < right.TotalSeconds;
    public static bool operator >(GameTimestamp left, GameTimestamp right) => left.TotalSeconds > right.TotalSeconds;
    public static bool operator <=(GameTimestamp left, GameTimestamp right) => left.TotalSeconds <= right.TotalSeconds;
    public static bool operator >=(GameTimestamp left, GameTimestamp right) => left.TotalSeconds >= right.TotalSeconds;
}

public class GameClock : MonoBehaviour
{
    [SerializeField] int startDay = 1;
    [SerializeField] int startHour = 8;
    [SerializeField] int startMinute = 0;
    [SerializeField] float gameSecondsPerRealSecond = 60f;

    private static GameClock instance;
    public static GameClock Instance => instance is not null
        ? instance
        : throw new InvalidOperationException("No GameClock component has woken up in the scene.");

    public event Action<GameTimestamp> OnGameMinutePassed;

    private double elapsedGameSeconds;

    public GameTimestamp Now => new GameTimestamp((long)elapsedGameSeconds);

    public bool Paused { get; private set; }

    public void SetPaused(bool paused)
    {
        Paused = paused;
    }

    public void AdvanceBy(long gameSeconds)
    {
        if (gameSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(gameSeconds), gameSeconds, "GameClock only moves forward by a positive number of game seconds.");
        elapsedGameSeconds += gameSeconds;
        OnGameMinutePassed?.Invoke(Now);
    }

    private void Awake()
    {
        if (gameSecondsPerRealSecond <= 0f)
            throw new InvalidOperationException($"GameClock.gameSecondsPerRealSecond must be positive, got {gameSecondsPerRealSecond}.");

        elapsedGameSeconds = GameTimestamp.FromDayHourMinuteSecond(startDay, startHour, startMinute, 0).TotalSeconds;
        instance = this;
    }

    private void Update()
    {
        if (Paused) return;
        long minuteBeforeFrame = Now.TotalMinutes;
        elapsedGameSeconds += Time.deltaTime * gameSecondsPerRealSecond;
        if (Now.TotalMinutes != minuteBeforeFrame)
            OnGameMinutePassed?.Invoke(Now);
    }
}
