using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using TechLoungeOS;

internal static class ProgressChecks
{
    internal static async Task Run(CoreWebView2 web,Func<string,Task> capture,Action<bool,string> check)
    {
        var choice=new Choices("sample",1,false,1,null,"USB",null,"Windows 11.iso",[],[],0,0,null,null,true);
        var progress=new MediaProgress(choice);
        var stamp=new IsoStamp(1,2,3,4,5,6);
        var plan=new MediaPlan(choice,"input.iso",stamp,new Edition(1,"Windows 11","9","10.0.26100.1"),null,"output.iso",null,null);
        var disk=new UsbDisk(500,"fixture","123","test","USB",64_000_000_000,7,512,false,false,false,false,false,[]);
        check(MediaExecution.ReviewText(plan)==null &&
            MediaExecution.ReviewText(plan with{Previous=stamp})?.Contains("REPLACE")==true &&
            MediaExecution.ReviewText(plan with{Choice=choice with{Mode=2},Drive=disk})?.Contains("ERASE")==true,
            "only a new ISO skips the extra media confirmation");
        check(progress.Titles.Length==10 && new MediaProgress(choice with{Updates=false}).Titles.Length==9,
            "optional updates adjust the count before starting");
        var local=new MediaProgress(choice with{Updates=false});
        check(local.Track(new("Mounting image")).Overall<20 &&
            local.Track(new("Saving changes to the Windows image")).Overall==50 &&
            local.Track(new("Creating ISO")).Overall<90,"most custom ISO work remains after the initial copy and export");
        foreach(var (mode,direct,count) in new[]{(0,true,4),(0,false,11),(2,false,13)}){
            var usb=new MediaProgress(choice with{Mode=mode,Direct=direct});
            var saved=usb.Track(new("Saving and checking your ISO",Percent:100));
            var writing=usb.Track(new("Writing Windows setup files",Percent:100));
            var verifying=usb.Track(new("Verifying every USB file",Percent:20));
            var stopped=usb.Track(new("Build stopped",State:"failed"));
            check(usb.Titles.Length==count && saved.Overall<writing.Overall && writing.Overall<=verifying.Overall &&
                verifying.StageNumber==count && verifying.StagePercent==20 && stopped.Overall==verifying.Overall && stopped.Overall<100,
                $"USB mode {mode}, direct {direct}, reserves progress for verification");
        }
        Report Send(string stage,double? percent=null)=>progress.Track(new(stage,Percent:percent));
        var exporting=Send("Exporting selected edition",100);
        var prep=Send("Downloading and verifying build prerequisites",35);
        check(prep.StagePercent==35 && Send(prep.Stage,25).StagePercent==35,"parallel job progress never regresses");
        var mounting=Send("Mounting image");
        var mounted=Send("Mounting image",4);
        check(exporting.StageNumber==4 && exporting.Overall<100 && exporting.StagePercent<100 &&
            mounting.Overall>=exporting.Overall && mounting.StagePercent==0 && mounted.StagePercent==4 &&
            mounted.StageNumber==6 && mounted.Overall>=mounting.Overall,"export to mount resets only the current stage");
        Task<string> Js(string js)=>web.ExecuteScriptAsync(js);
        async Task Paint(Report report,bool active=true){
            var data=new{report,active,stopping=false,elapsed=360000,quiet=17000,events=Array.Empty<string>(),stages=progress.Titles};
            check(await Js("paintJob("+JsonSerializer.Serialize(data)+");true")=="true","paint "+report.Stage);
            await Task.Delay(380);
        }
        await Js("s.mode=1;s.output='WINDOWS 11.ISO';buildView()");
        await Js("paintJob({report:{Stage:'Verifying every USB file',State:'running',Protected:true,Writing:true,Overall:98,StageNumber:2,StagePercent:92,Detail:'Checked 15 GB'},active:true,elapsed:550000,quiet:21000,events:[],stages:['Writing Windows setup files','Verifying every USB file']})");
        check(await Js("$('#jobDetail').textContent.includes('Keep it connected') && $('#jobDetail').textContent.includes('Checked 15 GB')")=="true",
            "a delayed USB keeps the last byte count and explains what to do");
        await Paint(exporting);
        check(await Js("!$('#jobDetail').textContent.includes('Keep it connected')")=="true","the waiting message clears with normal progress");
        await capture("export-progress");
        await Paint(mounted);
        check(await Js("$('#stageCount').textContent==='Stage 6 of 10' && $('#pct').textContent==='4%' && $('#overallPct').textContent==='"+
            mounted.Overall+"%' && $('#phases').textContent.includes('Customising Windows') && document.querySelectorAll('#page [role=progressbar]').length===2 && "+
            "parseFloat(getComputedStyle($('#overallPct')).fontSize)>parseFloat(getComputedStyle($('#pct')).fontSize)")=="true","two progress meters with stage count and next stage");
        await Task.Delay(300);
        await capture("mount-progress");
        var window=System.Windows.Application.Current.MainWindow;
        var width=window.Width;var height=window.Height;
        window.Width=820;window.Height=600;
        await Task.Delay(450);
        await capture("mount-small");
        check(await Js("$('#stageCount').getBoundingClientRect().right<=innerWidth && $('#overallPct').getBoundingClientRect().right<=innerWidth && $('#pct').getBoundingClientRect().right<=innerWidth")=="true","compact window keeps both percentages and stage count visible");
        window.Width=width;window.Height=height;
        await Task.Delay(350);
        var checking=Send("Checking Windows and verifying update packages",100);
        var applying=Send("Installing the cumulative update",0);
        check(checking.StageNumber==7 && checking.StagePercent>0 && checking.StagePercent<100 &&
            applying.StageNumber==checking.StageNumber && applying.Overall>=checking.Overall,
            "the parallel Windows scan and signature checks advance the existing customisation stage");
        var commit=Send("Saving changes to the Windows image",0);
        var unmount=Send("Closing the Windows image",50);
        var author=Send("Creating ISO",0);
        check(commit.Overall is >=55 and <=65 && unmount.StagePercent==75 && author.Overall is >=75 and <=82,
            "updated ISO reserves time for authoring and readback without USB repacking");
        var usbChoice=choice with{Mode=2};
        var packProgress=new MediaProgress(usbChoice);
        var saving=packProgress.Track(new("Saving changes to the Windows image",Percent:100));
        var closing=packProgress.Track(new("Closing the Windows image",Percent:50));
        var packing=packProgress.Track(new("Repacking the installation image",Percent:60));
        var fallback=packProgress.Track(new("Compressing the installation image",Percent:5));
        var checkedPack=new MediaProgress(usbChoice).Track(new("Verifying the repacked Windows image",Percent:50));
        check(saving.StageNumber==closing.StageNumber && closing.StageNumber==packing.StageNumber &&
            saving.StagePercent<closing.StagePercent && closing.StagePercent<packing.StagePercent &&
            packing.Overall<=fallback.Overall && fallback.StagePercent<100 && checkedPack.StageNumber==packing.StageNumber &&
            checkedPack.StagePercent>packing.StagePercent,"image close, packing, verification and fallback stay in one stage");
        var verify=Send("Saving and checking your ISO",100);
        check(verify.Overall==99 && verify.StageNumber==progress.Titles.Length && progress.Track(new("Build cancelled",State:"cancelled")).Overall==99,
            "checksum callback and cancellation never show a completed job");
        var done=progress.Track(new("Media verified",State:"done"));
        check(done.Overall==100 && done.StagePercent==100,"verified job completion");
        await Paint(done,false);
        check(await Js("s.view==='done' && $('#page').innerText.includes('100% complete')")=="true","verified result shows 100%");
        await Js("buildView()");
        await Paint(done with{UpdateNotice="Kept Windows build 26200.9457 with your other choices."},false);
        check(await Js("$('#page').innerText.includes('Optional update skipped') && $('#page').innerText.includes('26200.9457') && !$('#page').innerText.includes('Windows update verified')")=="true",
            "a verified fallback explicitly shows the original Windows version");
    }
}
