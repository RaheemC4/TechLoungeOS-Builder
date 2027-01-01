using System.Text.Json;
using TechLoungeOS;

sealed class PackageSearch
{
    readonly SemaphoreSlim searching=new(1,1);
    readonly Dictionary<string,CatalogApp> results=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Task<PackageArtwork>> icons=new(StringComparer.OrdinalIgnoreCase);
    int latest;

    static readonly Lazy<CatalogApp[]> Snapshot=new(()=>{
        using var data=typeof(PackageSearch).Assembly.GetManifestResourceStream("Packages")!;
        return JsonSerializer.Deserialize<string[][]>(data)!.Select(p=>new CatalogApp(p[1],p[0],p[2])).ToArray();
    });

    public async Task<object> Search(string query)
    {
        // WinGet finishes its running command. Skip superseded searches waiting behind it.
        var request=Interlocked.Increment(ref latest);
        if(!await searching.WaitAsync(TimeSpan.FromSeconds(12)))throw new TimeoutException();
        try
        {
            if(request!=Volatile.Read(ref latest))return Array.Empty<object>();
            CatalogApp[] live;
            try{live=await AppCatalog.Search(query);}
            catch(NativeCommandException e) when(e.ExitCode==unchecked((int)0x8A150014)){live=[];}

            // The desktop CLI can truncate long names or omit IDs such as Notepad++.Notepad++.
            // This snapshot provides display metadata only. No result is run or installed.
            const StringComparison cmp=StringComparison.OrdinalIgnoreCase;
            bool Exact(CatalogApp a)=>a.Name.Equals(query,cmp)||a.Id.Equals(query,cmp);
            var extra=Snapshot.Value.Where(a=>Exact(a)||((live.Length==0||a.Id.Contains('+'))&&
                (a.Name.Contains(query,cmp)||a.Id.Contains(query,cmp))));
            var found=live.Concat(extra)
                .Where(a=>!RecommendedApps.IncludedInIso(a.Id)&&!AppCatalog.ExplicitArmVariant(a))
                .Select(a=>a with {Id=RecommendedApps.Identity(a.Id)})
                .DistinctBy(a=>a.Id,StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(Exact).Take(30).ToArray();
            lock(results)
            {
                if(results.Count+found.Length>300)results.Clear();
                foreach(var app in found)results[app.Id]=app;
            }
            return found.Select(a=>new{id=a.Id,name=a.Name});
        }
        finally{searching.Release();}
    }

    public Task<PackageArtwork> Icon(string? id)
    {
        lock(results)
        {
            // Only resolve identities from an actual result. A client cannot supply an icon URL.
            if(id==null||!results.TryGetValue(id,out var app))return Task.FromResult(PackageArtwork.Missing);
            var key=app.Id+"/"+app.Version;
            if(icons.TryGetValue(key,out var pending)&&(!pending.IsCompleted||pending.IsCompletedSuccessfully&&pending.Result.icon!=null))
                return pending;
            if(icons.Count>=200)icons.Clear();
            return icons[key]=PackageArtwork.Find(app);
        }
    }
}
