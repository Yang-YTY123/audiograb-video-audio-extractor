using AudioGrab.Localization;

namespace AudioGrab.Core;

public sealed class PreviewException : Exception
{
    public PreviewException(LocalizedText message, Exception? inner = null) : base(message.Resolve(), inner)
    {
        LocalizedMessage = message;
    }

    public LocalizedText LocalizedMessage { get; }
}

public sealed record PreviewResult(string Path, bool IsTemporary);

/// <summary>
/// Produces a WPF MediaElement-friendly preview for the trim dialog.
/// h264 MP4 sources play directly; other h264 sources are remuxed; everything else gets a small proxy.
/// The preview is only for scrubbing and never used for the exported audio.
/// </summary>
public sealed class PreviewService
{
    private static readonly HashSet<string> Mp4VideoCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "h264", "avc1", "avc3"
    };

    private static readonly HashSet<string> Mp4AudioCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "aac", "mp3", "mp2", "ac3", "eac3", "alac"
    };

    private static readonly HashSet<string> DirectContainerExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v"
    };

    private readonly string _ffmpegPath;

    public PreviewService(string ffmpegPath)
    {
        _ffmpegPath = ffmpegPath;
    }

    public static string PreviewDirectory => Path.Combine(Path.GetTempPath(), "AudioGrab", "Preview");

    public static bool CanPlayDirectly(MediaInfo info)
    {
        string extension = Path.GetExtension(info.SourcePath);
        if (!DirectContainerExtensions.Contains(extension))
        {
            return false;
        }

        if (!info.HasVideo || !Mp4VideoCodecs.Contains(info.VideoCodec))
        {
            return false;
        }

        return !info.HasAudio || Mp4AudioCodecs.Contains(info.AudioCodec);
    }

    public static bool CanRemux(MediaInfo info)
    {
        return info.HasVideo &&
               string.Equals(info.VideoCodec, "h264", StringComparison.OrdinalIgnoreCase) &&
               (!info.HasAudio || Mp4AudioCodecs.Contains(info.AudioCodec));
    }

    public async Task<PreviewResult> PrepareAsync(string sourcePath, MediaInfo info, CancellationToken cancellationToken)
    {
        if (CanPlayDirectly(info))
        {
            return new PreviewResult(sourcePath, false);
        }

        if (!info.HasVideo)
        {
            throw new PreviewException(new LocalizedText("Error.Preview.NoVideo"));
        }

        string previewDirectory = PreviewDirectory;
        string tempPath;
        try
        {
            Directory.CreateDirectory(previewDirectory);
            tempPath = Path.Combine(previewDirectory, $"preview_{Guid.NewGuid():N}.mp4");
        }
        catch (Exception ex)
        {
            throw new PreviewException(new LocalizedText("Error.Preview.TempDirFailed", ex.Message), ex);
        }

        if (CanRemux(info))
        {
            try
            {
                ProcessResult remux = await FfmpegRunner.RunAsync(
                    _ffmpegPath,
                    new[]
                    {
                        "-hide_banner", "-loglevel", "error", "-nostdin", "-y",
                        "-i", sourcePath,
                        "-map", "0:v:0", "-map", "0:a:0?",
                        "-c", "copy", "-sn", "-dn",
                        "-movflags", "+faststart",
                        tempPath
                    },
                    cancellationToken,
                    lowPriority: true).ConfigureAwait(false);

                if (remux.ExitCode == 0 && IsUsable(tempPath))
                {
                    return new PreviewResult(tempPath, true);
                }
            }
            catch (OperationCanceledException)
            {
                TryDelete(tempPath);
                throw;
            }
            catch (ProcessStartFailureException ex)
            {
                TryDelete(tempPath);
                throw new PreviewException(ex.LocalizedMessage, ex);
            }
            catch
            {
                // Fall through to a proxy transcode.
            }

            TryDelete(tempPath);
        }

        try
        {
            var arguments = new List<string>
            {
                "-hide_banner", "-loglevel", "error", "-nostdin", "-y",
                "-i", sourcePath,
                "-map", "0:v:0"
            };

            if (info.HasAudio)
            {
                arguments.AddRange(new[] { "-map", "0:a:0" });
            }

            arguments.AddRange(new[]
            {
                "-vf", "scale=854:480:force_original_aspect_ratio=decrease:force_divisible_by=2",
                "-c:v", "libx264",
                "-preset", "veryfast",
                "-crf", "28",
                "-pix_fmt", "yuv420p",
                "-g", "48",
                "-sn", "-dn"
            });

            if (info.HasAudio)
            {
                arguments.AddRange(new[] { "-c:a", "aac", "-b:a", "128k", "-ac", "2" });
            }
            else
            {
                arguments.Add("-an");
            }

            arguments.AddRange(new[] { "-movflags", "+faststart", tempPath });

            ProcessResult transcode = await FfmpegRunner.RunAsync(
                _ffmpegPath,
                arguments,
                cancellationToken,
                lowPriority: true).ConfigureAwait(false);

            if (transcode.ExitCode != 0 || !IsUsable(tempPath))
            {
                TryDelete(tempPath);
                throw new PreviewException(new LocalizedText(
                    "Error.Preview.GenerateFailed",
                    FfmpegErrors.DescribeFailure(transcode.StandardError, transcode.ExitCode)));
            }

            return new PreviewResult(tempPath, true);
        }
        catch (OperationCanceledException)
        {
            TryDelete(tempPath);
            throw;
        }
        catch (PreviewException)
        {
            TryDelete(tempPath);
            throw;
        }
        catch (ProcessStartFailureException ex)
        {
            TryDelete(tempPath);
            throw new PreviewException(ex.LocalizedMessage, ex);
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            throw new PreviewException(new LocalizedText("Error.Preview.GenerateFailed", ex.Message), ex);
        }
    }

    public static void CleanupStalePreviews(TimeSpan olderThan)
    {
        try
        {
            string directory = PreviewDirectory;
            if (!Directory.Exists(directory))
            {
                return;
            }

            DateTime threshold = DateTime.UtcNow - olderThan;
            foreach (string file in Directory.EnumerateFiles(directory, "preview_*.mp4"))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < threshold)
                    {
                        File.Delete(file);
                    }
                }
                catch
                {
                    // A file may still be in use by a preview window.
                }
            }
        }
        catch
        {
            // Cleanup is best effort.
        }
    }

    public static void TryDelete(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best effort; stale previews are cleaned up on later launches.
        }
    }

    private static bool IsUsable(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}
