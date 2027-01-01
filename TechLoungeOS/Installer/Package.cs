using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;

namespace BuilderSetup;

internal sealed class Space
{
    internal readonly long Bytes, Required, Free;
    internal long Shortfall => Math.Max(0, Required - Free);
    internal static string Exact(long bytes) => bytes.ToString("N0", CultureInfo.CurrentCulture) + (bytes == 1 ? " byte" : " bytes");
    internal static string Size(long bytes) => bytes >= 1L << 30
        ? $"{bytes / 1073741824d:N2} GB" : $"{bytes / 1048576d:N1} MB";

    internal Space(IEnumerable<long> lengths, long cluster, long available)
    {
        if (cluster < 1 || available < 0) throw new IOException("Windows could not read the drive’s free space.");
        checked
        {
            foreach (long length in lengths)
            {
                if (length < 0) throw new IOException("A package file has an invalid size.");
                Bytes += length;
                Required += (length + cluster - 1) / cluster * cluster;
            }
        }
        Free = available;
    }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool GetDiskFreeSpace(string root, out uint sectors, out uint bytes, out uint free, out uint clusters);

    internal static Space Read(string folder, IEnumerable<long> lengths)
    {
        var root = Path.GetPathRoot(folder);
        if (!GetDiskFreeSpace(root, out var sectors, out var bytes, out _, out _))
            throw new IOException("Choose a drive that is connected and ready.");
        return new Space(lengths, (long)sectors * bytes, new DriveInfo(root).AvailableFreeSpace);
    }
}

internal sealed class Package : IDisposable
{
    readonly ZipArchive archive;
    internal readonly Dictionary<string,string> Files;
    internal readonly Dictionary<string,ZipArchiveEntry> Entries = new(StringComparer.OrdinalIgnoreCase);
    internal IEnumerable<long> Lengths => Entries.Values.Select(entry => entry.Length);

    internal static Stream Embedded() => typeof(Package).Assembly.GetManifestResourceStream("Builder.zip")
        ?? throw new IOException("The installation files are missing. Open a complete copy of Builder Setup.");

    internal Package(Stream data)
    {
        archive = new ZipArchive(data, ZipArchiveMode.Read);
        try
        {
            var index = archive.GetEntry("Builder.sha256");
            if (index == null || index.Length > 1024 * 1024) throw new IOException("The setup file list is missing.");
            using var reader = new StreamReader(index.Open());
            Files = InstallRecord.Parse(reader.ReadToEnd(), @"C:\Builder");
            foreach (var item in archive.Entries)
            {
                if (item == index) continue;
                var name = item.FullName.Replace('/', '\\');
                if (!Files.ContainsKey(name)) throw new IOException("An unexpected file was found in the package.");
                Entries.Add(name, item);
            }
            if (Entries.Count != Files.Count) throw new IOException("The setup package is incomplete.");
        }
        catch { archive.Dispose(); throw; }
    }

    internal void Extract(string root, Action<long> progress, List<string> created)
    {
        long written = 0;
        var buffer = new byte[1024 * 256];
        foreach (var pair in Entries)
        {
            var file = InstallRecord.Child(root, pair.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            Deployment.CheckLocal(file);
            using var source = pair.Value.Open();
            using var target = new FileStream(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            created.Add(pair.Key);
            for (int n; (n = source.Read(buffer, 0, buffer.Length)) > 0;)
            {
                if (target.Position + n > pair.Value.Length) throw new IOException("An installer file has an unexpected size.");
                target.Write(buffer, 0, n);
                written += n;
                progress(written);
            }
            target.Position = 0;
            if (target.Length != pair.Value.Length || InstallRecord.Hash(target) != Files[pair.Key])
                throw new IOException("A file failed verification. Download Builder Setup again.");
        }
    }

    public void Dispose() => archive.Dispose();
}
