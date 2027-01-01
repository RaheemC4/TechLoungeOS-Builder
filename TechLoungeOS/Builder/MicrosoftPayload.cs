using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace TechLoungeOS;

// The caller validates the Microsoft origin, size and SHA-256 and owns the new file.
internal sealed record MicrosoftPayload(Uri Address,long Size,string Sha256)
{
    private sealed class RangeIgnoredException:Exception;

    internal async Task Fetch(HttpClient client,FileStream output,Action<long> received,CancellationToken ct)
    {
        const int chunk=64<<20;
        long completed=0;
        var gate=new object();
        // Each worker owns a disjoint range. A retry overwrites only its incomplete range.
        async ValueTask Part(int part,CancellationToken token)
        {
            bool ranged=part>=0;
            long start=ranged?part*(long)chunk:0,end=ranged?Math.Min(Size,start+chunk)-1:Size-1;
            var buffer=new byte[1<<20];
            for(int attempt=0;;attempt++){
                using var idle=CancellationTokenSource.CreateLinkedTokenSource(token);
                try{
                    using var request=new HttpRequestMessage(HttpMethod.Get,Address);
                    if(ranged)request.Headers.Range=new(start,end);
                    idle.CancelAfter(TimeSpan.FromSeconds(60));
                    using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,idle.Token);
                    response.EnsureSuccessStatusCode();
                    var headers=response.Content.Headers;
                    var range=headers.ContentRange;
                    bool whole=response.StatusCode==HttpStatusCode.OK && range==null && headers.ContentLength==Size;
                    if(response.RequestMessage?.RequestUri!=Address || headers.ContentEncoding.Count!=0)
                        throw new InvalidDataException("Microsoft returned an unexpected download location or format.");
                    if(ranged && whole)throw new RangeIgnoredException();
                    if(ranged ? response.StatusCode!=HttpStatusCode.PartialContent || range?.Unit!="bytes" ||
                        range.From!=start || range.To!=end || range.Length!=Size || headers.ContentLength!=end-start+1 : !whole)
                        throw new InvalidDataException("Microsoft’s download did not match the requested Windows package.");
                    using var input=await response.Content.ReadAsStreamAsync(idle.Token);
                    long position=start;
                    while(position<=end){
                        idle.CancelAfter(TimeSpan.FromSeconds(60));
                        int n=await input.ReadAsync(buffer.AsMemory(0,(int)Math.Min(buffer.Length,end+1-position)),idle.Token);
                        if(n==0)throw new EndOfStreamException("The Windows download ended early.");
                        await RandomAccess.WriteAsync(output.SafeFileHandle,buffer.AsMemory(0,n),position,token);
                        position+=n;
                        if(!ranged && position<Size)received(position);
                    }
                    lock(gate)received(completed+=end-start+1);
                    return;
                }catch(Exception ex)when(attempt<2 && !token.IsCancellationRequested &&
                    ex is OperationCanceledException or HttpRequestException{StatusCode:null or HttpStatusCode.RequestTimeout or >=HttpStatusCode.InternalServerError}
                        or HttpIOException or EndOfStreamException){
                    await Task.Delay(TimeSpan.FromSeconds(1<<attempt),token);
                }
            }
        }
        try{
            await Parallel.ForEachAsync(Enumerable.Range(0,checked((int)((Size+chunk-1)/chunk))),
                new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=ct},Part);
        }catch(RangeIgnoredException){
            // Some networks only return complete files. All range writers have
            // stopped before the single ordinary request takes over.
            ct.ThrowIfCancellationRequested();
            output.SetLength(0);
            completed=0;
            await Part(-1,ct);
        }
        output.Flush(true);
        output.Position=0;
        // Hash in disk-sized reads. SHA256.HashDataAsync on an unbuffered
        // FileStream otherwise issues about 1.5 million 4 KiB reads per ISO.
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var block=new byte[1<<20];
        int count;
        while((count=await output.ReadAsync(block,ct))!=0)digest.AppendData(block,0,count);
        if(output.Length!=Size || Convert.ToHexString(digest.GetHashAndReset())!=Sha256)
            throw new IOException("The download didn’t match Microsoft’s checksum. Try again.");
    }
}
