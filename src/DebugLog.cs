using System;
using System.Collections.Generic;
using System.Globalization;

// Only pass fixed descriptions and diagnostic values (counts, dimensions, status codes).
// Never pass clipboard or screen contents, file paths, request URLs or exception messages.
internal static class DebugLog
{
    internal const int Capacity = 400;
    private static readonly Queue<string> Entries = new Queue<string>();
    private static int revision;

    internal static int Revision { get { lock (Entries) return revision; } }

    internal static void Write(string area, string message)
    {
        lock (Entries)
        {
            var line = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) +
                "  [" + area + "]  " + message;
            if (Entries.Count == Capacity) Entries.Dequeue();
            Entries.Enqueue((line.Length > 320 ? line.Substring(0, 317) + "..." : line)
                .Replace('\r', ' ').Replace('\n', ' '));
            revision++;
        }
    }

    internal static void Error(string area, string safeMessage, Exception ex)
    {
        var cause = ex.GetBaseException();
        Write(area, safeMessage + " " + cause.GetType().Name +
            " (0x" + cause.HResult.ToString("X8", CultureInfo.InvariantCulture) + ").");
    }

    internal static string Snapshot(out int count, out int currentRevision)
    {
        lock (Entries)
        {
            count = Entries.Count;
            currentRevision = revision;
            return string.Join(Environment.NewLine, Entries);
        }
    }

    internal static string Export()
    {
        int count, currentRevision;
        return AppInfo.Name + " v" + AppInfo.Version + "  |  " +
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
            " local time" + Environment.NewLine + Snapshot(out count, out currentRevision);
    }

    internal static void Clear()
    {
        lock (Entries)
        {
            Entries.Clear();
            revision++;
        }
    }
}
