using System.Text.Json;

// Local, completed packages only. The public 0.1 channel contains the previous UI.
var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
if(args.Length!=0 || string.IsNullOrEmpty(local))return 2;
var state=Path.Combine(local,"TechLoungeOS","BuilderUpdater");
if(!Directory.Exists(state))return 2;
using var mutex=new Mutex(true,InstallRecord.Gate,out var first);
if(!first)return 0;
void Save(string status,string? detail=null){
    var report=new{Channel="Local desktop",CheckedUtc=DateTimeOffset.UtcNow,Status=status,Detail=detail};
    File.WriteAllBytes(Path.Combine(state,"last-check.json"),JsonSerializer.SerializeToUtf8Bytes(report));
}
try{
    Save(DesktopUpdate.Apply(local,InstallRecord.Key));
    return 0;
}catch(Exception ex){
    try{Save("Retry pending",ex.Message);}catch(IOException){}
    return 1;
}
