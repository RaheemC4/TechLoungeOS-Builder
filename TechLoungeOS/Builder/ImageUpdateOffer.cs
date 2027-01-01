using System.Security.Cryptography;
using System.Text;
using Release=TechLoungeOS.WindowsReleaseCatalog.Release;

namespace TechLoungeOS;

// Both the desktop and the elevated worker independently resolve the offer.
// No package location or executable supplied by the web interface is trusted.
internal sealed record ImageUpdateOffer(WindowsReleaseCatalog.VersionReport Report,Release Target,
    WindowsUpgradeRules.Offer? Upgrade,string? Warning,string? Key=null)
{
    internal static ImageUpdateOffer Select(Edition edition,Release[] releases,DateTimeOffset date)
    {
        var source=Version.Parse(edition.Version);
        var report=WindowsReleaseCatalog.Summarise(releases,source,date);
        var upgrade=edition.EditionId==null?null:WindowsUpgradeRules.ForEdition(report,edition.EditionId).Upgrade;
        var target=upgrade?.Target??report.LatestCompatible;
        var warning=WindowsUpdateMigrations.Warning(edition,target.Version,upgrade?.RuleId);
        if(warning!=null && upgrade!=null){
            // Prefer just the enablement package if this customised image
            // already contains the matching, published cumulative update.
            var today=DateOnly.FromDateTime(date.UtcDateTime);
            var paired=WindowsUpgradeRules.Find(releases.Where(r=>r.Type=="GA" || r.Version.Revision==source.Revision),source,today);
            if(paired?.RuleId==upgrade.RuleId && paired.Baseline.Version==source &&
                WindowsUpdateMigrations.Warning(edition,paired.Target.Version,paired.RuleId)==null)
                return new(report,paired.Target,paired,null);
            // A newer monthly release need not invalidate a previously reviewed
            // migration that Microsoft still publishes for this exact source.
            foreach(var route in WindowsUpdateMigrations.Reviewed(edition.Version)){
                var reviewed=Version.Parse(route.TargetVersion);
                if(route.RuleId!=upgrade.RuleId || reviewed>=target.Version ||
                    WindowsUpdateMigrations.Warning(edition,reviewed,route.RuleId)!=null)continue;
                var rows=releases.Where(r=>r.Type=="GA"||r.Version.Revision==reviewed.Revision);
                var prior=WindowsUpgradeRules.Find(rows,source,today);
                if(prior?.RuleId==route.RuleId && prior.Target.Version==reviewed)
                    return new(report,prior.Target,prior,null);
            }
        }
        return new(report,target,upgrade,warning);
    }

    internal static async Task<ImageUpdateOffer> Check(Edition edition,CancellationToken ct)
    {
        var offer=Select(edition,await WindowsUpdateDownload.Releases(ct),DateTimeOffset.UtcNow);
        if(offer.Warning!=null || offer.Target.Version<=Version.Parse(edition.Version))return offer;
        using var client=MicrosoftIso.CreateClient();
        var release=offer.Upgrade?.Baseline??offer.Target;
        var files=release.Version>Version.Parse(edition.Version)
            ?await WindowsUpdateDownload.Resolve(client,release,"x64",ct):[];
        var hashes=files.Select(f=>f.Sha256).ToList();
        if(offer.Upgrade!=null)hashes.Add(WindowsUpgradeRules.Get(offer.Upgrade.RuleId).Sha256);
        return offer.Bind(edition,hashes);
    }

    internal ImageUpdateOffer Bind(Edition edition,IEnumerable<string> hashes)
    {
        var values=hashes.ToArray();
        var reviewed=WindowsUpdateMigrations.Reviewed(edition.Version)
            .FirstOrDefault(r=>r.TargetVersion==Target.Version.ToString()&&r.RuleId==Upgrade?.RuleId);
        if(reviewed!=null&&!values.SequenceEqual(reviewed.PackageSha256,StringComparer.OrdinalIgnoreCase))
            return this with{Warning="Microsoft changed the files for this update. Keep your current Windows build to preserve its settings.",Key=null};
        var identity=string.Join('|',edition.Version,edition.EditionId,edition.ImageIndex,Target.Version,
            Target.KnowledgeBase,Upgrade?.RuleId,string.Join(',',values));
        return this with{Key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))};
    }

    internal void RequireSelection(string selection)
    {
        if(Warning!=null)throw new UpdateConflictException(Warning);
        if(Key==null || !string.Equals(selection,Key,StringComparison.Ordinal))
            throw new UpdateConflictException("The Windows update changed since your last check.");
    }

    internal async Task<WindowsImageUpdates.Plan> Download(Edition edition,string selection,string folder,
        Action<string> log,Action<string> stage,CancellationToken ct,Action<int,int,long,long>? progress=null)
    {
        RequireSelection(selection);
        var version=Version.Parse(edition.Version);
        stage(Upgrade!=null?"Downloading and verifying Windows release upgrade packages":
            "Downloading and verifying Windows cumulative update packages");
        var plan=Upgrade!=null
            ?await WindowsFeatureUpdateDownload.Prepare(folder,version,Upgrade,log,ct,progress:progress)
            :await WindowsUpdateDownload.Prepare(folder,version,Target,log,ct,progress:progress);
        Bind(edition,plan.Packages.Select(p=>p.Sha256)).RequireSelection(selection);
        return plan;
    }
}
