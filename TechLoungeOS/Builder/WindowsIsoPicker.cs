using Microsoft.Win32;
using System.Windows;

namespace TechLoungeOS;

public static class WindowsIsoPicker
{
    public static string? Choose(bool forUsb,Window? owner=null)
    {
        var dialog=new OpenFileDialog
        {
            Title=forUsb?"Choose a finished ISO for USB":"Choose an ISO to customise",
            Filter="Windows disc images (*.iso)|*.iso",
            CheckFileExists=true,CheckPathExists=true,Multiselect=false,RestoreDirectory=true
        };
        var accepted=owner==null?dialog.ShowDialog():dialog.ShowDialog(owner);
        return accepted==true && Path.GetExtension(dialog.FileName).Equals(".iso",StringComparison.OrdinalIgnoreCase)
            ?dialog.FileName:null;
    }
}
