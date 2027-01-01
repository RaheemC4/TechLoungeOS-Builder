using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using TechLoungeOS;

// The browser host never runs elevated. Only an owned, single-update review can install,
// after independently rediscovering that exact offer and receiving native confirmation.
internal static class Program
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint hwnd,StringBuilder value,int length);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint GetProp(nint hwnd,string key);
    [STAThread]
    private static int Main(string[] args)
    {
        if(args is not [var handle,var id,var version]||!nint.TryParse(handle,out var owner)||owner==0||
           !int.TryParse(version,out var revision)||revision<0||
           !(Guid.TryParseExact(id,"D",out _)||Regex.IsMatch(id,@"\AKB[0-9]{6,8}\z")))return 1;
        using var identity=WindowsIdentity.GetCurrent();
        if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return 1;
        var title=new StringBuilder(128);
        GetWindowText(owner,title,title.Capacity);
        var desktop=title.ToString()=="TechLoungeOS Builder" && GetProp(owner,"TechLoungeOS.Builder.Desktop")!=0;
        var concept=title.ToString()=="TechLoungeOS Builder · Concept preview" && GetProp(owner,"TechLoungeOS.Builder.Preview")!=0;
        if(!desktop&&!concept)return 1;
        using var gate=new Mutex(true,@"Local\TechLoungeOS.Builder.UpdateReview",out var first);
        if(!first)return 1;
        var app=new App(false);
        app.InitializeComponent();
        var review=new PcUpgradeWindow(new PcUpgrade(),id,revision){
            ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner
        };
        new WindowInteropHelper(review){Owner=owner};
        return app.Run(review);
    }
}
