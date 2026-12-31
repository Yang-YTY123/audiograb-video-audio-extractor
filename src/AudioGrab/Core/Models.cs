using System.Globalization;
using AudioGrab.Localization;

namespace AudioGrab.Core;

public enum AudioTaskStatus
{
    Queued,
    Held,
    Processing,
    Completed,
    Failed
}

/// <summary>A source-time range that is kept in the edited video.</summary>
public readonly record struct TimeSegment(double StartSeconds, double EndSeconds)
{
    public double Duration => Math.Max(0, EndSeconds - StartSeconds);
}

public sealed record MediaInfo
{
    public string SourcePath { get; init; } = "";
    public double DurationSeconds { get; init; }
    public bool HasDuration => DurationSeconds > 0.001;
    public bool HasVideo { get; init; }
    public bool HasAudio { get; init; }
    public string VideoCodec { get; init; } = "";
    public string AudioCodec { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
}

public sealed class AudioTask
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string SourcePath { get; init; }
    public required string FileName { get; init; }
    public AudioTaskStatus Status { get; set; } = AudioTaskStatus.Queued;
    public double Progress { get; set; }
    public LocalizedText? Error { get; set; }
    public string? OutputPath { get; set; }
    /// <summary>Confirmed trimmed source ranges; null means the whole video is used.</summary>
    public List<TimeSegment>? Segments { get; set; }
    public MediaInfo? MediaInfo { get; set; }
    public AudioTaskStatus? PreEditStatus { get; set; }
    public CancellationTokenSource? Cancellation { get; set; }
    public bool Removed { get; set; }

    public string TrimSummary
    {
        get
        {
            if (Segments is null || Segments.Count == 0)
            {
                return Loc.T("Task.Trim.Untrimmed");
            }

            if (Segments.Count == 1)
            {
                return Loc.T("Task.Trim.TrimmedOne");
            }

            return Loc.T("Task.Trim.TrimmedMany", Segments.Count);
        }
    }

    public string TrimTooltip
    {
        get
        {
            if (Segments is null || Segments.Count == 0)
            {
                return Loc.T("Task.Trim.Tooltip.Untrimmed");
            }

            int shown = Math.Min(Segments.Count, 6);
            var parts = new List<string>(shown);
            for (int i = 0; i < shown; i++)
            {
                parts.Add(FormatTime(Segments[i].StartSeconds) + "-" + FormatTime(Segments[i].EndSeconds));
            }

            string ranges = string.Join(Loc.T("Common.ListSeparator"), parts);
            if (Segments.Count > shown)
            {
                ranges += Loc.T("Task.Trim.Tooltip.MoreSuffix");
            }

            double total = 0;
            foreach (var segment in Segments)
            {
                total += segment.Duration;
            }

            string totalText = FormatTime(total);
            return Segments.Count == 1
                ? Loc.T("Task.Trim.Tooltip.TrimmedOne", ranges, totalText)
                : Loc.T("Task.Trim.Tooltip.TrimmedMany", Segments.Count, ranges, totalText);
        }
    }

    public static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
        {
            seconds = 0;
        }

        var ts = TimeSpan.FromSeconds(seconds);
        if (ts.TotalHours >= 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{ts.Minutes:00}:{ts.Seconds:00}");
    }

    public static string FormatTimePrecise(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
        {
            seconds = 0;
        }

        var ts = TimeSpan.FromSeconds(seconds);
        int tenths = ts.Milliseconds / 100;
        if (ts.TotalHours >= 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}.{tenths}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{ts.Minutes:00}:{ts.Seconds:00}.{tenths}");
    }

    public static string FormatFileSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB");
        }

        if (bytes < 1024L * 1024 * 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024):0.#} MB");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024 * 1024):0.##} GB");
    }
}

public static class VideoFiles
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".mkv", ".avi", ".wmv", ".flv", ".webm",
        ".ts", ".mts", ".m2ts", ".mpg", ".mpeg", ".3gp", ".3g2", ".vob",
        ".rm", ".rmvb", ".asf", ".f4v", ".ogv", ".divx", ".mxf", ".m2v"
    };

    public static bool IsSupported(string path)
    {
        try
        {
            return Extensions.Contains(Path.GetExtension(path));
        }
        catch
        {
            return false;
        }
    }
}
