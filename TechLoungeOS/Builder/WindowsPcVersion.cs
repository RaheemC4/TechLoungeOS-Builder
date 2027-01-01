using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace TechLoungeOS;

// Read the running client, never an ISO filename or a previous session's report.
public sealed record WindowsPcVersion(Version Version,string DisplayName,string Edition,string Architecture)
{
    public static WindowsPcVersion Read()
    {
        using var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        using var key=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        if(key?.GetValue("InstallationType") as string!="Client" ||
           !int.TryParse(key.GetValue("CurrentBuildNumber") as string,out var build) || build<10240 ||
           key.GetValue("UBR") is not int revision || revision<0 || key.GetValue("EditionID") is not string edition)
            throw new IOException("Windows client build information is unavailable.");
        var version=new Version(10,0,build,revision);
        var label=key.GetValue("DisplayVersion") as string;
        if(label is null || !System.Text.RegularExpressions.Regex.IsMatch(label,@"\A[0-9]{2}H[12]\z"))
            label=build<22000?"Windows 10":WindowsReleaseCatalog.DisplayName(version).Replace("Windows 11 ","");
        return new(version,label,edition,RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant());
    }

    public async Task<WindowsReleaseCatalog.VersionReport> Check(CancellationToken ct)
    {
        var report=await WindowsUpdateDownload.CheckDetails(Version,ct);
        ct.ThrowIfCancellationRequested();
        if(Read()!=this)throw new IOException("Windows changed during the check. Check again.");
        // An enablement path in Builder's x64 image rules isn't proof that Windows Update offers it to this device.
        return Architecture=="x64"?WindowsUpgradeRules.ForEdition(report,Edition):report with{Upgrade=null};
    }
}
