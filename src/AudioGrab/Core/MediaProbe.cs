using System.Globalization;
using System.Text.RegularExpressions;
using AudioGrab.Localization;

namespace AudioGrab.Core;

public sealed class MediaProbeException : Exception
{
    public MediaProbeException(LocalizedText message, Exception? inner = null) : base(message.Resolve(), inner)
    {
        LocalizedMessage = message;
    }

    public LocalizedText LocalizedMessage { get; }
}

/// <summary>Reads duration and stream information from `ffmpeg -i` output (no ffprobe required).</summary>
public static class MediaProbe
{
    private static readonly Regex DurationRegex = new(
        @"Duration:\s*(\d+):(\d{2}):(\d{2}(?:\.\d+)?)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex StreamRegex = new(
        @"Stream #\d+:\d+(?:\[[^\]]*\])?(?:\([^)]*\))?:\s*(Video|Audio):\s*([^\s,]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SizeRegex = new(
        @"(?<!\d)(\d{2,5})x(\d{2,5})(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static async Task<MediaInfo> ProbeAsync(string ffmpegPath, string sourcePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(sourcePath))
        {
            throw new MediaProbeException(new LocalizedText("Error.SourceNotFound"));
        }

        ProcessResult result;
        try
        {
            result = await FfmpegRunner.RunAsync(
                ffmpegPath,
                new[] { "-hide_banner", "-nostdin", "-i", sourcePath },
                cancellationToken).ConfigureAwait(false);
        }
        catch (ProcessStartFailureException ex)
        {
            throw new MediaProbeException(ex.LocalizedMessage, ex);
        }

        string output = result.StandardError ?? "";
        double duration = 0;
        Match durationMatch = DurationRegex.Match(output);
        if (durationMatch.Success)
        {
            if (int.TryParse(durationMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int hours) &&
                int.TryParse(durationMatch.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) &&
                double.TryParse(durationMatch.Groups[3].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds))
            {
                duration = Math.Max(0, hours * 3600.0 + minutes * 60.0 + seconds);
            }
        }

        bool hasVideo = false;
        bool hasAudio = false;
        string videoCodec = "";
        string audioCodec = "";
        int width = 0;
        int height = 0;

        foreach (string line in output.Split('\n'))
        {
            Match streamMatch = StreamRegex.Match(line);
            if (!streamMatch.Success)
            {
                continue;
            }

            string kind = streamMatch.Groups[1].Value;
            string codec = streamMatch.Groups[2].Value.Trim().ToLowerInvariant();
            if (kind == "Video")
            {
                if (!hasVideo)
                {
                    hasVideo = true;
                    videoCodec = codec;
                    Match sizeMatch = SizeRegex.Match(line);
                    if (sizeMatch.Success &&
                        int.TryParse(sizeMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int w) &&
                        int.TryParse(sizeMatch.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int h))
                    {
                        width = w;
                        height = h;
                    }
                }
            }
            else if (kind == "Audio")
            {
                if (!hasAudio)
                {
                    hasAudio = true;
                    audioCodec = codec;
                }
            }
        }

        if (!hasVideo && !hasAudio)
        {
            string lower = output.ToLowerInvariant();
            if (lower.Contains("no such file or directory", StringComparison.Ordinal))
            {
                throw new MediaProbeException(new LocalizedText("Error.SourceNotFound"));
            }

            if (lower.Contains("permission denied", StringComparison.Ordinal))
            {
                throw new MediaProbeException(new LocalizedText("Error.MediaProbe.PermissionDenied"));
            }

            if (lower.Contains("invalid data found", StringComparison.Ordinal) ||
                lower.Contains("moov atom not found", StringComparison.Ordinal) ||
                lower.Contains("could not find codec parameters", StringComparison.Ordinal))
            {
                throw new MediaProbeException(new LocalizedText("Error.MediaProbe.InvalidFile"));
            }

            throw new MediaProbeException(new LocalizedText("Error.MediaProbe.NotVideo"));
        }

        return new MediaInfo
        {
            SourcePath = sourcePath,
            DurationSeconds = duration,
            HasVideo = hasVideo,
            HasAudio = hasAudio,
            VideoCodec = videoCodec,
            AudioCodec = audioCodec,
            Width = width,
            Height = height
        };
    }
}
