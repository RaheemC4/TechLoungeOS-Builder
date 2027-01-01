using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using TechLoungeOS;

// One instance per media worker. Never sweep old jobs, other directories on the
// drive, the destination ISO, replacement backups or externally supplied files.
internal sealed class MediaWorkspace(string root,string logs)
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
    static extern bool CreateDirectoryW(string path,nint security);

    FileStream? ownership;
    string? createdParent;
    internal bool Created=>ownership!=null;
    internal string? Archive {get;private set;}
    internal void Create(string path)
    {
        if(Created || Path.GetFullPath(path)!=root || !Path.IsPathFullyQualified(root))
            throw new IOException("The temporary folder changed. Choose a new build.");
        Policy.RequireUnlinkedPath(root);
        var parent=Path.GetDirectoryName(root)!;
        if(Path.GetFileName(parent)=="TechLoungeOS-Work" && CreateDirectoryW(parent,0))
            createdParent=parent;
        else Directory.CreateDirectory(parent);
        Policy.RequireUnlinkedPath(parent);
        // Directory.CreateDirectory alone would also accept a pre-existing folder.
        if(!CreateDirectoryW(root,0))throw new IOException("Builder couldn’t reserve a new temporary folder.");
        ownership=new FileStream(Path.Combine(root,".builder-owner"),FileMode.CreateNew,FileAccess.Write,FileShare.None);
    }

    static void CheckMounts(string root)
    {
        using var mounts=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WIMMount\Mounted Images");
        if(mounts==null)return; // No registered Windows image mounts on a fresh host.
        foreach(string key in mounts.GetSubKeyNames()){
            using var entry=mounts.OpenSubKey(key);
            if(entry==null)throw new IOException("Windows image mounts changed during cleanup.");
            foreach(var name in new[]{"Mount Path","WIM Path"})
                if(entry.GetValue(name) is string path &&
                    path.Contains(root,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Windows still has a mounted image from this job.");
        }
    }

    // Reject links and non-empty DISM mounts before enumerating their contents.
    static void Collect(DirectoryInfo directory,List<FileInfo> files,List<DirectoryInfo> folders)
    {
        foreach(var entry in directory.EnumerateFileSystemInfos()){
            if((entry.Attributes&FileAttributes.ReparsePoint)!=0)
                throw new IOException("A linked file or folder needs review.");
            if(entry is DirectoryInfo child){
                if((child.Name.Equals("mount",StringComparison.OrdinalIgnoreCase) || child.Name.StartsWith("compatibility-pe-",StringComparison.OrdinalIgnoreCase))
                    && child.EnumerateFileSystemInfos().Any())
                    throw new IOException("Windows has not released the mounted image.");
                Collect(child,files,folders);
                folders.Add(child);
            }else files.Add((FileInfo)entry);
        }
    }

    internal string Finish(bool recoveryRequired=false)
    {
        using var owner=ownership??throw new IOException("This worker does not own the temporary files.");
        ownership=null;
        if(recoveryRequired)throw new IOException("Windows couldn’t release a mounted image. Keep the workspace for recovery.");
        Policy.RequireUnlinkedPath(root);
        CheckMounts(root);
        var files=new List<FileInfo>();
        var folders=new List<DirectoryInfo>();
        Collect(new DirectoryInfo(root),files,folders);
        var diagnostics=files.Where(file=>{
            var relative=Path.GetRelativePath(root,file.FullName);
            return !relative.StartsWith(@"media\",StringComparison.OrdinalIgnoreCase) &&
                (file.Extension.ToLowerInvariant() is ".log" or ".json" || relative is "health-before.txt" or "health-after.txt"
                    or @"windows-update\asset-repair\original-store.jpg");
        }).ToHashSet();
        Exception? issue=null;
        try{
            Policy.RequireUnlinkedPath(logs);
            Directory.CreateDirectory(logs);
            var archive=Path.Combine(logs,Path.GetFileName(root)+".zip");
            using(var zip=ZipFile.Open(archive,ZipArchiveMode.Create)){
                foreach(var file in diagnostics)
                    zip.CreateEntryFromFile(file.FullName,Path.GetRelativePath(root,file.FullName).Replace('\\','/'),CompressionLevel.Fastest);
            }
            Archive=archive;
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            // Keep the originals if the log drive is full or a diagnostic is locked.
            issue=new IOException("The original logs are still in the workspace. "+ex.Message,ex);
        }
        // A single locked installer or protected WinPE file must not strand the
        // rest of the image. Mount and ownership checks always stop the whole job.
        Policy.RequireUnlinkedPath(root);
        CheckMounts(root);
        foreach(var file in files){
            if(file.FullName==owner.Name || (Archive==null && diagnostics.Contains(file)))continue;
            Policy.RequireUnlinkedPath(file.DirectoryName!);
            try{
                file.Refresh();
                if(!file.Exists)continue;
                if((file.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("A linked file needs review.");
                if(file.IsReadOnly)file.IsReadOnly=false;
                file.Delete();
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){issue??=ex;}
        }
        foreach(var directory in folders){
            Policy.RequireUnlinkedPath(directory.FullName);
            try{
                // The ISO copy also carries read-only flags on directories.
                // Only clear this bit on an empty folder inside this job.
                directory.Refresh();
                if(!directory.Exists)continue;
                if((directory.Attributes&FileAttributes.ReadOnly)!=0 && !directory.EnumerateFileSystemInfos().Any())
                    directory.Attributes&=~FileAttributes.ReadOnly;
                directory.Delete(false);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){issue??=ex;}
        }
        if(issue!=null)throw new IOException(issue.Message,issue);
        owner.Dispose();
        File.Delete(owner.Name);
        Directory.Delete(root,false);
        if(createdParent!=null){
            // The parent can be shared with another job. Remove only an empty
            // folder we created ourselves, never any of its remaining contents.
            try{Policy.RequireUnlinkedPath(createdParent); Directory.Delete(createdParent,false);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
        return Archive!;
    }
}
