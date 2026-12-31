using System.Diagnostics;

namespace AudioGrab.Core;

/// <summary>Keeps track of the FFmpeg processes launched by AudioGrab for memory reporting and shutdown.</summary>
public static class ProcessTracker
{
    private static readonly object Gate = new();
    private static readonly Dictionary<int, Process> Tracked = new();

    public static void Track(Process process)
    {
        try
        {
            lock (Gate)
            {
                Tracked[process.Id] = process;
            }

            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                lock (Gate)
                {
                    Tracked.Remove(process.Id);
                }
            };
        }
        catch
        {
            // Tracking is only used for reporting; never let it break processing.
        }
    }

    public static void Untrack(Process process)
    {
        try
        {
            lock (Gate)
            {
                Tracked.Remove(process.Id);
            }
        }
        catch
        {
            // Ignore.
        }
    }

    public static long TrackedWorkingSetBytes()
    {
        List<Process> snapshot;
        lock (Gate)
        {
            snapshot = Tracked.Values.ToList();
        }

        long total = 0;
        foreach (Process process in snapshot)
        {
            try
            {
                process.Refresh();
                if (!process.HasExited)
                {
                    total += process.WorkingSet64;
                }
            }
            catch
            {
                // The process exited while reading its counters.
            }
        }

        return total;
    }

    public static long CurrentProcessWorkingSetBytes()
    {
        try
        {
            using Process current = Process.GetCurrentProcess();
            current.Refresh();
            return current.WorkingSet64;
        }
        catch
        {
            return 0;
        }
    }

    public static void KillAll()
    {
        List<Process> snapshot;
        lock (Gate)
        {
            snapshot = Tracked.Values.ToList();
        }

        foreach (Process process in snapshot)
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
                // Best effort during shutdown.
            }
        }
    }
}
