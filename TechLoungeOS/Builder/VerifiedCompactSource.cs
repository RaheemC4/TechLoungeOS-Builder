using System.Security.Cryptography;
using System.Text;

namespace TechLoungeOS;

// Created only from the private, read-locked source WIM. Never deserialised from a plan or UI message.
public sealed class VerifiedCompactSource
{
    internal const string TargetVersion = "10.0.26300.9725";
    private const string SourceVersion = "10.0.26200.9457";
    internal const string Folder = @"Program Files\Windows Defender";
    private const string Explorer = "MicrosoftWindows.60909653.Filons_cw5n1h2txyewy";
    private const string SourceHash = "3984797449ED28BE82A5FF997B98B5050D6BDA2BAFE094476F7FDECDF0F4AB85";
    private const string BeforeHash = "1983AED182B2904B57DF6465A6EEA131B5D11191CD7B97FC98A9A561B74308A8";
    private const string AfterHash = "307C3B7B4DCD7B8313D417BB850FDC9611CAABD0849272C5893391F95B4AC6C0";
    private const string ScannerHash = "5D84674FAF0278C025CB7ECE461CD19F83359334118DFC1BE73BF9E592E44529";
    private const string ExplorerHash = "CF6C49023760F87188316BD26F539D64019F47491D3A8E387A4568E34D60535F";
    private static readonly string[] Extensions = [
        "MicrosoftWindows.61869720.Voiess_cw5n1h2txyewy", "MicrosoftWindows.61869721.Livtop_cw5n1h2txyewy",
        "MicrosoftWindows.61869722.Speion_cw5n1h2txyewy", "MicrosoftWindows.61869836.InpApp_cw5n1h2txyewy"
    ];

    private VerifiedCompactSource() {}

    internal static bool Matches(Edition edition) =>
        edition is { ImageIndex: 1, Architecture: "9", EditionId: "IoTEnterprise", Version: SourceVersion } &&
        edition.ImageName.Trim().Equals("WINDOWS 11 IoT ENT - COMPACT", StringComparison.OrdinalIgnoreCase);

    internal static async Task<VerifiedCompactSource?> Identify(Edition edition, FileStream source, CancellationToken ct)
    {
        if (!Matches(edition) || source.Position != 0 || source.Length != 4_945_311_108L) return null;
        var digest = await SHA256.HashDataAsync(source, ct);
        return Convert.ToHexString(digest) == SourceHash ? new VerifiedCompactSource() : null;
    }

    private static string Fingerprint(IReadOnlyDictionary<string,string> settings)
    {
        var rows = settings.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key + "=" + pair.Value);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', rows))));
    }

    internal void RequireSource(WindowsUpdateMigrations.Route? route, string mount, string? edition,
        IReadOnlyDictionary<string,string> settings, WindowsUpdatePreservation.Snapshot payloads)
    {
        if (route is not { RuleId: "win11-26h2-x64", SourceVersion: SourceVersion, TargetVersion: TargetVersion } ||
            !WindowsUpdateMigrations.Reviewed(route.SourceVersion).Any(r => ReferenceEquals(r, route)) ||
            edition != "IoTEnterprise" || Fingerprint(settings) != BeforeHash ||
            payloads.AbsentPayloads is not [Folder, @"ProgramData\Microsoft\Windows Defender"])
            throw new UpdateConflictException("This COMPACT image or update differs from the tested version. Keep the original Windows build.");
        RequireExtensions(mount, updated: false);
    }

    internal void VerifyTarget(string mount, IReadOnlyDictionary<string,string> settings)
    {
        if (Fingerprint(settings) != AfterHash)
            throw new UpdateConflictException("The updated COMPACT settings differ from the tested version.");
        RequireExtensions(mount, updated: true);
        RequireScanner(mount);
    }

    private static void RequireExtensions(string mount, bool updated)
    {
        if (WindowsUpdatePreservation.Exists(Path.Combine(mount, @"Program Files (x86)\Windows Defender")))
            throw new UpdateConflictException("The update would change a removed Windows component.");
        var folder = Path.Combine(mount, @"Windows\SystemApps\SxS");
        Policy.RequireUnlinkedPath(folder);
        var names = Directory.EnumerateDirectories(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal);
        var expected = updated ? Extensions.Prepend(Explorer) : Extensions;
        if (!names.SequenceEqual(expected, StringComparer.Ordinal))
            throw new UpdateConflictException("The Windows system packages differ from the tested COMPACT image.");
        if (updated)
            RequireFile(Path.Combine(folder, Explorer, "AppxManifest.xml"), 11967, ExplorerHash);
    }

    internal static void RequireScanner(string mount)
    {
        var root = Path.Combine(mount, Folder);
        var offline = Path.Combine(root, "Offline");
        var file = Path.Combine(offline, "OfflineScannerShell.exe");
        Policy.RequireUnlinkedPath(offline);
        if (!Directory.EnumerateFileSystemEntries(root).SequenceEqual([offline], StringComparer.Ordinal) ||
            !Directory.EnumerateFileSystemEntries(offline).SequenceEqual([file], StringComparer.Ordinal))
            throw new UpdateConflictException("The update added more than the reviewed offline scanner to COMPACT.");
        RequireFile(file, 634208, ScannerHash);
    }

    private static void RequireFile(string path, long length, string expected)
    {
        Policy.RequireUnlinkedPath(Path.GetDirectoryName(path)!);
        SourcePreservation.RequireImageFile(path, length, length);
        if (BootableDrive.Hash(path) != expected)
            throw new UpdateConflictException("A Windows component differs from the version tested with COMPACT.");
    }
}
