// Plan the visible stages once per job. Optional work such as compression stays
// inside its parent stage, so the denominator never changes during a build.
internal sealed class MediaProgress
{
    sealed record Stage(string Title,int Weight,string[] Steps);
    readonly List<Stage> stages=[];
    readonly int total;
    int index,step,percent,overall;
    internal string[] Titles {get;}

    internal MediaProgress(Choices choice)
    {
        bool iso=choice.Mode!=0,usb=choice.Mode!=1;
        void Add(string title,int weight,params string[] steps)=>
            stages.Add(new(title,weight,steps.Length==0?[title]:steps));

        // Plain builds and upgrades have different critical paths. The 26H2
        // run spent about 2/10 of the job authoring and verifying the ISO.
        // Installer downloads largely finished during copy and edition export.
        // These weights estimate work, never elapsed time or successful completion.
        Add("Checking requirements",choice.Direct?2:1,"Waiting for Windows administrator approval",
            "Checking connected drives","Preparing the build workspace","Checking setup files","Preparing build");
        if(!choice.Direct){
            if(choice.Updates)Add("Checking Windows updates",3,
                "Checking Microsoft Windows updates for the selected ISO","Downloading Windows updates");
            Add("Copying Windows installation media",3);
            Add("Exporting selected edition",choice.Updates?5:7);
            Add("Verifying prerequisites",choice.Updates?1:2,"Downloading and verifying build prerequisites");
            Add("Mounting image",choice.Updates?4:5);
            Add("Customising Windows",choice.Updates?58:32,["Applying your Windows settings",
                ..(choice.Updates?new[]{"Updating Windows and checking source preservation","Verifying Windows update packages",
                    "Installing the cumulative update","Enabling the new Windows release",
                    "Checking the updated Windows version and settings","Checking the updated image for errors",
                    "Applying your Windows settings"}:[]),
                "Checking and preparing the WinPE setup and tools interface","Applying your Windows settings",
                "Checking the original Windows image","Checking the customised Windows image",
                "Acquiring missing offline Store and Xbox packages","Adding apps and setup files"]);
            // An ISO-only job has no capacity target and never repacks for USB.
            Add("Saving the Windows image",choice.Updates?23:34,["Saving changes to the Windows image","Closing the Windows image",
                ..(usb?new[]{"Repacking the installation image","Compressing the installation image"}:[])]);
            if(iso){
                Add("Creating ISO",choice.Updates?14:9);
                Add("Verifying and saving ISO",choice.Updates?11:7,"Verifying ISO contents","Finalising output filename","Saving and checking your ISO");
            }
        }
        if(usb){
            Add("Preparing USB",7,"Preparing and checking USB setup files",
                "Rechecking the selected USB before erasure","Formatting the confirmed USB");
            Add("Writing Windows setup files",15);
            Add("Verifying every USB file",10);
        }
        Titles=stages.Select(s=>s.Title).ToArray();
        total=stages.Sum(s=>s.Weight);
    }

    internal Report Track(Report report)
    {
        if(report.State=="done")return report with{Overall=100,StageNumber=stages.Count,StagePercent=100};
        if(report.State=="running"){
            var phase=report.Stage switch{
                "Downloading and verifying Windows release upgrade packages" or
                "Downloading and verifying Windows cumulative update packages"=>"Downloading Windows updates",
                "Checking Windows and getting Store apps"=>"Checking the customised Windows image",
                "Checking Windows and verifying update packages"=>"Verifying Windows update packages",
                "Verifying the repacked Windows image"=>"Compressing the installation image",
                _=>report.Stage
            };
            // Repeated servicing commands can each report 0..100. Credit their
            // checkpoint once and wait for the next stage before marking it done.
            for(int i=index;i<stages.Count;i++){
                var stage=stages[i];
                int position=Array.IndexOf(stage.Steps,phase,i==index?step:0);
                if(position<0)continue;
                if(i!=index)percent=0;
                index=i;step=position;
                double measured=Math.Clamp(report.Percent??0,0,100);
                percent=Math.Max(percent,Math.Min(99,(int)((100*step+measured)/stage.Steps.Length)));
                int completed=stages.Take(index).Sum(s=>s.Weight);
                overall=(100*completed+stage.Weight*percent)/total;
                break;
            }
        }
        return report with{Overall=overall,StageNumber=index+1,StagePercent=percent};
    }
}
