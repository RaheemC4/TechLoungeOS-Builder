using System.Text.Json;
using TechLoungeOS.Updates;

// One check per invocation. The scheduled task has no arguments or elevation.
if (args is not ([] or ["--install"])) return 2;
var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
if (string.IsNullOrEmpty(local)) return 2;
var state = Path.Combine(local, "TechLoungeOS", "BuilderUpdater");
var install = Path.Combine(local, "Programs", "TechLoungeOS Builder");

void Report(string status, string? version = null, string? detail = null)
{
    var file = Path.Combine(state, "last-check.json");
    UpdatePackage.Unlinked(file);
    File.WriteAllText(file, JsonSerializer.Serialize(new
    {
        CheckedUtc = DateTimeOffset.UtcNow, Status = status, Version = version, Detail = detail
    }));
}

try
{
    UpdatePackage.Unlinked(state);
    Directory.CreateDirectory(state);
    var lease = Path.Combine(state, "worker.lock");
    UpdatePackage.Unlinked(lease);
    using var single = File.Open(lease, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
    try
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        var result = await BackgroundCheck.Run(install, state, args.Length == 1, new AppUpdates(http).Download,
            progress => Report(progress), deadline.Token);
        Report(result.Status, result.Version);
        return 0;
    }
    catch (Exception ex)
    {
        Report("Failed", detail: ex.Message);
        return 1;
    }
}
catch (Exception) { return 2; } // Storage unavailable or another check owns the lease.
