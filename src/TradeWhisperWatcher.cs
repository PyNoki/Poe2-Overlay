using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

internal sealed class TradeWhisperWatcher
{
    private const int BoundarySize = 128;
    private const int MaximumPollBytes = 64 * 1024;
    private static readonly Regex IncomingWhisper = new Regex(
        @"\A[0-9]{4}/[0-9]{2}/[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2} [0-9]+ [0-9a-fA-F]+ \[INFO Client [0-9]+\] @From[ \t]+[^:\r\n]+:[ \t]+[^ \t\r\n]",
        RegexOptions.CultureInvariant);

    private readonly byte[] partialLine = new byte[4096];
    private string path;
    private bool backgroundOnly;
    private bool hasCheckpoint;
    private FileInformation identity;
    private long position;
    private byte[] boundary;
    private int partialLength;
    private bool skipLine;

    internal bool HasLog { get { return path != null; } }

    internal void Configure(TradeChatSettings seller, Func<string> findLog)
    {
        // Off only disconnects our read-only log watcher. PoE2 owns its audio.
        string log = null;
        if (seller != null && seller.WhisperAlertsEnabled)
        {
            backgroundOnly = seller.WhisperBackgroundOnly;
            log = File.Exists(seller.ClientLogPath) ? seller.ClientLogPath : findLog();
        }
        SetPath(log);
    }

    internal void Poll(bool gameFocused, Action play)
    {
        // Consume focused whispers too, so switching windows cannot replay them.
        if (CheckForNewWhispers() && !(backgroundOnly && gameFocused))
            play();
    }

    private void SetPath(string path)
    {
        string absolutePath = null;
        try
        {
            if (!String.IsNullOrWhiteSpace(path))
                absolutePath = Path.GetFullPath(path.Trim());
        }
        catch (ArgumentException) { }
        catch (NotSupportedException) { }
        catch (IOException) { }
        catch (SecurityException) { }

        if (String.Equals(this.path, absolutePath, StringComparison.OrdinalIgnoreCase))
            return;

        this.path = absolutePath;
        hasCheckpoint = false;
        partialLength = 0;
        skipLine = false;
        boundary = null;

        // Establish the initial boundary now so the first timer tick can see any intervening writes.
        CheckForNewWhispers();
    }

    private bool CheckForNewWhispers()
    {
        if (path == null)
            return false;

        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                FileInformation current;
                if (!GetFileInformationByHandle(stream.SafeFileHandle, out current))
                    return false;

                long size = stream.Length;
                if (!hasCheckpoint || !SameFile(identity, current) || size < position || !HasSameBoundary(stream))
                {
                    // A new or replaced file can already have history. Only watch future records.
                    ResetCheckpoint(stream, current, size);
                    return false;
                }
                if (size == position)
                    return false;

                int count = (int)Math.Min(size - position, MaximumPollBytes);
                stream.Position = position;
                byte[] bytes = Read(stream, count);
                if (bytes == null || !SaveBoundary(stream, position + count))
                {
                    hasCheckpoint = false;
                    return false;
                }

                return ContainsWhisper(bytes);
            }
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (SecurityException) { return false; }
    }

    private void ResetCheckpoint(FileStream stream, FileInformation current, long size)
    {
        identity = current;
        hasCheckpoint = SaveBoundary(stream, size);
        partialLength = 0;
        // Ignore a record whose first bytes were already written before monitoring began.
        skipLine = hasCheckpoint && boundary.Length > 0 && boundary[boundary.Length - 1] != '\n';
    }

    private bool SaveBoundary(FileStream stream, long newPosition)
    {
        int count = (int)Math.Min(newPosition, BoundarySize);
        stream.Position = newPosition - count;
        byte[] result = Read(stream, count);
        if (result == null)
            return false;
        position = newPosition;
        boundary = result;
        return true;
    }

    private bool HasSameBoundary(FileStream stream)
    {
        stream.Position = position - boundary.Length;
        byte[] actual = Read(stream, boundary.Length);
        if (actual == null)
            return false;
        // File identity alone cannot identify a truncate-and-rewrite of the same file.
        for (int i = 0; i < boundary.Length; i++)
            if (actual[i] != boundary[i])
                return false;
        return true;
    }

    private bool ContainsWhisper(byte[] bytes)
    {
        bool found = false;
        foreach (byte value in bytes)
        {
            if (value == '\n')
            {
                if (!found && !skipLine && partialLength != 0)
                {
                    string text = Encoding.UTF8.GetString(partialLine, 0, partialLength);
                    found = IncomingWhisper.IsMatch(text.TrimStart('\uFEFF'));
                }
                partialLength = 0;
                skipLine = false;
            }
            else if (!skipLine)
            {
                if (partialLength == partialLine.Length)
                    skipLine = true;
                else
                    partialLine[partialLength++] = value;
            }
        }
        return found;
    }

    private static byte[] Read(FileStream stream, int length)
    {
        var result = new byte[length];
        int used = 0;
        while (used < length)
        {
            int count = stream.Read(result, used, length - used);
            if (count == 0)
                return null;
            used += count;
        }
        return result;
    }

    private static bool SameFile(FileInformation left, FileInformation right)
    {
        return left.VolumeSerial == right.VolumeSerial && left.IndexHigh == right.IndexHigh && left.IndexLow == right.IndexLow
            && left.Created.dwHighDateTime == right.Created.dwHighDateTime && left.Created.dwLowDateTime == right.Created.dwLowDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created;
        public System.Runtime.InteropServices.ComTypes.FILETIME Accessed;
        public System.Runtime.InteropServices.ComTypes.FILETIME Written;
        public uint VolumeSerial;
        public uint SizeHigh;
        public uint SizeLow;
        public uint LinkCount;
        public uint IndexHigh;
        public uint IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
}
