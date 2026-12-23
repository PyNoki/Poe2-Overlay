using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

// Keep the verified release metadata with this specific download through the UI handoff.
internal sealed class UpdatePackage
{
    internal readonly string FilePath;
    private readonly ReleaseChecker.Update release;

    internal UpdatePackage(string path, ReleaseChecker.Update update)
    {
        FilePath = path;
        release = update;
    }

    private void ApplyDownloadPolicy()
    {
        // Apply the Windows attachment policy to this Internet download. The trust
        // services can modify or quarantine the file, so check it again afterwards.
        try
        {
            var attachment = (IAttachmentExecute)new AttachmentServices();
            try
            {
                attachment.SetLocalPath(FilePath);
                attachment.SetSource(release.Url);
                attachment.Save();
            }
            finally { Marshal.FinalReleaseComObject(attachment); }
        }
        catch (COMException error) { throw new IOException("Windows could not approve the download.", error); }
    }

    internal void Start()
    {
        ApplyDownloadPolicy();
        using (var file = File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            UpdateDownloader.Verify(file, release);
            var info = FileVersionInfo.GetVersionInfo(FilePath);
            if (new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart) != release.Version ||
                release.Version <= ReleaseChecker.CurrentVersion)
                throw new IOException("Unexpected installer version.");

            // Launch through the shell so Windows can ask for confirmation. Setup
            // waits for the overlay to exit and restarts it only after a successful install.
            using (var installer = Process.Start(new ProcessStartInfo(FilePath, "/SP- /SILENT /NORESTART /OVERLAYUPDATE=1")
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(FilePath)
            }))
                if (installer == null) throw new IOException("Setup did not start.");
        }
    }

    [ComImport, Guid("4125DD96-E03A-4103-8F70-E0597D803B9C")]
    private class AttachmentServices { }

    // Windows SDK ShObjIdl_core.h, through IAttachmentExecute::Save.
    [ComImport, Guid("73DB1241-1E85-4581-8E4F-A81E1D0F8C57"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAttachmentExecute
    {
        void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetClientGuid(ref Guid guid);
        void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void SetSource([MarshalAs(UnmanagedType.LPWStr)] string source);
        void SetReferrer([MarshalAs(UnmanagedType.LPWStr)] string referrer);
        void CheckPolicy();
        void Prompt(IntPtr owner, int prompt, out int action);
        void Save();
    }
}
