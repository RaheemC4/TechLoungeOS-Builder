using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace BuilderSetup;

internal sealed class Deployment
{
    readonly string keyName, programs;
    internal string StartName { get; private set; } = InstallRecord.Product;
    internal Deployment(string keyName, string programs)
    {
        this.keyName = keyName;
        this.programs = programs;
    }

    internal string Installed
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyName);
            return key == null ? null : InstallRecord.Location(key);
        }
    }

    // Walk from the volume down. Do not inspect a link's target or recall an offline file.
    internal static void CheckLocal(string path)
    {
        var current = Path.GetPathRoot(path);
        foreach (var part in path.Substring(current.Length).Split('\\'))
        {
            current = Path.Combine(current, part);
            try
            {
                var flags = File.GetAttributes(current);
                if (((int)flags & 0x441400) != 0)
                    throw new IOException("Choose a local folder outside linked or online-only storage.");
            }
            catch (FileNotFoundException) { return; }
            catch (DirectoryNotFoundException) { return; }
        }
    }

    internal static string LocalFolder(string text)
    {
        var path = text.Trim().TrimEnd('\\');
        if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 ||
            path.Substring(3).Split('\\').Any(part => part.Length == 0 || part.TrimEnd(' ','.') != part ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ||
            !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Enter a full folder path on a local drive.");
        var drive = new DriveInfo(Path.GetPathRoot(path));
        if (drive.DriveType != DriveType.Fixed || !drive.IsReady)
            throw new IOException("Choose a folder on a connected local drive.");
        CheckLocal(path);
        return path;
    }

    internal static string Destination(string text, Package package)
    {
        var path = LocalFolder(text);
        if (path.Length + package.Files.Keys.Max(k => k.Length) >= 248)
            throw new IOException("Choose a shorter folder path so all of Builder’s files fit.");
        if (File.Exists(path) || (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any()))
            throw new IOException("This folder already contains files. Choose a new or empty folder.");
        return path;
    }

    static void Exclusive(Action operation)
    {
        using var worker = new Mutex(false, InstallRecord.Gate);
        try
        {
            if (!worker.WaitOne(0)) throw new IOException("Another setup or update is running. Try again when it finishes.");
        }
        catch (AbandonedMutexException) { }
        try
        {
            using var gate = new Semaphore(1, 1, @"Local\TechLoungeOS.Builder.Desktop");
            if (!gate.WaitOne(0)) throw new IOException("Close Builder before continuing.");
            try
            {
                foreach (var name in new[]{"TechLoungeOS.Studio", "WindowsUpdateReview"})
                {
                    var processes = Process.GetProcessesByName(name);
                    foreach (var process in processes) process.Dispose();
                    if (processes.Length > 0) throw new IOException("Close Builder and its update window before continuing.");
                }
                operation();
            }
            finally { gate.Release(); }
        }
        finally { worker.ReleaseMutex(); }
    }

    string Shortcut(bool separate) => Path.Combine(programs, InstallRecord.Product + (separate ? " (Desktop)" : "") + ".lnk");

    string CreateLink(string root, bool separate)
    {
        Directory.CreateDirectory(programs);
        var path = Shortcut(separate);
        if (File.Exists(path)) throw new IOException("A Start menu shortcut already uses this name. Rename that shortcut and try again.");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        try
        {
            dynamic link = shell.CreateShortcut(path);
            try
            {
                link.TargetPath = Path.Combine(root, InstallRecord.Main);
                link.WorkingDirectory = root;
                link.Description = InstallRecord.Product;
                link.Save();
            }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        StartName = Path.GetFileNameWithoutExtension(path);
        return InstallRecord.FileHash(path);
    }

    static void RemoveEmpty(string path)
    {
        if (!Directory.Exists(path)) return;
        CheckLocal(path);
        if (!Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path, false);
    }

    static void CleanFolders(string root, IEnumerable<string> names, bool removeRoot)
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
            for (var dir = Path.GetDirectoryName(InstallRecord.Child(root, name)); !string.Equals(dir, root, StringComparison.OrdinalIgnoreCase); dir = Path.GetDirectoryName(dir))
                folders.Add(dir);
        foreach (var dir in folders.OrderByDescending(s => s.Length)) RemoveEmpty(dir);
        if (removeRoot) RemoveEmpty(root);
    }

    void RemoveLink(string digest, bool separate)
    {
        var path = Shortcut(separate);
        if (string.IsNullOrEmpty(digest) || !File.Exists(path)) return;
        CheckLocal(path);
        if (InstallRecord.FileHash(path) == digest) File.Delete(path);
    }

    internal void Install(string text, Package package, Action<int> progress)
    {
        Exclusive(() =>
        {
            if (Installed != null) throw new IOException("Builder is already installed. Remove that copy before installing again.");
            var root = Destination(text, package);
            var budget = Space.Read(root, package.Lengths);
            if (budget.Shortfall > 0) throw new IOException("There is no longer enough space. Choose another drive.");
            var created = !Directory.Exists(root);
            var separate = File.Exists(Shortcut(false));
            if (separate && File.Exists(Shortcut(true))) throw new IOException("The Start menu already has both Builder shortcuts.");
            string shortcut = "";
            bool registered = false;
            var written = new List<string>();
            try
            {
                Directory.CreateDirectory(root);
                CheckLocal(root);
                var last = -1;
                package.Extract(root, bytes =>
                {
                    int percent = (int)(bytes * 99 / budget.Bytes);
                    if (percent != last) progress(last = percent);
                }, written);
                shortcut = CreateLink(root, separate);
                using var key = Registry.CurrentUser.CreateSubKey(keyName);
                registered = true;
                key.SetValue("DisplayName", InstallRecord.Product);
                key.SetValue("DisplayVersion", FileVersionInfo.GetVersionInfo(Path.Combine(root, InstallRecord.Main)).ProductVersion ?? "0.2.4");
                key.SetValue("Publisher", "TechLoungeOS");
                key.SetValue("InstallLocation", root);
                key.SetValue("DisplayIcon", "\"" + Path.Combine(root, InstallRecord.Main) + "\",0");
                key.SetValue("UninstallString", "\"" + Path.Combine(root, InstallRecord.Remove) + "\"");
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
                key.SetValue("EstimatedSize", checked((int)((budget.Required + 1023) / 1024)));
                key.SetValue("CreatedFolder", created ? 1 : 0);
                key.SetValue("ShortcutHash", shortcut);
                key.SetValue("SeparateShortcut", separate ? 1 : 0);
                InstallRecord.WriteFiles(key, package.Files);
            }
            catch
            {
                if (registered) Registry.CurrentUser.DeleteSubKey(keyName, false);
                RemoveLink(shortcut, separate);
                foreach (var name in written)
                {
                    var file = InstallRecord.Child(root, name);
                    CheckLocal(file);
                    File.Delete(file);
                }
                CleanFolders(root, written, created);
                throw;
            }
        });
    }

    internal bool Uninstall(string expected, Action<int> progress)
    {
        bool remaining = false;
        Exclusive(() =>
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyName) ?? throw new IOException("Builder has already been removed.");
            var root = LocalFolder(InstallRecord.Location(key));
            if (!string.Equals(root, expected, StringComparison.OrdinalIgnoreCase)) throw new IOException("Builder’s location changed. Reopen setup.");
            var files = InstallRecord.Files(key);
            var created = key.GetValue("CreatedFolder") as int? == 1;
            var link = key.GetValue("ShortcutHash") as string;
            var separate = key.GetValue("SeparateShortcut") as int? == 1;
            var verified = new List<string>();
            int count = 0;
            // Preflight every owned file before deleting any. Keep changed files and unknown content.
            foreach (var pair in files)
            {
                var path = InstallRecord.Child(root, pair.Key);
                CheckLocal(path);
                if (File.Exists(path))
                {
                    using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
                    if (InstallRecord.Hash(input) == pair.Value) verified.Add(path);
                    else remaining = true;
                }
                progress(++count * 80 / files.Count);
            }
            count = 0;
            RemoveLink(link, separate);
            foreach (var file in verified.OrderBy(path => Path.GetFileName(path) == InstallRecord.Remove))
            {
                CheckLocal(file);
                File.Delete(file);
                progress(80 + ++count * 19 / verified.Count);
            }
            try { CleanFolders(root, files.Keys, created); }
            catch (IOException) { remaining = true; }
            catch (UnauthorizedAccessException) { remaining = true; }
            remaining |= Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any();
            key.Close();
            Registry.CurrentUser.DeleteSubKey(keyName, false);
        });
        return remaining;
    }
}
