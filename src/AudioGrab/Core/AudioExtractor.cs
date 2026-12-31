using System.Globalization;
using System.Text;
using AudioGrab.Localization;

namespace AudioGrab.Core;

public sealed class AudioExtractionException : Exception
{
    public AudioExtractionException(LocalizedText message, Exception? inner = null) : base(message.Resolve(), inner)
    {
        LocalizedMessage = message;
    }

    public LocalizedText LocalizedMessage { get; }
}

public sealed record AudioExtractionResult(MediaInfo MediaInfo, string OutputPath);

/// <summary>
/// Probes a video, optionally trims it on the audio timeline (seamlessly concatenating all kept ranges)
/// and encodes the result to MP3.
/// </summary>
public static class AudioExtractor
{
    public const int Mp3BitrateKbps = 192;

    public static async Task<AudioExtractionResult> ExtractAsync(
        string ffmpegPath,
        string sourcePath,
        string outputPath,
        IReadOnlyList<TimeSegment>? segments,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!File.Exists(sourcePath))
        {
            throw new AudioExtractionException(new LocalizedText("Error.SourceNotFound"));
        }

        MediaInfo info;
        try
        {
            info = await MediaProbe.ProbeAsync(ffmpegPath, sourcePath, cancellationToken).ConfigureAwait(false);
        }
        catch (MediaProbeException ex)
        {
            throw new AudioExtractionException(new LocalizedText("Error.Audio.ProbeFailed", ex.LocalizedMessage), ex);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AudioExtractionException(new LocalizedText("Error.Audio.ProbeFailed", ex.Message), ex);
        }

        if (!info.HasAudio)
        {
            throw new AudioExtractionException(new LocalizedText("Error.NoAudioTrack"));
        }

        List<TimeSegment>? effectiveSegments = NormalizeSegments(segments, info.DurationSeconds);
        double expectedDuration = effectiveSegments is null
            ? info.DurationSeconds
            : effectiveSegments.Sum(s => s.Duration);

        string fullOutputPath;
        string tempPath;
        try
        {
            fullOutputPath = Path.GetFullPath(outputPath);
            string? directory = Path.GetDirectoryName(fullOutputPath);
            if (string.IsNullOrEmpty(directory))
            {
                throw new AudioExtractionException(new LocalizedText("Error.Audio.InvalidOutputPath"));
            }

            Directory.CreateDirectory(directory);
            tempPath = Path.Combine(directory, $"~ag_{Guid.NewGuid():N}.part.mp3");
        }
        catch (AudioExtractionException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AudioExtractionException(new LocalizedText("Error.Audio.CreateOutputFolderFailed", ex.Message), ex);
        }

        progress?.Report(0);

        var arguments = new List<string>
        {
            "-hide_banner", "-loglevel", "error", "-nostdin", "-y",
            "-i", sourcePath
        };

        if (effectiveSegments is null)
        {
            arguments.AddRange(new[] { "-vn", "-sn", "-dn", "-map", "0:a:0" });
        }
        else
        {
            arguments.AddRange(new[] { "-filter_complex", BuildTrimFilter(effectiveSegments), "-map", "[aout]", "-vn", "-sn", "-dn" });
        }

        arguments.AddRange(new[]
        {
            "-map_metadata", "-1",
            "-c:a", "libmp3lame",
            "-b:a", $"{Mp3BitrateKbps}k",
            "-ac", "2",
            "-id3v2_version", "3",
            "-metadata", $"title={Path.GetFileNameWithoutExtension(sourcePath)}",
            "-progress", "pipe:1",
            "-nostats",
            tempPath
        });

