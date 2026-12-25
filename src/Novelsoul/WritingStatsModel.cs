using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Novelsoul;

public sealed class DailyWritingRecord
{
    public string Date { get; set; } = "";
    public int AddedWords { get; set; }
    public int NetDelta { get; set; }
    public int FocusSeconds { get; set; }
    public Dictionary<Guid, int> BookWords { get; set; } = new();
}

public sealed class WritingStatsData
{
    public const int CurrentVersion = 1;
    public int Version { get; set; } = CurrentVersion;
    public int DailyGoalWords { get; set; } = 2000;
    public int FocusDefaultMinutes { get; set; } = 25;
    public Dictionary<Guid, int> BookGoals { get; set; } = new();
    public Dictionary<string, DailyWritingRecord> DailyRecords { get; set; } = new();
}

public sealed record WritingStatsSummary(
    int TodayAddedWords,
    int TodayNetDelta,
    int DailyGoalWords,
    double DailyProgress,
    int TodayFocusMinutes,
    int StreakDays,
    int BookTotalWords,
    int BookGoalWords,
    double BookProgress);

/// <summary>Atomic, fault-tolerant local storage for daily writing statistics and goals.</summary>
public static class WritingStatsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DateKey(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static WritingStatsData Load(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return new WritingStatsData();
            string raw = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<WritingStatsData>(raw);
            if (parsed == null || parsed.Version != WritingStatsData.CurrentVersion)
                return new WritingStatsData();
            Normalize(parsed);
            return parsed;
        }
        catch
        {
            return new WritingStatsData();
        }
    }

    public static void Save(string path, WritingStatsData data)
    {
        if (string.IsNullOrWhiteSpace(path) || data == null) return;
        Normalize(data);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            throw;
        }
    }

    public static void Normalize(WritingStatsData data)
    {
        data.Version = WritingStatsData.CurrentVersion;
        data.DailyGoalWords = Math.Clamp(data.DailyGoalWords <= 0 ? 2000 : data.DailyGoalWords, 100, 100000);
        data.FocusDefaultMinutes = Math.Clamp(data.FocusDefaultMinutes <= 0 ? 25 : data.FocusDefaultMinutes, 1, 240);
        data.BookGoals ??= new Dictionary<Guid, int>();
        foreach (Guid key in data.BookGoals.Where(p => p.Key == Guid.Empty || p.Value < 0).Select(p => p.Key).ToList())
            data.BookGoals.Remove(key);
        data.DailyRecords ??= new Dictionary<string, DailyWritingRecord>();
        foreach (var kv in data.DailyRecords.ToList())
        {
            if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null)
            {
                data.DailyRecords.Remove(kv.Key);
                continue;
            }
            kv.Value.Date = kv.Key;
            if (kv.Value.AddedWords < 0) kv.Value.AddedWords = 0;
            if (kv.Value.FocusSeconds < 0) kv.Value.FocusSeconds = 0;
            kv.Value.BookWords ??= new Dictionary<Guid, int>();
        }
    }

    public static void RecordDelta(WritingStatsData data, Guid bookId, int charDelta, DateOnly today)
    {
        if (charDelta == 0) return;
        DailyWritingRecord rec = EnsureDay(data, today);
        rec.NetDelta += charDelta;
        if (charDelta > 0)
        {
            rec.AddedWords += charDelta;
            if (bookId != Guid.Empty)
            {
                rec.BookWords.TryGetValue(bookId, out int existing);
                rec.BookWords[bookId] = existing + charDelta;
            }
        }
    }

    public static void RecordFocusSeconds(WritingStatsData data, int seconds, DateOnly today)
    {
        if (seconds <= 0) return;
        DailyWritingRecord rec = EnsureDay(data, today);
        rec.FocusSeconds += seconds;
    }

    public static void SetDailyGoal(WritingStatsData data, int words)
    {
        data.DailyGoalWords = Math.Clamp(words, 100, 100000);
    }

    public static void SetBookGoal(WritingStatsData data, Guid bookId, int words)
    {
        if (bookId == Guid.Empty) return;
        if (words <= 0)
            data.BookGoals.Remove(bookId);
        else
            data.BookGoals[bookId] = Math.Clamp(words, 100, 10000000);
    }

    public static WritingStatsSummary GetSummary(WritingStatsData data, Guid? bookId, int bookTotalWords, DateOnly today)
    {
        string key = DateKey(today);
        data.DailyRecords.TryGetValue(key, out DailyWritingRecord? rec);
        int todayAdded = rec?.AddedWords ?? 0;
        int todayNet = rec?.NetDelta ?? 0;
        int focusMin = (rec?.FocusSeconds ?? 0) / 60;
        int dailyGoal = Math.Max(100, data.DailyGoalWords);
        double dailyProgress = Math.Clamp((double)todayAdded / dailyGoal, 0, 1);

        int bookGoal = 0;
        if (bookId is { } id && id != Guid.Empty && data.BookGoals.TryGetValue(id, out int g))
            bookGoal = g;
        double bookProgress = bookGoal > 0 ? Math.Clamp((double)Math.Max(0, bookTotalWords) / bookGoal, 0, 1) : 0;

        int streak = ComputeStreak(data, today);
        return new WritingStatsSummary(
            todayAdded, todayNet, dailyGoal, dailyProgress, focusMin, streak,
            Math.Max(0, bookTotalWords), bookGoal, bookProgress);
    }

    public static List<DailyWritingRecord> GetRecentDays(WritingStatsData data, int days, DateOnly today)
    {
        int count = Math.Clamp(days, 1, 90);
        var result = new List<DailyWritingRecord>(count);
        for (int i = count - 1; i >= 0; i--)
        {
            DateOnly day = today.AddDays(-i);
            string key = DateKey(day);
            if (data.DailyRecords.TryGetValue(key, out DailyWritingRecord? rec))
                result.Add(rec);
            else
                result.Add(new DailyWritingRecord { Date = key });
        }
        return result;
    }

    private static DailyWritingRecord EnsureDay(WritingStatsData data, DateOnly date)
    {
        string key = DateKey(date);
        if (!data.DailyRecords.TryGetValue(key, out DailyWritingRecord? rec))
        {
            rec = new DailyWritingRecord { Date = key };
            data.DailyRecords[key] = rec;
        }
        return rec;
    }

    private static int ComputeStreak(WritingStatsData data, DateOnly today)
    {
        int streak = 0;
        DateOnly cursor = today;
        if (!HasWriting(data, cursor))
            cursor = today.AddDays(-1);
        while (HasWriting(data, cursor))
        {
            streak++;
            cursor = cursor.AddDays(-1);
            if (streak > 3650) break;
        }
        return streak;
    }

    private static bool HasWriting(WritingStatsData data, DateOnly date) =>
        data.DailyRecords.TryGetValue(DateKey(date), out DailyWritingRecord? rec) && rec.AddedWords > 0;
}

