using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace TechLoungeOS;

public static class IsoLocation
{
    public const string DefaultName="WINDOWS 11.ISO";

    [DllImport("shell32.dll",ExactSpelling=true)]
    private static extern int SHGetKnownFolderPath(in Guid id,uint flags,IntPtr token,out IntPtr path);

    public static string DefaultFolder()
    {
        // Follow a redirected Downloads folder without creating any directories.
        var downloads=new Guid("374DE290-123F-4565-9164-39C4925E467B");
        var result=SHGetKnownFolderPath(downloads,0,IntPtr.Zero,out var path);
        try
        {
            if(result>=0 && Marshal.PtrToStringUni(path) is {Length:>0} value)return value;
        }
        finally{Marshal.FreeCoTaskMem(path);}
        var fallback=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return string.IsNullOrEmpty(fallback)?Environment.GetFolderPath(Environment.SpecialFolder.UserProfile):fallback;
    }

    internal static string DefaultPath()=>Path.Combine(DefaultFolder(),DefaultName);

    internal static ProcessStartInfo? RevealCommand(string? completed)
    {
        if(completed is null||!Path.IsPathFullyQualified(completed)||
           !Path.GetExtension(completed).Equals(".iso",StringComparison.OrdinalIgnoreCase)||!File.Exists(completed))return null;
        return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"))
            {UseShellExecute=false,Arguments="/select,\""+completed+"\""};
    }

    internal static void ShowInFolder(Window owner,string? completed)
    {
        try
        {
            if(RevealCommand(completed) is { } command)
            {
                using var explorer=Process.Start(command);
                return;
            }
            MessageBox.Show(owner,"The saved ISO has moved or been deleted. Check the save location shown in Builder.","Find your ISO",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        catch(Exception e)when(e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            MessageBox.Show(owner,"Open this location in File Explorer to find your ISO.\n\n"+completed,"Find your ISO",MessageBoxButton.OK,MessageBoxImage.Information);
        }
    }
}
