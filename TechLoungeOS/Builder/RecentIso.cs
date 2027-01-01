using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace TechLoungeOS;

// This identifies a source selection. Media validation still runs for every build.
public sealed record IsoStamp(long Bytes,long Written,long Changed,ulong Volume,ulong FileLow,ulong FileHigh)
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInfo
    {
        public long Creation,Access,Write,Change;
        public uint Attributes;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IdInfo
    {
        public ulong Volume,Low,High;
    }
    [DllImport("kernel32.dll",EntryPoint="GetFileInformationByHandleEx")]
    private static extern bool FileInfo(SafeFileHandle handle,int type,out BasicInfo value,int size);
    [DllImport("kernel32.dll",EntryPoint="GetFileInformationByHandleEx")]
    private static extern bool FileInfo(SafeFileHandle handle,int type,out IdInfo value,int size);

    // A remembered location must never trigger a network connection or hydrate a placeholder.
    internal static bool LocalName(string path)=>
        path is {Length:>6 and <32768} && char.IsAsciiLetter(path[0]) && path[1]==':' && path[2]=='\\' &&
        path.IndexOf(':',2)<0 && path.EndsWith(".iso",StringComparison.OrdinalIgnoreCase) &&
        Path.GetFullPath(path)==path && !path.Any(char.IsControl);

    internal static bool StorageError(Exception e)=>e is IOException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or System.Security.SecurityException;

    public static IsoStamp? Capture(string path)
    {
        try
        {
            if(!LocalName(path) || new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable))return null;
            const FileAttributes skip=FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Device|
                (FileAttributes)0x40000|(FileAttributes)0x400000; // Recall on open or on data access.
            for(int pos=path.IndexOf('\\',3);pos>=0;pos=path.IndexOf('\\',pos+1))
                if((File.GetAttributes(path[..pos])&skip)!=0)return null;
            if((File.GetAttributes(path)&(skip|FileAttributes.Directory))!=0)return null;
            using var file=File.OpenHandle(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(!FileInfo(file,0,out BasicInfo info,Marshal.SizeOf<BasicInfo>()) ||
               !FileInfo(file,18,out IdInfo id,Marshal.SizeOf<IdInfo>()))return null;
            var length=RandomAccess.GetLength(file);
            return length>0?new(length,info.Write,info.Change,id.Volume,id.Low,id.High):null;
        }
        catch(Exception e)when(StorageError(e)){return null;}
    }

    public void Confirm(string path)
    {
        if(Capture(path)!=this)throw new FileNotFoundException("This ISO has changed or is no longer available. Choose the file again.");
    }
}

public sealed record RecentIso(string Id,string Path,IsoStamp Stamp,bool Finished=false)
{
    public string State()
    {
        var current=IsoStamp.Capture(Path);
        return current is null?"missing":Stamp==current?"ready":"changed";
    }
}

// Store only the last successful local selection, never editions, release data or media contents.
public sealed class RecentIsoStore(string filename)
{
    public static RecentIsoStore ForUser()=>new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TechLoungeOS","Builder","recent-iso.json"));

    public RecentIso? Read()
    {
        try
        {
            using var file=File.Open(filename,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
            if(file.Length is 0 or >262144)return null;
            var value=JsonSerializer.Deserialize<RecentIso>(file);
            return value is {Stamp.Bytes:>0} && Guid.TryParseExact(value.Id,"N",out _) &&
                IsoStamp.LocalName(value.Path)?value:null;
        }
        catch(Exception e)when(IsoStamp.StorageError(e)||e is JsonException){return null;}
    }

    public bool Remember(string path,IsoStamp stamp)=>Store(path,stamp,false)!=null;
    internal string? Store(string path,IsoStamp stamp,bool finished)
    {
        string? temp=null;
        try
        {
            if(!IsoStamp.LocalName(path))return null;
            Directory.CreateDirectory(Path.GetDirectoryName(filename)!);
            var value=new RecentIso(Guid.NewGuid().ToString("N"),path,stamp,finished);
            temp=filename+"."+value.Id+".tmp";
            using(var output=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(output,value);
            File.Move(temp,filename,true);
            temp=null;
            return value.Id;
        }
        catch(Exception e)when(IsoStamp.StorageError(e)){return null;}
        finally
        {
            if(temp!=null)try{File.Delete(temp);}catch(Exception e)when(IsoStamp.StorageError(e)){}
        }
    }

    public bool Forget(string id)
    {
        try
        {
            if(Read()?.Id!=id)return false;
            File.Delete(filename);
            return true;
        }
        catch(Exception e)when(IsoStamp.StorageError(e)){return false;}
    }
}
