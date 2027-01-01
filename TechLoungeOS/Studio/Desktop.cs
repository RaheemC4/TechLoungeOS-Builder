using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TechLoungeOS;

internal sealed class Desktop : Window
{
    internal const string Home="https://builder.invalid/";
    internal static nint WindowHandle {get;private set;}
    internal readonly WebView2 View=new(){DefaultBackgroundColor=System.Drawing.Color.FromArgb(33,32,39)};
    readonly StudioApi api;
    readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task Ready=>ready.Task;

    [STAThread]
    public static int Main(string[] args)
    {
        if(args is ["--media",var token,var parent] && Guid.TryParseExact(token,"N",out _) && int.TryParse(parent,out var pid))
            return MediaWorker.Connect(token,pid).GetAwaiter().GetResult();
        using var instance=new BuilderWindow("Desktop");
        if(!instance.Start())return 0;
        var app=new Application();
        var window=new Desktop(new StudioApi());
        window.SourceInitialized+=(_,_)=>instance.Attach(WindowHandle);
        window.Loaded+=async (_,_)=>{
            try { await window.Ready; }
            catch(Exception ex){
                MessageBox.Show(window,"Builder couldn't load its interface. "+ex.Message,"TechLoungeOS Builder",MessageBoxButton.OK,MessageBoxImage.Error);
                window.Close();
            }
        };
        return app.Run(window);
    }

    internal Desktop(StudioApi api,string? profile=null)
    {
        this.api=api;
        Title="TechLoungeOS Builder";
        Icon=new BitmapImage(new Uri("pack://application:,,,/TechLoungeOS.Studio;component/Builder.ico"));
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var area=SystemParameters.WorkArea;
        Width=Math.Min(1440,area.Width);Height=Math.Min(940,area.Height);
        MinWidth=Math.Min(800,area.Width); MinHeight=Math.Min(570,area.Height);
        Background=new SolidColorBrush(Color.FromRgb(33,32,39));
        Content=View;
        SourceInitialized+=(_,_)=>{WindowHandle=new WindowInteropHelper(this).Handle;WindowsChrome.Apply(this);};
        Closing+=(_,e)=>{
            if(!api.Busy)return;
            e.Cancel=true;
            MessageBox.Show(this,"Builder is working. Use Stop or Cancel inside Builder and wait for cleanup before closing. Keep the PC on and the USB connected.",
                Title,MessageBoxButton.OK,MessageBoxImage.Information);
        };
        Closed+=(_,_)=>{View.Dispose();api.Dispose();};
        Loaded+=async (_,_)=>{
            try{
                var data=profile??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TechLoungeOS","Builder","Interface");
                var env=await CoreWebView2Environment.CreateAsync(null,data);
                await View.EnsureCoreWebView2Async(env);
                var browser=View.CoreWebView2;
                browser.Settings.AreDevToolsEnabled=false;
                browser.Settings.AreDefaultContextMenusEnabled=false;
                browser.Settings.AreBrowserAcceleratorKeysEnabled=false;
                browser.Settings.IsStatusBarEnabled=false;
                browser.Settings.AreHostObjectsAllowed=false;
                browser.Settings.IsWebMessageEnabled=false;
                browser.Settings.IsZoomControlEnabled=true;
                bool opened=false;
                browser.NavigationStarting+=(_,e)=>{e.Cancel=e.Uri!=Home || opened;opened=true;};
                browser.NewWindowRequested+=(_,e)=>e.Handled=true;
                browser.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
                browser.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
                browser.WebResourceRequested+=Respond;
                browser.NavigationCompleted+=(_,e)=>{
                    if(e.IsSuccess)ready.TrySetResult();
                    else ready.TrySetException(new IOException("The local page could not open. "+e.WebErrorStatus));
                };
                browser.Navigate(Home);
            }catch(Exception ex){ready.TrySetException(ex);}
        };
    }

    // All documents and requests stay in this WebView. There is no listening port.
    async void Respond(object? sender,CoreWebView2WebResourceRequestedEventArgs e)
    {
        var request=e.Request;
        if(request.Uri.StartsWith("data:",StringComparison.Ordinal))return;
        using var pending=e.GetDeferral();
        var env=View.CoreWebView2.Environment;
        CoreWebView2WebResourceResponse Reply(Stream? body,int code,string mime) =>
            env.CreateWebResourceResponse(body,code,code==200?"OK":"Unavailable","Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Type: "+mime);
        try{
            if(request.Uri==Home && request.Method=="GET" && e.ResourceContext==CoreWebView2WebResourceContext.Document){
                var stream=typeof(Desktop).Assembly.GetManifestResourceStream("Builder.html")??throw new IOException("Missing Builder interface.");
                e.Response=Reply(stream,200,"text/html; charset=utf-8");
                return;
            }
            if(!request.Uri.StartsWith(Home,StringComparison.Ordinal) || View.Source?.AbsoluteUri!=Home ||
                !request.Headers.Contains("X-Builder") || request.Headers.GetHeader("X-Builder")!="1"){
                e.Response=Reply(null,403,"text/plain");return;
            }
            var route=request.Uri[Home.Length..];
            string? Header(string key)=>request.Headers.Contains(key)?request.Headers.GetHeader(key):null;
            string? payload=null;
            if(route is "build" or "download-link" && request.Method=="POST" && request.Content!=null){
                using var reader=new StreamReader(request.Content);
                var buffer=new char[32769];
                int n=reader.ReadBlock(buffer,0,buffer.Length);
                if(n==buffer.Length)throw new InvalidDataException("Too many options.");
                payload=new string(buffer,0,n);
            }
            var result=await api.Handle(route,request.Method,Header,payload);
            var bytes=result as byte[]??JsonSerializer.SerializeToUtf8Bytes(result);
            if(IsLoaded)e.Response=Reply(new MemoryStream(bytes),200,result is byte[]?"image/jpeg":"application/json; charset=utf-8");
        }
        catch(Exception ex){
            if(IsLoaded)e.Response=Reply(new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new{error=ex.Message})),
                ex is FileNotFoundException?410:400,"application/json; charset=utf-8");
        }
    }
}
