using System.Text.RegularExpressions;

namespace TechLoungeOS;

internal static class WindowsUpdatePreservation
{
    internal sealed record Snapshot(string[] AbsentPayloads,string[] SystemApps);
    internal sealed record Difference(string Kind,string Name,string? Before,string? After);

    // Absence applies to the whole app family. An updated version of an existing
    // app is never a removal request. Leave ambiguous identities to the strict gate.
    internal static IEnumerable<Component> ReturnedOptions(ImageServicing.Package[] beforeApps,ImageServicing.Package[] afterApps,
        ImageServicing.Feature[] beforeFeatures,ImageServicing.Feature[] afterFeatures)
    {
        var ignoreCase=StringComparison.OrdinalIgnoreCase;
        foreach(var name in Policy.RemovableApps)
        {
            if(beforeApps.Any(p=>p.DisplayName.Equals(name,ignoreCase) || p.PackageName.StartsWith(name+"_",ignoreCase)))continue;
            var matches=afterApps.Where(p=>p.DisplayName.Equals(name,ignoreCase) || p.PackageName.StartsWith(name+"_",ignoreCase)).ToArray();
            if(matches.Length!=1 || matches[0].DisplayName!=name)continue;
            var publisher=name=="Clipchamp.Clipchamp"?"yxz26nhyzhsrt":"8wekyb3d8bbwe";
            var identity=@"\A"+Regex.Escape(name)+@"_[0-9]{1,5}(?:\.[0-9]{1,5}){3}_(?:neutral_~|x64_)_"+publisher+@"\z";
            if(Regex.IsMatch(matches[0].PackageName,identity,RegexOptions.CultureInvariant))
                yield return new Component("Appx",name);
        }
        foreach(var name in Policy.RemovableFeatures)
        {
            var source=beforeFeatures.Where(f=>f.FeatureName.Equals(name,ignoreCase)).ToArray();
            var updated=afterFeatures.Where(f=>f.FeatureName.Equals(name,ignoreCase)).ToArray();
            if(source is [{State:"Disabled"}] && updated is [{State:"Enabled"}] &&
                source[0].FeatureName==name && updated[0].FeatureName==name)
                yield return new Component("Feature",name);
        }
    }

    // Keep every mismatch before the strict gates throw, so one failure cannot hide others.
    // This is diagnostic evidence only; it neither authorises migrations nor edits the image.
    internal static Difference[] Differences(ImageServicing.Package[] beforeApps,ImageServicing.Package[] afterApps,
        ImageServicing.Feature[] beforeFeatures,ImageServicing.Feature[] afterFeatures,
        IReadOnlyDictionary<string,string> beforeConfig,IReadOnlyDictionary<string,string> afterConfig,
        Snapshot beforePayloads,Snapshot afterPayloads)
    {
        var result=new List<Difference>();
        foreach(var app in beforeApps.Where(a=>!afterApps.Any(b=>a.PackageName==b.PackageName)))
            result.Add(new("app",app.DisplayName,app.PackageName,null));
        foreach(var app in afterApps.Where(a=>!beforeApps.Any(b=>a.PackageName==b.PackageName)))
            result.Add(new("app",app.DisplayName,null,app.PackageName));
        foreach(var name in beforeFeatures.Select(f=>f.FeatureName).Union(afterFeatures.Select(f=>f.FeatureName),StringComparer.Ordinal))
        {
            var before=beforeFeatures.FirstOrDefault(f=>f.FeatureName==name)?.State;
            var after=afterFeatures.FirstOrDefault(f=>f.FeatureName==name)?.State;
            if(!string.Equals(before,after,StringComparison.OrdinalIgnoreCase))result.Add(new("feature",name,before,after));
        }
        var source=new Dictionary<string,string>(beforeConfig,StringComparer.OrdinalIgnoreCase);
        var target=new Dictionary<string,string>(afterConfig,StringComparer.OrdinalIgnoreCase);
        foreach(var name in source.Keys.Union(target.Keys,StringComparer.OrdinalIgnoreCase))
        {
            var before=source.GetValueOrDefault(name);var after=target.GetValueOrDefault(name);
            if(before!=after)result.Add(new("configuration",name,before,after));
        }
        foreach(var path in beforePayloads.AbsentPayloads.Except(afterPayloads.AbsentPayloads,StringComparer.OrdinalIgnoreCase))
            result.Add(new("security-payload",path,"absent","present"));
        foreach(var name in afterPayloads.SystemApps.Except(beforePayloads.SystemApps,StringComparer.OrdinalIgnoreCase))
            result.Add(new("system-app",name,"absent","present"));
        foreach(var name in beforePayloads.SystemApps.Except(afterPayloads.SystemApps,StringComparer.OrdinalIgnoreCase))
            result.Add(new("system-app",name,"present","absent"));
        return result.OrderBy(d=>d.Kind,StringComparer.Ordinal).ThenBy(d=>d.Name,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    // These cover Defender/security payloads which are not always provisioned Appx packages or optional features.
    private static readonly string[] Payloads=[@"Program Files\Windows Defender",@"ProgramData\Microsoft\Windows Defender",
        @"Windows\System32\SecurityHealthService.exe",@"Windows\System32\SecurityHealthSystray.exe",
        @"Windows\System32\WindowsPowerShell\v1.0\Modules\Defender"];
    internal static Snapshot Capture(string mount)=>new(Payloads.Where(p=>!Exists(Path.Combine(mount,p))).ToArray(),SystemApps(mount));
    internal static void Verify(string mount,Snapshot before,WindowsUpdateMigrations.Route? migration=null,
        VerifiedCompactSource? compact=null,IReadOnlyDictionary<string,string>? afterConfig=null)
    {
        if(compact!=null)
            compact.VerifyTarget(mount,afterConfig??throw new IOException("Missing updated COMPACT settings."));
        foreach(var absent in before.AbsentPayloads)
        {
            if(compact!=null && absent==VerifiedCompactSource.Folder)continue; // Exact contents checked above.
            if(Exists(Path.Combine(mount,absent)))throw new IOException("Preservation check: Windows update restored a removed security payload: "+absent+". No image will be exported.");
        }
        var after=SystemApps(mount);
        foreach(var app in after)
            if(!before.SystemApps.Contains(app,StringComparer.OrdinalIgnoreCase) && !WindowsUpdateMigrations.IsReviewedFramework(migration,mount,before,app))
                throw new IOException("Preservation check: Windows update added a system app: "+app+". No image will be exported.");
        foreach(var app in before.SystemApps.Except(after,StringComparer.OrdinalIgnoreCase))
            if(!WindowsUpdateMigrations.IsReviewedFramework(migration,mount,before,app,retired:true))
                throw new IOException("Preservation check: Windows update removed a source system app: "+app+". No image will be exported.");
    }
    // Only a missing path proves absence. Access errors must not pass a preservation check.
    internal static bool Exists(string path)
    {
        try { _=File.GetAttributes(path); return true; }
        catch(FileNotFoundException) { return false; }
        catch(DirectoryNotFoundException) { return false; }
        catch(UnauthorizedAccessException ex) { throw new IOException("Cannot check a protected Windows component. "+path,ex); }
    }
    private static string[] SystemApps(string mount)
    {
        var folder=Path.Combine(mount,@"Windows\SystemApps");if(!Directory.Exists(folder))return [];
        Policy.RequireUnlinkedPath(folder);
        return Directory.EnumerateDirectories(folder).Select(p=>Path.GetFileName(p)!).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
