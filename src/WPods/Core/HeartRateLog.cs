using System;
using System.IO;
using System.Text;

namespace WPods.Core;

/// <summary>
/// Appends heart-rate readings to a local JSONL file for statistics.
/// File: %LOCALAPPDATA%\WPods\heartrate.jsonl (rotates at ~10 MB).
/// </summary>
internal static class HeartRateLog
{
    private static readonly object Gate = new();
    private const long MaxBytes = 10 * 1024 * 1024;

    public static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WPods", "heartrate.jsonl");

    public static void Append(byte bpm, byte confidence)
    {
        HeartRateLive.Report(bpm, confidence);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length >= MaxBytes)
                {
                    var rotated = FilePath + ".1";
                    if (File.Exists(rotated)) File.Delete(rotated);
                    File.Move(FilePath, rotated);
                }
                var line = $"{{\"ts\":\"{DateTimeOffset.UtcNow:O}\",\"bpm\":{bpm},\"confidence\":{confidence}}}";
                File.AppendAllText(FilePath, line + "\n", Encoding.UTF8);
                if (bpm >= 160 || bpm <= 45)
                {
                    Log.Warn("hr", $"heart rate alert: {bpm} bpm");
                }
            }
        }
        catch
        {
            // Logging must never break the AAP pipeline.
        }
    }
}