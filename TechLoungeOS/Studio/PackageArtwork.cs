using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TechLoungeOS;

sealed record PackageArtwork(string? icon,string? site=null)
{
    public static readonly PackageArtwork Missing=new(icon:null);
    static readonly SemaphoreSlim Downloads=new(5,5);
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false})
        {MaxResponseContentBufferSize=262144,Timeout=TimeSpan.FromSeconds(7)};

    // These hosts identify a directory, publisher or code forge, not a single application.
    static readonly HashSet<string> Shared=new(StringComparer.OrdinalIgnoreCase){
        "github.com","gitlab.com","codeberg.org","bitbucket.org","sourceforge.net","apps.microsoft.com",
        "microsoft.com","learn.microsoft.com","google.com","play.google.com","mozilla.org","apple.com",
        "proton.me","kde.org","adobe.com","support.microsoft.com","pypi.org","npmjs.com","archive.org"
    };

    static string Field(string yaml,string key)=>Regex.Match(yaml,
        @"(?m)^[ \t-]*"+key+@":[ \t]*['""]?([^'""\s]+)",RegexOptions.NonBacktracking).Groups[1].Value;

    static PackageArtwork Raster(byte[] data,string? site=null)
    {
        // Send bounded, inert images for decoding in the preview. Never forward HTML or SVG.
        string? type=data switch{
            [137,80,78,71,13,10,26,10,..]=>"png",
            [255,216,255,..]=>"jpeg",
            [0,0,1,0,..]=>"x-icon",
            [82,73,70,70,_,_,_,_,87,69,66,80,..]=>"webp",
            _=>null
        };
        return type==null?Missing:new("data:image/"+type+";base64,"+Convert.ToBase64String(data),site);
    }

    public static async Task<PackageArtwork> Find(CatalogApp app)
    {
        if(!Regex.IsMatch(app.Id,@"\A[A-Za-z0-9][A-Za-z0-9_+-]*(?:\.[A-Za-z0-9][A-Za-z0-9_+-]*)+\z")||
           !Regex.IsMatch(app.Version,@"\A[A-Za-z0-9][A-Za-z0-9.+_-]{0,99}\z"))return Missing;
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct=deadline.Token;
        if(!await Downloads.WaitAsync(TimeSpan.FromSeconds(9)))return Missing;
        try
        {
            var id=app.Id;
            var path=id.Replace('.','/');
            var manifest=$"https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/{char.ToLowerInvariant(id[0])}/{path}/{app.Version}/{id}.locale.en-US.yaml";
            var yaml=Encoding.UTF8.GetString(await Client.GetByteArrayAsync(manifest,ct));
            if(!Field(yaml,"PackageIdentifier").Equals(id,StringComparison.OrdinalIgnoreCase))return Missing;
            if(Uri.TryCreate(Field(yaml,"IconUrl"),UriKind.Absolute,out var url)&&
               url is {Scheme:"https",Port:443,UserInfo:"",Host:"raw.githubusercontent.com" or "cdn.winget.microsoft.com"})
            {
                try
                {
                    var bytes=await Client.GetByteArrayAsync(url,ct);
                    var hash=Field(yaml,"IconSha256");
                    if(hash.Length==0||Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash,StringComparison.OrdinalIgnoreCase))
                    {
                        var image=Raster(bytes);
                        if(image.icon!=null)return image;
                    }
                }
                catch(HttpRequestException){ /* Check the product site below. */ }
            }

            // Only the public domain goes to the icon service. Never request an arbitrary manifest host.
            var product=Field(yaml,"PackageUrl");
            if(!Uri.TryCreate(product.Length>0?product:Field(yaml,"PublisherUrl"),UriKind.Absolute,out var page)||
               page is not {Scheme:"https",Port:443,HostNameType:UriHostNameType.Dns,UserInfo:""})return Missing;
            var domain=page.IdnHost;
            var host=domain.StartsWith("www.",StringComparison.Ordinal)?domain[4..]:domain;
            if(!host.Contains('.')||Shared.Contains(host)||host.EndsWith(".local")||host.EndsWith(".localhost"))return Missing;
            if(product.Length==0&&!app.Id.Split('.').Any(part=>part.Equals(host.Split('.')[0],StringComparison.OrdinalIgnoreCase)))return Missing;
            return Raster(await Client.GetByteArrayAsync($"https://icons.bitwarden.net/{Uri.EscapeDataString(domain)}/icon.png",ct),domain);
        }
        catch(Exception e)when(e is HttpRequestException or OperationCanceledException or ArgumentException or FormatException)
        {return Missing;}
        finally{Downloads.Release();}
    }
}
