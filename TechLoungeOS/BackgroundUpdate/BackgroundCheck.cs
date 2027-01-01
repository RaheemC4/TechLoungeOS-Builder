using System.Diagnostics;

namespace TechLoungeOS.Updates;

internal static class BackgroundCheck
{
    internal delegate Task<ReadyUpdate?> Download(Version current, CancellationToken ct, Action<string>? progress,
        Func<UpdateManifest, string> createStage);

    private static Version Installed(string path)
    {
        UpdateCommit.ValidateInstall(path);
        var exe = Path.Combine(path, UpdateTrust.MainExe);
        UpdatePackage.Unlinked(exe);
        return Version.Parse(FileVersionInfo.GetVersionInfo(exe).FileVersion!);
    }

    internal static async Task<(string Status, string Version)> Run(string install, string state, bool firstInstall,
        Download download, Action<string> progress, CancellationToken ct)
    {
        UpdatePackage.Unlinked(install);
        if (firstInstall && Directory.Exists(install)) throw new IOException("Builder is already installed.");
        // Scheduled checks must never recreate an installation that the user removed.
        var current = firstInstall ? new Version(0, 0, 0, 0) : Installed(install);
        if (!firstInstall && BuilderRunning()) return ("Deferred while Builder is open", current.ToString());

        var stage = Path.Combine(state, Guid.NewGuid().ToString("N"));
        string CreateStage(UpdateManifest manifest)
        {
            var drive = new DriveInfo(Path.GetPathRoot(stage)!);
            var required = manifest.PackageBytes + manifest.Files.Sum(f => f.Bytes) * (firstInstall ? 1 : 2);
            if (drive.DriveType != DriveType.Fixed || drive.AvailableFreeSpace < required + (512L << 20))
                throw new IOException("Insufficient space on the local drive for a verified update.");
            UpdatePackage.Unlinked(stage);
            return Directory.CreateDirectory(stage).FullName;
        }

        try
        {
            progress("Checking the signed stable release");
            var update = await download(current, ct, progress, CreateStage);
            if (update is null) return ("Current", current.ToString());
            var verified = Path.Combine(stage, "verified");
            UpdateCommit.ValidateInstall(verified);
            ct.ThrowIfCancellationRequested();

            // Startup and the in-app updater take this same mutex. Never await while holding it.
            using var gate = UpdateCoordinator.Enter(install);
            if (BuilderRunning()) return ("Deferred while Builder is open", current.ToString());
            UpdateCoordinator.EnsureAppClosed(install);
            UpdatePackage.Unlinked(install);
            if (firstInstall)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(install)!);
                Directory.Move(verified, install); // Same local volume, fails if the target now exists.
            }
            else
            {
                var actual = Installed(install);
                if (actual >= Version.Parse(update.Manifest.Version)) return ("Current", actual.ToString());
                UpdateCommit.Apply(install, verified, update.Manifest);
            }
            var version = Installed(install).ToString();
            if (version != update.Manifest.Version) throw new IOException("Builder version failed readback.");
            return (firstInstall ? "Installed" : "Updated", version);
        }
        finally
        {
            if (Directory.Exists(stage)) UpdateStorage.DiscardStage(stage, state);
        }
    }

    // A standard account may be unable to inspect the full path of an elevated Builder.
    private static bool BuilderRunning()
    {
        var copies = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(UpdateTrust.MainExe));
        foreach (var copy in copies) copy.Dispose();
        return copies.Length != 0;
    }
}
