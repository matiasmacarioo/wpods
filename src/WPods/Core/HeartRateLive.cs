using System.Text.Json;

namespace WPods.Core;

/// <summary>
/// In-memory snapshot of recent heart-rate readings, shared with the local dashboard.
/// </summary>
internal static class HeartRateLive
{
    private const int Capacity = 20000;
    private static readonly object Gate = new();
    private static readonly Queue<(DateTimeOffset At, byte Bpm)> Recent = new();
    private static string _status = "off";
    private static bool _seeded;

    /// <summary>Loads the persisted history once, so a freshly started app still has past readings.</summary>
    public static void SeedFromLog()
    {
        lock (Gate)
        {
            if (_seeded)
            {
                return;
            }
            _seeded = true;
            try
            {
                if (!File.Exists(HeartRateLog.FilePath))
                {
                    return;
                }
                var all = new Queue<(DateTimeOffset At, byte Bpm)>();
                foreach (string line in File.ReadLines(HeartRateLog.FilePath))
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        JsonElement root = doc.RootElement;
                        if (root.TryGetProperty("ts", out var ts) && root.TryGetProperty("bpm", out var bpm))
                        {
                            all.Enqueue((ts.GetDateTimeOffset(), bpm.GetByte()));
                            while (all.Count > Capacity)
                            {
                                all.Dequeue();
                            }
                        }
                    }
                    catch (JsonException)
                    {
                        // Skip a torn line.
                    }
                }
                foreach (var item in all)
                {
                    Recent.Enqueue(item);
                }
            }
            catch (Exception e)
            {
                Log.Warn("hr", $"could not seed history: {e.Message}");
            }
        }
    }

    public static void Report(byte bpm, byte confidence)
    {
        lock (Gate)
        {
            _status = "streaming";
            Recent.Enqueue((DateTimeOffset.UtcNow, bpm));
            while (Recent.Count > Capacity)
            {
                Recent.Dequeue();
            }
        }
    }

    public static void SetStatus(string status)
    {
        lock (Gate)
        {
            _status = status;
        }
    }

    public static string SnapshotJson()
    {
        lock (Gate)
        {
            var items = new List<object>(Recent.Count);
            foreach (var (at, bpm) in Recent)
            {
                items.Add(new { ts = at, bpm });
            }
            return JsonSerializer.Serialize(new { status = _status, readings = items });
        }
    }
}
