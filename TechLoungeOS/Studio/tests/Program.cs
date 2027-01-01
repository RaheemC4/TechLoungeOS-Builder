using System.Text.Json;
using System.Diagnostics;
using System.IO.Pipes;
using System.Windows;
using TechLoungeOS;
using Microsoft.Web.WebView2.Core;

internal static class Program
{
    static void Check(bool test,string label){
        if(!test)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    // Optional real-media exercise. No physical drive or elevated helper is involved.
    static async Task Readback(string source,string temp,string? tool)
    {
        if(tool!=null&&!IsoTool.Approved(tool))throw new IOException("Supply the pinned Microsoft ISO tool.");
        temp=Path.GetFullPath(temp);
        if(Directory.Exists(temp)||new DriveInfo(Path.GetPathRoot(temp)!).AvailableFreeSpace<(100L<<30)+5*new FileInfo(source).Length)
            throw new IOException("Use a new, empty local scratch path with sufficient free space.");
        var initial=IsoStamp.Capture(source)??throw new IOException("Source unavailable.");
        var disk=new UsbDisk(500,"fixture","fixture","fixture","Test only",64_000_000_000,7,512,false,false,false,false,false,[]);
        var run=new ProcessRunner(Console.WriteLine);
        var workspace=new MediaWorkspace(temp,Path.Combine(Path.GetDirectoryName(temp)!,"logs"));
        var usb=new BootableDrive(run,Console.WriteLine);
        var watch=Stopwatch.StartNew();
        PreparedUsb prepared;
        try{
            if(tool==null)workspace.Create(temp);
            prepared=await usb.Prepare(source,tool==null?Path.Combine(temp,"job"):temp,disk,CancellationToken.None);
            Check(prepared.Files.Length>0&&BootableDrive.PlannedBootPartition(disk,prepared.Files)>0,"verified USB file tree and planned partitions");
            Console.WriteLine($"PREPARED {watch.Elapsed.TotalSeconds:F3}s {prepared.Files.Length} files {prepared.Bytes} bytes");
            if(tool==null){
                initial.Confirm(source);
                Check(BootableDrive.Hash(source)==prepared.IsoSha256,"input SHA-256 unchanged");
                return;
            }
        }finally{if(tool==null&&workspace.Created)workspace.Finish();}
        var export=Path.Combine(temp,"readback.iso");
        await IsoExport.Create(run,Path.Combine(temp,"media"),export,tool,Console.WriteLine,CancellationToken.None);
        var edition=await new BuildEngine(Console.WriteLine).Import(export);
        Check(edition.Any(),"verified exported ISO can be imported again");
        initial.Confirm(source);
        Check(BootableDrive.Hash(source)==prepared.IsoSha256,"input SHA-256 unchanged");
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args is ["--install-update",var lab]){
            try { InstallUpdateChecks.Run(lab,Check); return 0; }
            catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
        // Same named-pipe transport as the elevated worker. This fixture can only reject the final prompt.
        if(args is ["--decline",var key,var parent]){
            using var pipe=new NamedPipeClientStream(".",MediaWorker.Pipe(key),PipeDirection.InOut,PipeOptions.Asynchronous);
            pipe.Connect(5000);
            return MediaWorker.Serve(pipe,int.Parse(parent),message=>false).GetAwaiter().GetResult();
        }
        if(args is ["--readback",var iso,var scratch,var tool]){
            Readback(iso,scratch,tool).GetAwaiter().GetResult();
            return 0;
        }
        if(args is ["--prepare-only",var input,var work]){
            try{Readback(input,work,null).GetAwaiter().GetResult();return 0;}
            catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
        if(args is ["--transfer-fixture",var file,var target]){
            TransferFixture.Run(file,target,Check).GetAwaiter().GetResult();
            return 0;
        }
        if(args is ["--build-new-iso",var source,var index,var directory])
            return NativeIso.Run(source,int.Parse(index),directory).GetAwaiter().GetResult();
        if(args is ["--build-updated-iso",var upgradeSource,var upgradeIndex,var upgradeDirectory,var targetVersion])
            return NativeIso.Run(upgradeSource,int.Parse(upgradeIndex),upgradeDirectory,targetVersion).GetAwaiter().GetResult();
        if(args is ["--check-offers",var checkSource]){
            try{
                var local=new LocalIso(null);
                var selected=JsonSerializer.SerializeToElement(local.Select(false,download:checkSource).GetAwaiter().GetResult());
                var editions=selected.GetProperty("editions").EnumerateArray();
                var choice=editions.First();
                Console.WriteLine(choice);
                var offer=local.Read(selected.GetProperty("id").GetString()!,choice.GetProperty("index").GetInt32(),"updates").GetAwaiter().GetResult();
                Console.WriteLine(JsonSerializer.Serialize(offer));
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
        if(args.Length!=2)throw new ArgumentException("Provide the source ISO and an isolated test directory.");
        bool progressOnly=args[0]=="--progress-ui";
        bool download=args[0]=="--download-ui";
        var original=progressOnly||download?null:IsoStamp.Capture(args[0])??throw new Exception("Cannot identify local input.");
        if(download&&(Directory.Exists(args[1])||new DriveInfo(Path.GetPathRoot(Path.GetFullPath(args[1]))!).AvailableFreeSpace<(125L<<30)))
            throw new IOException("Use an unused download directory with sufficient free space.");
        var folder=Directory.CreateDirectory(args[1]).FullName;
        var store=new RecentIsoStore(Path.Combine(folder,"test-recent.json"));
        if(original!=null)Check(store.Remember(args[0],original),"test ISO shortcut");
        MediaPlan.CheckPackage();
        Console.WriteLine("PASS setup package");
        var app=new Application();
        var api=new StudioApi(true,store,new MediaJob(info=>{
            Check(info.Verb=="runas" && info.ArgumentList[0]=="--media","administrator request replaced by decline-only fixture");
            info.Verb="";info.UseShellExecute=false;info.CreateNoWindow=true;info.ArgumentList[0]="--decline";
            return Process.Start(info);
        }),download?new IsoTransfer(saveAs:name=>Task.FromResult<string?>(Path.Combine(folder,name))):null);
        var window=new Desktop(api,Path.Combine(folder,"test-profile")){
            ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-9000,Top=0,Width=1440,Height=920};
        int code=1;
        window.Loaded+=async (_,_)=>{
            try{
                await window.Ready.WaitAsync(TimeSpan.FromSeconds(25));
                await Test(window.View.CoreWebView2,api,folder,progressOnly,download);
                if(original!=null){original.Confirm(args[0]);Console.WriteLine("PASS original unchanged");}
                code=0;
            }catch(Exception e){Console.Error.WriteLine(e);}
            finally{window.Close();}
        };
        app.Run(window);
        return code;
    }

    static async Task Test(CoreWebView2 web,StudioApi api,string folder,bool progressOnly,bool download)
    {
        Task<string> Js(string text)=>web.ExecuteScriptAsync(text);
        async Task Wait(string condition,int count=80){
            for(int i=0;i<count;i++){
                if(await Js("!!("+condition+")")=="true")return;
                await Task.Delay(150);
            }
            throw new Exception(condition+" timed out "+await Js("[document.body.innerText.slice(0,900),window.failures,s.isoError]"));
        }
        async Task Click(string action){
            var selector="$('[data-do=\""+action+"\"]')";
            await Wait(selector+"&&!"+selector+".disabled");
            await Js(selector+".click()");
            await Task.Delay(200);
        }
        async Task Capture(string name){
            using var stream=File.Create(Path.Combine(folder,name+".png"));
            await web.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
        }
        await Js("window.failures=[];addEventListener('error',e=>failures.push(e.message+' '+e.lineno+' '+e.error?.stack));addEventListener('unhandledrejection',e=>failures.push(String(e.reason?.stack||e.reason)))");
        await Task.Delay(850);
        if(download){
            var timer=Stopwatch.StartNew();
            await Click("download");
            await Wait("modal.open && $('[data-do=get]')",230);
            Check(await Js("languages[s.downloadLang].id==='en-gb'")=="true","Microsoft UK package preselected");
            await Capture("catalogue");
            await Click("get");
            await Wait("s.view==='download'");
            for(int n=0;n<1800 && await Js("s.view==='download'")=="true";n++){
                if(n%10==0)Console.WriteLine(timer.Elapsed+" "+await Js("[$('#downloadStatus').innerText,$('#downloadNumber').innerText,$('#downloadWait').innerText]"));
                await Task.Delay(1000);
            }
            await Capture("downloaded");
            Check(await Js("s.view==='edit' && s.source?.editions?.length>0 && !modal.open")=="true",
                "live UK ISO saved and imported "+timer.Elapsed+" "+await Js("s.source||document.body.innerText.slice(-500)"));
            await Click("version");
            await Wait("!s.checking&&(s.checked||s.isoError)",260);
            await Capture("updates");
            Check(await Js("!failures.length&&s.checked&&!!s.isoReport.key")=="true","live update check after download "+await Js("s.isoError||s.isoReport"));
            await Click("updates");
            Check(await Js("s.updates&&selections().UpdateKey===s.isoReport.key")=="true","add update to downloaded ISO");
            await Click("updates");
            Check(await Js("!s.updates&&selections().UpdateKey===null")=="true","undo update to downloaded ISO");
            return;
        }
        if(progressOnly){
            WorkspaceChecks.Run(folder,Check);
            await ProgressChecks.Run(web,Capture,Check);
            await Js("edit()");
            await Click("download");
            await Wait("modal.open && $('[data-do=get]')",220);
            Check(await Js("languages.length>0 && $('.sheet').textContent.includes('United Kingdom')")=="true","live Microsoft catalogue and UK selection");
            await Capture("languages");
            await Click("language");
            Check(await Js("!!modal.querySelector('.choice[aria-pressed=true]')")=="true","current language visibly selected");
            await Click("language-back");
            await Click("close");
            await Js("downloadProblem('Microsoft declined this download request.')");
            await Task.Delay(350);
            await Capture("recovery");
            await Wait("modal.querySelector('[data-do=browse]') && modal.querySelector('[data-do=website]')");
            await Click("link");
            await Js("$('#isoLink').value='https://example.invalid/example.iso'");
            await Click("use-link");
            await Wait("s.view==='edit' && modal.open && $('#validation')?.textContent.includes('Microsoft')");
            await Click("close");
            await Js("$('#page').innerHTML='<strong id=downloadStatus></strong><strong id=downloadNumber></strong><div id=downloadBar><div></div></div>';paintDownload(99.1);paintDownload(100)");
            Check(await Js("$('#downloadNumber').textContent==='99%' && $('#downloadStatus').textContent.includes('Checking')")=="true","received bytes do not falsely signal verification");
            Check(await Js("failures.length")=="0","no JavaScript errors "+await Js("failures"));
            return;
        }
        await Capture("start");
        await Click("recent-edit");
        await Wait("s.source && !s.checking && !modal.open",650);
        Check(await Js("$('#specs .spec:last-child strong').textContent==='Choose at Finish'")=="true","choosing a source does not imply a USB choice");
        await Capture("image");
        Console.WriteLine("PASS real ISO metadata "+await Js("isoEdition()"));
        await Click("version");
        await Wait("!s.checking && (s.checked||s.isoError)",230);
        Check(await Js("s.checked")=="true","ISO update check "+await Js("s.isoError||s.isoReport"));
        await Capture("checked");
        if(await Js("isoEdition().label==='WINDOWS 11 IoT ENT - COMPACT'&&isoEdition().build==='26200.9457'")=="true"){
            Check(await Js("!s.isoReport.warning&&!!s.isoReport.key&&s.isoReport.target.build==='26300.9725'&&!s.updates")=="true",
                "plain COMPACT offers the tested build and leaves the decision to add it with the user");
            Check(await Js("['offline scanner','outbound firewall rule','File Explorer'].every(t=>document.querySelector('.isoUpdates').innerText.includes(t))")=="true",
                "the two approved changes are visible before selecting the update");
            await Click("updates");
            Check(await Js("s.updates&&selections().UpdateKey===s.isoReport.key&&isoEdition().label.endsWith('COMPACT')")=="true",
                "the reviewed update can be selected without switching edition");
            await Capture("compact-added");
            await Click("edition");
            await Click("set-edition:1");
            Check(await Js("!s.checked&&!s.updates&&isoEdition().label.endsWith('+ DEF')")=="true","explicit edition change clears earlier check");
            await Click("version");
            await Wait("!s.checking&&(s.checked||s.isoError)",260);
            Check(await Js("s.checked&&!!s.isoReport.key")=="true","separate reviewed edition can add update "+await Js("s.isoError||s.isoReport"));
            Check(await Js("!s.isoReport.advisory&&!document.querySelector('.isoUpdates').innerText.includes('offline scanner')")=="true",
                "COMPACT + DEF does not inherit the plain COMPACT disclosure");
        }
        if(await Js("!!s.isoReport.key")=="true"){
            await Click("updates");
            Check(await Js("s.updates&&selections().UpdateKey===s.isoReport.key")=="true","reviewed ISO update selected");
            await Click("version");
            await Wait("s.checked&&!s.checking",230);
            Check(await Js("s.updates")=="true","recheck retained the same reviewed update");
            if(await Js("s.source.editions.length>1")=="true"){
                var same=await Js("s.edition");
                await Click("edition");
                await Click("set-edition:"+same);
                Check(await Js("s.checked&&s.updates&&!!selections().UpdateKey")=="true","reselecting this edition keeps the optional update");
            }
            await Capture("added");
        }
        await Click("next");
        await Click("remove:0");
        await Click("next");
        await Click("app:0");
        await Click("next");
        await Click("design:3");
        await Click("tone:1");
        await Click("next");
        await Click("mode:1");
        Check(await Js("$('#specs .spec:last-child strong').textContent==='Save ISO'")=="true","summary follows the selected output");
        await Wait("saveFolder()?.Id");
        await Click("path");
        await Js("$('#filename').value='NUL.iso'");
        await Click("savePath");
        await Wait("modal.open && $('#validation').textContent.length>0");
        await Js("$('#filename').value='Windows 11 Home'");
        await Click("savePath");
        Check(await Js("s.output==='Windows 11 Home.iso' && !modal.open")=="true","invalid Windows names caught and optional extension added");
        await Js("s.output='Studio-check-"+Guid.NewGuid().ToString("N")+".iso';render()");
        await Capture("finish");
        await Click("start");
        await Wait("modal.open && $('[data-do=confirm]')");
        Check(await Js("modal.textContent.includes('temporary space')")=="true","review explains temporary storage before the build");
        await Capture("review");
        var data=await Js("selections()");
        var choices=JsonSerializer.Deserialize<Choices>(data)!;
        var plan=api.Resolve(choices);
        Check(choices.Mode==1 && choices.Removed.SequenceEqual(new[]{0}) && choices.Apps.Length==1 &&
            choices.Preset=="lighthouse-point.violet" && plan.Source!=plan.Output,"five steps and output mapping");
        await Click("confirm");
        await Wait("s.view==='run'");
        await Task.Delay(420);
        await Capture("progress");
        await Wait("s.view==='stopped'",320);
        Check(await Js("$('#title').textContent==='Build cancelled' && !s.activity.some(x=>x.includes('Waiting for your confirmation'))")=="true",
            "worker received real options and declined safely "+await Js("$('#page').innerText"));
        await Click("return");
        Check(await Js("failures.length")=="0","embedded UI and native requests "+await Js("failures"));
        await Js("s.checked=true;s.updates=true;s.isoReport={current:isoEdition(),target:{name:'26H2',build:'26300.10253'}};buildView()");
        await Js("paintJob({report:{Stage:'Build stopped',State:'failed',UpdateConflict:true,StageNumber:7,Overall:58,StagePercent:40,Detail:'Fixture preservation conflict',Diagnostics:'diagnostics.zip'},active:false,elapsed:90000,events:[],stages:['Requirements','Updates','Copy','Export','Installers','Mount','Customising Windows','Save','ISO','Verify']})");
        await Wait("s.view==='stopped' && $('#page').innerText.includes('Stage 7 of 10')");
        await Task.Delay(450);
        await Capture("conflict");
        await Click("skip-iso-update");
        Check(await Js("s.view==='edit' && !s.updates && s.removed.size===1 && s.added.size===1 && s.drive===null")=="true",
            "review without update retains the other selections and never starts a new job");
        await Js("s.isoReport.warning='Fixture update cannot preserve this edition.';chooseIsoUpdate()");
        Check(await Js("!s.updates && !releasePanel().includes('data-do=\"updates\"') && releasePanel().includes('Keeping your original Windows build')")=="true",
            "incompatible update cannot be added during review");
        await Js("resetVersion();render()");
        var work=Path.Combine(folder,"work");
        var options=plan.Options(work,Path.Combine(folder,"stage.iso"));
        Policy.Validate(options,requireIsoTool:false);
        Check(options.AnimatedWinPe && options.ExportIso && options.UseCurrentTweaksInstaller,"real build policy and setup");
        Check(options.UsbTargetBytes is null,"saving only an ISO has no USB size limit");
        Report? last=null;
        bool requested=false;
        await new MediaExecution(r=>last=r).Execute(plan,text=>{requested=text==null;return false;},CancellationToken.None);
        Check(requested && last?.State=="cancelled","new ISO skips the extra dialog and the test worker still declines "+last?.Detail);
        Check(MediaExecution.ReviewText(plan with{Previous=plan.Stamp})?.Contains("REPLACE")==true,"replacement requires confirmation");
        static void Reject(Action action,string label){
            try{action();throw new Exception("Accepted "+label);}catch(IOException){Console.WriteLine("PASS rejected "+label);}
        }
        Reject(()=>api.Resolve(choices with {Name=@"..\escape.iso"}),"path traversal");
        Reject(()=>(plan with{Choice=choices with{Name=Path.GetFileName(plan.Source)},Output=plan.Source,Previous=plan.Stamp}).Validate(),"overwriting the source ISO");
        var disk=new UsbDisk(500,"fixture","123","test","USB",64_000_000_000,7,512,false,false,false,false,false,[]);
        var both=plan with{Choice=choices with{Mode=2},Drive=disk};
        both.Validate();
        var direct=both with{Choice=choices with{Mode=0,Direct=true,Updates=false,UpdateKey=null},Output=null,Previous=null};
        direct.Validate();
        var custom=direct with{Choice=direct.Choice with{Direct=false}};
        custom.Validate();
        Check(both.Options(work,plan.Output!).UsbTargetBytes==disk.Size &&
            custom.Options(work,Path.Combine(folder,"usb.iso")).UsbTargetBytes==disk.Size,
            "both USB modes use the chosen drive capacity");
        Check(!custom.Options(work,Path.Combine(folder,"usb.iso")).ExportIso &&
            MediaExecution.ReviewText(direct)?.Contains("ERASE")==true && MediaExecution.ReviewText(both)?.Contains(plan.Output!)==true,"direct, customised and combined USB plans");
        Reject(()=>both.CheckDrive(disk with{SerialNumber="456"}),"swapped USB");
        Reject(()=>both.CheckDrive(disk with{IsBoot=true}),"boot disk");
        Reject(()=>both.CheckDrive(disk with{Volumes=[plan.Source[..1]]}),"USB containing source");
        await Click("mode:0");
        await Click("start");
        await Wait("modal.open && $('#question')?.textContent!=='Checking connected drives'",360);
        await Capture("usb");
        Check(await Js("$('#question').textContent==='Choose a USB drive'")=="true","read-only Windows disk inventory");
        if(await Js("!!$('[data-do=iso-instead]')")=="true"){
            await Click("iso-instead");
            Check(await Js("s.mode===1 && !s.drive && s.added.size===1 && !modal.open")=="true","no USB fallback retains choices");
        }else await Click("close");
        await Click("mode:2");
        var noDrive=JsonSerializer.Deserialize<Choices>(await Js("selections()"))!;
        try{api.Resolve(noDrive);throw new Exception("Missing USB accepted");}catch(IOException){Console.WriteLine("PASS missing drive rejected");}
        await Click("direct");
        await Click("direct-current");
        await Wait("s.direct && s.step===4 && !modal.open");
        Check(await Js("selections().Direct && selections().Mode===0")=="true","finished ISO shortcut");
        await Click("back");
        Check(await Js("!s.direct && s.mode===2 && s.added.size===1")=="true","return to edits");
        await Js("s.drive={id:'old'};s.disk=0;buildView();showResult({State:'failed',Stage:'USB failed',Saved:'fixture.iso',Writing:true},10000,[],recentIso.id)");
        await Task.Delay(350);
        await Capture("usb-retry");
        await Click("saved-usb");
        await Wait("s.direct && s.view==='edit' && s.step===4 && !modal.open && !s.drive",600);
        Check(await Js("!document.body.hasAttribute('data-job') && !$('#rail').inert && selections().Mode===0")=="true","retry opens direct USB with no drive preselected");
        await Click("back");
        Check(await Js("s.view==='edit' && s.added.size===1 && s.removed.size===1 && !s.drive")=="true","retry cannot restore old USB approval");
        Check(await Js("failures.length")=="0","no JavaScript errors "+await Js("failures"));
    }
}