        ProcessResult result;
        try
        {
            result = await FfmpegRunner.RunAsync(
                ffmpegPath,
                arguments,
                cancellationToken,
                line => ReportProgress(line, expectedDuration, progress),
                lowPriority: true).ConfigureAwait(false);
        }
        catch (ProcessStartFailureException ex)
        {
            throw new AudioExtractionException(ex.LocalizedMessage, ex);
        }
        catch (OperationCanceledException)
        {
            TryDelete(tempPath);
            throw;
        }
        catch (AudioExtractionException)
        {
            TryDelete(tempPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            throw new AudioExtractionException(new LocalizedText("Error.Audio.ProcessingFailed", ex.Message), ex);
        }

        if (result.ExitCode != 0)
        {
            TryDelete(tempPath);
            throw new AudioExtractionException(FfmpegErrors.DescribeFailure(result.StandardError, result.ExitCode));
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var tempInfo = new FileInfo(tempPath);
            if (!tempInfo.Exists || tempInfo.Length == 0)
            {
                throw new AudioExtractionException(new LocalizedText("Error.Audio.NoOutputFile"));
            }
        }
        catch (AudioExtractionException)
        {
            TryDelete(tempPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            throw new AudioExtractionException(new LocalizedText("Error.Audio.VerifyOutputFailed", ex.Message), ex);
        }

        try
        {
            File.Move(tempPath, fullOutputPath, overwrite: true);
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            throw new AudioExtractionException(new LocalizedText("Error.Audio.WriteOutputFailed", ex.Message), ex);
        }

        progress?.Report(100);
        return new AudioExtractionResult(info, fullOutputPath);
    }

    private static List<TimeSegment>? NormalizeSegments(IReadOnlyList<TimeSegment>? segments, double sourceDuration)
    {
        if (segments is null || segments.Count == 0)
        {
            return null;
        }

        var normalized = new List<TimeSegment>();
        foreach (TimeSegment segment in segments.OrderBy(s => s.StartSeconds))
        {
            double start = Math.Max(0, segment.StartSeconds);
            double end = segment.EndSeconds;
            if (sourceDuration > 0)
            {
                start = Math.Min(start, sourceDuration);
                end = Math.Min(end, sourceDuration);
            }

            if (end - start > 0.005)
            {
                normalized.Add(new TimeSegment(start, end));
            }
        }

        if (normalized.Count == 0)
        {
            throw new AudioExtractionException(new LocalizedText("Error.Audio.NoUsableSegments"));
        }

        if (sourceDuration > 0 && TrimProject.IsFullCoverage(normalized, sourceDuration, 0.015))
        {
            return null;
        }

        return normalized;
    }

    private static string BuildTrimFilter(IReadOnlyList<TimeSegment> segments)
    {
        var sb = new StringBuilder();
        if (segments.Count == 1)
        {
            TimeSegment segment = segments[0];
            sb.Append("[0:a:0]atrim=start=").Append(FormatSeconds(segment.StartSeconds))
                .Append(":end=").Append(FormatSeconds(segment.EndSeconds))
                .Append(",asetpts=PTS-STARTPTS[aout]");
            return sb.ToString();
        }

        for (int i = 0; i < segments.Count; i++)
        {
            TimeSegment segment = segments[i];
            sb.Append("[0:a:0]atrim=start=").Append(FormatSeconds(segment.StartSeconds))
                .Append(":end=").Append(FormatSeconds(segment.EndSeconds))
                .Append(",asetpts=PTS-STARTPTS[a").Append(i).Append("];");
        }

        for (int i = 0; i < segments.Count; i++)
        {
            sb.Append("[a").Append(i).Append("]");
        }

        sb.Append("concat=n=").Append(segments.Count).Append(":v=0:a=1[aout]");
        return sb.ToString();
    }

    private static string FormatSeconds(double value)
    {
        return Math.Max(0, value).ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static void ReportProgress(string line, double expectedDuration, IProgress<double>? progress)
    {
        if (progress is null || expectedDuration <= 0.001)
        {
            return;
        }

        int separator = line.IndexOf('=');
        if (separator <= 0)
        {
            return;
        }

        string key = line[..separator];
        if (key != "out_time_us" && key != "out_time_ms")
        {
            return;
        }

        if (!long.TryParse(line[(separator + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long microseconds))
        {
            return;
        }

        double seconds = microseconds / 1_000_000.0;
        double percent = Math.Clamp(seconds / expectedDuration * 100.0, 0, 99.0);
        progress.Report(percent);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best effort cleanup of partial output.
        }
    }
}
