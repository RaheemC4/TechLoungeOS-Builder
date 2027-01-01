using System.Net;
using System.Net.Http;
using TechLoungeOS;

// Read-only local HTTP response fixture. Never sends a request or changes the source.
internal sealed class TransferFixture(string source) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StreamContent(File.OpenRead(source))});
    }
    internal static async Task Run(string file,string target,Action<bool,string> check)
    {
        target=Path.GetFullPath(target);
        Policy.RequireUnlinkedPath(target);
        var original=IsoStamp.Capture(file)??throw new IOException("Choose a local ISO.");
        if(Path.Exists(target)||new DriveInfo(Path.GetPathRoot(target)!).AvailableFreeSpace<(110L<<30)+original.Bytes)
            throw new IOException("Choose an unused local destination with enough space.");
        using var client=new HttpClient(new TransferFixture(file));
        var service=new MicrosoftIso(client);
        var link=MicrosoftIso.DirectLink("https://download.microsoft.com/test.iso") with{Sha256=BootableDrive.Hash(file)};
        long received=0;
        var result=await service.Download(link,target,new Callback<IsoDownloadProgress>(p=>received=p.Bytes),CancellationToken.None);
        var saved=IsoStamp.Capture(result.Path)??throw new IOException("Missing saved copy");
        check(result.PublishedHashMatched&&received==original.Bytes&&BootableDrive.Hash(result.Path)==link.Sha256,
            $"local transfer fixture, length and independent saved-file hash match for {received} bytes");
        var image=await new LocalIso(null).Select(false,download:result.Path);
        check(image.GetType().GetProperty("editions")!=null,"downloaded copy opens through the native reader");
        original.Confirm(file);
        saved.Confirm(result.Path);
        File.Delete(result.Path);
    }
}
