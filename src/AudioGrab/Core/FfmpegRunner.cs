using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using AudioGrab.Localization;

namespace AudioGrab.Core;

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

public sealed class ProcessStartFailureException : Exception
{
    public ProcessStartFailureException(LocalizedText message, Exception? inner = null) : base(message.Resolve(), inner)
    {
        LocalizedMessage = message;
    }

    public LocalizedText LocalizedMessage { get; }
}

/// <summary>Runs FFmpeg with redirected output, cancellation, progress callbacks and memory tracking.</summary>
public static class FfmpegRunner
{
    public static async Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        Action<string>? onStandardOutputLine = null,
        Action<string>? onStandardErrorLine = null,
        bool lowPriority = false,
        string? workingDirectory = null)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process? process = new Process { StartInfo = startInfo };
        try
        {
            try
            {
                if (!process.Start())
                {
                    throw new ProcessStartFailureException(new LocalizedText("Error.Ffmpeg.StartFailed"));
                }
            }
            catch (Win32Exception ex)
            {
                throw new ProcessStartFailureException(new LocalizedText("Error.Ffmpeg.StartFailedDetail", ex.Message), ex);
            }
            catch (InvalidOperationException ex)
            {
                throw new ProcessStartFailureException(new LocalizedText("Error.Ffmpeg.StartFailedDetail", ex.Message), ex);
            }

            if (lowPriority)
            {
                try
                {
                    process.PriorityClass = ProcessPriorityClass.BelowNormal;
                }
                catch
                {
                    // Priority is only a hint.
                }
            }

            ProcessTracker.Track(process);

            var standardOutput = new StringBuilder();
            var standardError = new StringBuilder();
            Task pumpOutput = PumpAsync(process.StandardOutput, standardOutput, onStandardOutputLine);
            Task pumpError = PumpAsync(process.StandardError, standardError, onStandardErrorLine);

            using CancellationTokenRegistration registration = cancellationToken.Register(static state =>
            {
                var running = (Process)state!;
                try
                {
                    if (!running.HasExited)
                    {
                        running.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // The process may have exited at the same moment.
                }
            }, process);

            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Ignore.
                }

                try
                {
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    // Ignore.
                }

                await IgnoreFailureAsync(Task.WhenAll(pumpOutput, pumpError)).ConfigureAwait(false);
                throw;
            }

            await Task.WhenAll(pumpOutput, pumpError).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            return new ProcessResult(process.ExitCode, standardOutput.ToString(), standardError.ToString());
        }
        finally
        {
            if (process is not null)
            {
                ProcessTracker.Untrack(process);
                process.Dispose();
            }
        }
    }

    private static async Task PumpAsync(StreamReader reader, StringBuilder sink, Action<string>? onLine)
    {
        try
        {
            while (true)
            {
                string? line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

                sink.AppendLine(line);
                if (onLine is not null)
                {
                    try
                    {
                        onLine(line);
                    }
                    catch
                    {
                        // A callback must never stop the pipe from being drained.
                    }
                }
            }
        }
        catch (IOException)
        {
            // The process was killed while a read was pending.
        }
        catch (ObjectDisposedException)
        {
            // The process was disposed while a read was pending.
        }
    }

    private static async Task IgnoreFailureAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch
        {
            // Ignore.
        }
    }
}

/// <summary>Turns FFmpeg's stderr into a short, user-facing reason in the active UI language.</summary>
public static class FfmpegErrors
{
    private static readonly (string Needle, string MessageKey)[] KnownErrors =
    {
        ("matches no streams", "Error.NoAudioTrack"),
        ("does not contain any stream", "Error.NoAudioTrack"),
        ("output file #0 does not contain any stream", "Error.NoAudioTrack"),
        ("unknown encoder", "Error.Ffmpeg.UnknownEncoder"),
        ("no such file or directory", "Error.Ffmpeg.NoSuchFile"),
        ("permission denied", "Error.Ffmpeg.PermissionDenied"),
        ("no space left on device", "Error.Ffmpeg.NoSpace"),
        ("invalid data found when processing input", "Error.Ffmpeg.InvalidData"),
        ("moov atom not found", "Error.Ffmpeg.MoovNotFound"),
        ("filename too long", "Error.Ffmpeg.FilenameTooLong"),
        ("being used by another process", "Error.Ffmpeg.InUse"),
        ("cannot allocate memory", "Error.Ffmpeg.OutOfMemory"),
        ("error while opening encoder", "Error.Ffmpeg.EncoderInitFailed"),
        ("unable to find a suitable output format", "Error.Ffmpeg.UnknownOutputFormat"),
        ("conversion failed", "Error.Ffmpeg.EncodingFailed"),
        ("error while filtering", "Error.Ffmpeg.FilterFailed"),
        ("error reinitializing filters", "Error.Ffmpeg.FilterFailed"),
        ("invalid argument", "Error.Ffmpeg.InvalidArgument")
    };

    public static LocalizedText DescribeFailure(string standardError, int exitCode)
    {
        string text = standardError ?? "";
        string lower = text.ToLowerInvariant();
        foreach ((string needle, string messageKey) in KnownErrors)
        {
            if (lower.Contains(needle, StringComparison.Ordinal))
            {
                return new LocalizedText(messageKey);
            }
        }

        string? lastLine = null;
        foreach (string rawLine in text.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length > 0)
            {
                lastLine = line;
            }
        }

        if (string.IsNullOrEmpty(lastLine))
        {
            return new LocalizedText("Error.Ffmpeg.ExitCode", exitCode);
        }

        if (lastLine.Length > 160)
        {
            lastLine = lastLine[..157] + "...";
        }

        return new LocalizedText("Error.Ffmpeg.FailedWithLine", LocalizedText.Raw(lastLine));
    }
}