public enum FocusTimerMode { Countdown, Stopwatch }
public enum FocusTimerStatus { Idle, Running, Paused, Completed }

public sealed class FocusTimerState
{
    public FocusTimerMode Mode { get; private set; } = FocusTimerMode.Countdown;
    public FocusTimerStatus Status { get; private set; } = FocusTimerStatus.Idle;
    public int TargetSeconds { get; private set; } = 25 * 60;
    public int RemainingSeconds { get; private set; } = 25 * 60;
    public int ElapsedSeconds { get; private set; }
    public int SessionWordsAdded { get; private set; }
    public int BaselineWords { get; private set; }

    public void Start(int targetMinutes, int baselineWords, FocusTimerMode mode = FocusTimerMode.Countdown)
    {
        Mode = mode;
        TargetSeconds = Math.Clamp(targetMinutes, 1, 240) * 60;
        RemainingSeconds = TargetSeconds;
        ElapsedSeconds = 0;
        BaselineWords = baselineWords;
        SessionWordsAdded = 0;
        Status = FocusTimerStatus.Running;
    }

    public void Pause()
    {
        if (Status == FocusTimerStatus.Running)
            Status = FocusTimerStatus.Paused;
    }

    public void Resume()
    {
        if (Status == FocusTimerStatus.Paused)
            Status = FocusTimerStatus.Running;
    }

    public void Reset(int? targetMinutes = null)
    {
        if (targetMinutes is { } m)
            TargetSeconds = Math.Clamp(m, 1, 240) * 60;
        RemainingSeconds = TargetSeconds;
        ElapsedSeconds = 0;
        SessionWordsAdded = 0;
        Status = FocusTimerStatus.Idle;
    }

    /// <summary>Advances the timer by elapsedSeconds. Returns true when a countdown completes.</summary>
    public bool Tick(int elapsedSeconds = 1)
    {
        if (Status != FocusTimerStatus.Running || elapsedSeconds <= 0) return false;
        ElapsedSeconds += elapsedSeconds;
        if (Mode == FocusTimerMode.Countdown)
        {
            RemainingSeconds = Math.Max(0, RemainingSeconds - elapsedSeconds);
            if (RemainingSeconds == 0)
            {
                Status = FocusTimerStatus.Completed;
                return true;
            }
        }
        return false;
    }

    public void RecordWordsAdded(int delta)
    {
        if (Status == FocusTimerStatus.Running && delta > 0)
            SessionWordsAdded += delta;
    }

    public string FormatDisplay()
    {
        int seconds = Mode == FocusTimerMode.Countdown ? RemainingSeconds : ElapsedSeconds;
        int min = seconds / 60;
        int sec = seconds % 60;
        return $"{min:00}:{sec:00}";
    }
}
