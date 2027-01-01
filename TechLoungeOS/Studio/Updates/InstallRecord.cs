using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

// This index belongs to the Windows Installed apps entry for this user.
// The installer, uninstaller and the local updater share its path and ownership checks.
internal static class InstallRecord
{
    internal const string Product = "TechLoungeOS Builder";
    internal const string Main = "TechLoungeOS.Studio.exe";
    internal const string Remove = "Uninstall.exe";
    internal const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TechLoungeOS.Builder.Desktop";
    internal const string Gate = @"Local\TechLoungeOS.Builder.StudioUpdate";
    internal const string Index = "BuilderFiles";

    internal static string Hash(Stream input)
    {
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "");
    }

    internal static string FileHash(string path)
    {
        using var file = File.OpenRead(path);
        return Hash(file);
    }

    internal static string Location(RegistryKey key)
    {
        var dir = key.GetValue("InstallLocation") as string;
        if (string.IsNullOrWhiteSpace(dir) || !Path.IsPathRooted(dir) ||
            !string.Equals(dir, Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase) ||
            dir.Length <= 3 || dir[1] != ':' || dir[2] != '\\' ||
            key.GetValue("DisplayName") as string != Product ||
            key.GetValue("UninstallString") as string != "\"" + Path.Combine(dir, Remove) + "\"")
            throw new IOException("Builder’s installation details have changed. Check the installation folder.");
        return dir;
    }

    internal static string Child(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.Split('\\').Any(part =>
            part.Length == 0 || part.TrimEnd(' ', '.') != part || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new IOException("The package contains an invalid file name.");
        var path = Path.GetFullPath(Path.Combine(root, relative));
        if (!string.Equals(path, root + "\\" + relative, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The package contains an invalid file name.");
        return path;
    }

    internal static Dictionary<string,string> Files(RegistryKey key)
    {
        if (!(key.GetValue(Index) is byte[] bytes)) throw new IOException("The installation file list is missing.");
        return Parse(Encoding.UTF8.GetString(bytes), Location(key));
    }

    internal static Dictionary<string,string> Parse(string text, string root)
    {
        var files = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(text);
        while (reader.ReadLine() is string row)
        {
            if (row.Length < 66 || row[64] != '\t' || !row.Take(64).All(Uri.IsHexDigit))
                throw new IOException("The installation file list is damaged.");
            var name = row.Substring(65);
            Child(root, name);
            files.Add(name, row.Substring(0,64));
        }
        foreach (var name in new[]{Main, "TechLoungeOS.Studio.dll", "TechLoungeOS.Builder.dll", Remove})
            if (!files.ContainsKey(name)) throw new IOException("The installation file list is incomplete.");
        return files;
    }

    internal static void WriteFiles(RegistryKey key, Dictionary<string,string> files)
    {
        var text = string.Join("\n", files.Select(x => x.Value + "\t" + x.Key));
        key.SetValue(Index, Encoding.UTF8.GetBytes(text), RegistryValueKind.Binary);
    }
}
