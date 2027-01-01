using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media;

namespace BuilderSetup;

internal sealed class Owner : System.Windows.Forms.IWin32Window
{
    public IntPtr Handle { get; }
    public Owner(Window window) => Handle = new WindowInteropHelper(window).Handle;
}

public partial class SetupWindow : Window
{
    readonly Deployment deployment;
    readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly DispatcherTimer motion = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
    readonly Stopwatch clock = new();
    double time, changedAt;
    readonly Package package;
    readonly bool remove;
    bool busy, finished, fatal, insufficient, highContrast;
    int current;
    string root;
    internal SetupWindow(Deployment deployment, string target, bool uninstall, Stream source = null)
    {
        this.deployment = deployment;
        remove = uninstall;
        InitializeComponent();
        FitScreen(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
        if (SystemParameters.HighContrast) ApplyContrast();
        Closing += (_, e) => e.Cancel = busy;
        motion.Tick += (_, _) => UpdateMotion();
        IsVisibleChanged += (_, _) => UpdateMotion();
        StateChanged += (_, _) => UpdateMotion();
        Activated += (_, _) => UpdateMotion();
        Closed += (_, _) => { motion.Stop(); refresh.Stop(); package?.Dispose(); };
        DrawMotion(0);
        try
        {
            var installed = deployment.Installed;
            if (remove || installed != null)
            {
                if (installed == null) throw new IOException("Builder has already been removed from this account.");
                root = installed;
                remove = true;
                Title = "Uninstall TechLoungeOS Builder";
                Heading.Text = uninstall ? "Uninstall Builder?" : "Builder is installed";
                Description.Text = uninstall ? "Remove the app and its Start menu shortcut." :
                    "To change folders, uninstall Builder first and reopen setup.";
                Primary.Content = "_Uninstall";
                Primary.IsDefault = false;
                Secondary.IsDefault = true;
                Picker.Visibility = Capacity.Visibility = Visibility.Collapsed;
                Kept.Visibility = Location.Visibility = Visibility.Visible;
                Location.Text = root;
                return;
            }
            package = new Package(source ?? Package.Embedded());
            var separate = File.Exists(Path.Combine(target, InstallRecord.Main));
            if (separate) Description.Text = "Setup will install a separate copy and keep your current Builder.";
            Folder.Text = separate ? target + " Desktop" : target;
            refresh.Tick += (_, _) => Check();
            Loaded += (_, _) => { if (!busy && !finished) refresh.Start(); };
            Check();
        }
        catch (Exception error)
        {
            fatal = true;
            Heading.Text = "Setup couldn’t start";
            Description.Text = "No files have been changed.";
            Choice.Visibility = Primary.Visibility = Visibility.Collapsed;
            Secondary.Content = "Close";
            Message(error.Message);
        }
    }

    internal void FitScreen(double width, double height)
    {
        Width = Surface.Width = Math.Min(674, width);
        Fit.MaxHeight = height;
        var compact = Width < 600 || height < 570;
        Artwork.Visibility = compact || highContrast ? Visibility.Collapsed : Visibility.Visible;
        Intro.MinHeight = compact ? 76 : 113;
        Surface.Padding = height < 500 ? new Thickness(16, 6, 16, 10) : new Thickness(25, 12, 25, 19);
    }

    internal void ApplyContrast()
    {
        highContrast = true;
        foreach (var name in new[] { "Base", "Panel", "Field", "Button" }) Resources[name] = SystemColors.WindowBrush;
        foreach (var name in new[] { "Ink", "Line", "Edge", "Soft", "Alert" }) Resources[name] = SystemColors.WindowTextBrush;
        Resources["Primary"] = SystemColors.HighlightBrush;
        Resources["Dark"] = SystemColors.HighlightTextBrush;
        Bar.Background = SystemColors.HighlightBrush;
        UpdateMotion();
        Artwork.Visibility = Visibility.Collapsed;
    }

    void UpdateMotion()
    {
        var active = IsVisible && WindowState != WindowState.Minimized;
        if (active) clock.Start(); else clock.Stop();
        DrawMotion(clock.Elapsed.TotalSeconds);
        motion.IsEnabled = active && CanAnimate && (time - changedAt < .6 || !finished &&
            (busy || Artwork.Visibility == Visibility.Visible));
    }

    bool CanAnimate => !highContrast && !SystemParameters.HighContrast && SystemParameters.ClientAreaAnimation;

    // All movement shares a visible-time clock. Progress callbacks and free-space
    // checks never rewind it. Movement does not affect layout or hit targets.
    internal void DrawMotion(double seconds)
    {
        time = seconds;
        var animate = CanAnimate;
        var t = Math.Max(0, seconds - changedAt);
        var enter = animate ? Math.Pow(Math.Max(0, 1 - t / .38), 3) : 0;
        CaptionLift.Y = enter * 9;
        Caption.Opacity = 1 - enter * .65;
        ProgressLift.Y = enter * 12;
        ProgressPanel.Opacity = 1 - enter * .65;
        Highlight.Opacity = animate && busy ? 1 : 0;
        Sweep.X = (seconds / 1.65 % 1) * 1.65 - .825;
        var moving = animate && !finished;
        var phase = seconds * 2.1 + (busy ? t * 1.5 : 0);
        var expand = moving ? 2 + 4.5 * Math.Sin(phase) : 0;
        var drift = moving ? 2.3 * Math.Cos(phase) : 0;
        var settle = finished ? -6 * (1 - enter) : -6 * enter;
        LowerPlate.Y = drift + expand + settle;
        MiddlePlate.Y = drift;
        UpperPlate.Y = drift - expand - settle;
        Halo.Opacity = moving ? .78 + .22 * Math.Sin(phase) : .8;
        var pulse = (seconds / 1.75 + (busy ? t * .4 : 0)) % 1;
        FlowLeft.X = 27 * (remove ? 1 - pulse : pulse);
        FlowRight.X = -FlowLeft.X;
        LeftSpark.Opacity = RightSpark.Opacity = moving ? Math.Sin(Math.PI * pulse) : 0;
        Sheen.X = moving ? ((seconds / 2.5) % 1 * 2 - 1) * (remove ? -1 : 1) : -1;
        Tiles.Visibility = finished ? Visibility.Collapsed : Visibility.Visible;
        Success.Visibility = finished ? Visibility.Visible : Visibility.Collapsed;
        TickScale.ScaleX = TickScale.ScaleY = finished && animate && t < .55
            ? 1 - Math.Exp(-10 * t) * Math.Cos(16 * t) : 1;
    }

    void Message(string text)
    {
        Notice.Text = text;
        Notice.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (package == null || busy || finished) return;
        refresh.Stop();
        Check();
        if (IsLoaded) refresh.Start();
    }

    internal void ShowSpace(Space space, string volume)
    {
        insufficient = space.Shortfall > 0;
        Needed.Text = Space.Size(space.Required);
        Bytes.Text = Space.Exact(space.Required);
        Needed.ToolTip = "Files total " + Space.Exact(space.Bytes) + " before drive allocation.";
        FreeLabel.Text = "Free on " + volume;
        Available.Text = Space.Size(space.Free);
        FreeBytes.Text = Space.Exact(space.Free);
        Available.SetResourceReference(ForegroundProperty, insufficient ? "Alert" : "Ink");
        FreeBytes.SetResourceReference(ForegroundProperty, insufficient ? "Alert" : "Soft");
        Primary.IsEnabled = !insufficient;
        // Round the suggested amount up so following the advice frees enough.
        var amount = space.Shortfall >= 1048576 ? $"{Math.Ceiling(space.Shortfall / 1048576d):N0} MB" : Space.Exact(space.Shortfall);
        Message(insufficient ? "Not enough space. Free up " + amount + " or choose another drive." : "");
    }

    void Check()
    {
        if (remove || busy || finished || fatal) return;
        try
        {
            var path = Deployment.Destination(Folder.Text, package);
            var space = Space.Read(path, package.Lengths);
            ShowSpace(space, path.Substring(0,2));
            if (space.Shortfall == 0 && !RuntimePresent())
            {
                Primary.IsEnabled = false;
                Message("Builder requires Microsoft .NET 10 Desktop Runtime (x64). Install it and return here.");
            }
        }
        catch (Exception error)
        {
            Primary.IsEnabled = false;
            insufficient = false;
            FreeLabel.Text = "Space free";
            Needed.Text = Space.Size(package.Lengths.Sum());
            Bytes.Text = Space.Exact(package.Lengths.Sum());
            Available.Text = FreeBytes.Text = "";
            Message(error is IOException ? error.Message : "Choose a valid local folder you can write to.");
        }
    }

    static bool RuntimePresent()
    {
        var runtime = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "dotnet", "shared", "Microsoft.WindowsDesktop.App");
        return Directory.Exists(runtime) && Directory.EnumerateDirectories(runtime,"10.0.*")
            .Any(dir => Version.TryParse(Path.GetFileName(dir), out _) && File.Exists(Path.Combine(dir, "PresentationFramework.dll")));
    }

    void Pick(object sender, RoutedEventArgs e)
    {
        using var picker = new System.Windows.Forms.FolderBrowserDialog
            { Description = "Choose where to install TechLoungeOS Builder", ShowNewFolderButton = true };
        try { picker.SelectedPath = Deployment.LocalFolder(Folder.Text); }
        catch (Exception) { picker.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        if (picker.ShowDialog(new Owner(this)) != System.Windows.Forms.DialogResult.OK) return;
        var path = picker.SelectedPath;
        try
        {
            if (path.Length <= 3) path = Path.Combine(path, InstallRecord.Product);
            path = Deployment.LocalFolder(path);
            if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any())
                path = Path.Combine(path, InstallRecord.Product);
            Folder.Text = path;
            Folder.CaretIndex = path.Length;
        }
        catch (Exception) { Message("Choose a local folder you can access."); }
    }

    void Cancel(object sender, RoutedEventArgs e) { if (!busy) Close(); }

    void FitBar(object sender, SizeChangedEventArgs e) => SetProgress(current);
    internal void SetProgress(int value)
    {
        current = value;
        Percent.Text = value + "%";
        Bar.Width = ((FrameworkElement)Bar.Parent).ActualWidth * value / 100;
    }

    internal void Begin()
    {
        refresh.Stop();
        busy = true;
        changedAt = time;
        UpdateMotion();
        Dismiss.IsEnabled = false;
        Actions.Visibility = Choice.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        Heading.Text = remove ? "Removing Builder" : "Installing Builder";
        Step.Text = remove ? "Checking installed files" : "Copying and verifying files";
        Description.Text = remove ? "Your personal files and ISOs will stay in place." : "Keep this window open while setup finishes.";
        SetProgress(0);
        Message("");
    }

    internal void Finish(bool remaining)
    {
        busy = false;
        finished = true;
        changedAt = time;
        UpdateMotion();
        Dismiss.IsEnabled = true;
        Heading.Text = remove ? "Builder removed" : "Builder is ready";
        Description.Text = remove ? (remaining ? "The folder was kept with any remaining files." : "Your ISOs, settings and logs are still on this PC.")
            : "Open it now or find " + deployment.StartName + " in Start.";
        Step.Text = remove ? "Uninstall complete" : "Installation complete";
        SetProgress(100);
        Secondary.Content = "Close";
        Primary.Content = remove ? "Done" : "Open Builder";
        Actions.Visibility = Visibility.Visible;
        if (remove) Secondary.Visibility = Visibility.Collapsed;
        Primary.Focus();
    }

    async void Proceed(object sender, RoutedEventArgs e)
    {
        if (busy || fatal) return;
        if (finished)
        {
            try
            {
                if (!remove) Process.Start(new ProcessStartInfo(Path.Combine(root, InstallRecord.Main))
                    { WorkingDirectory = root, UseShellExecute = true });
                Close();
            }
            catch (Exception error) { Message("Builder couldn’t open. " + error.Message); }
            return;
        }
        if (!remove)
        {
            Check();
            if (!Primary.IsEnabled) return;
            root = Folder.Text.Trim().TrimEnd('\\');
        }
        Begin();
        try
        {
            var feedback = new Progress<int>(value =>
            {
                if (!busy) return;
                if (remove && value >= 80) Step.Text = "Removing Builder files";
                SetProgress(value);
            });
            var remaining = await Task.Run(() =>
            {
                if (remove) return deployment.Uninstall(root, ((IProgress<int>)feedback).Report);
                deployment.Install(root, package, ((IProgress<int>)feedback).Report);
                return false;
            });
            Finish(remaining);
        }
        catch (Exception error)
        {
            busy = false;
            Dismiss.IsEnabled = true;
            ProgressPanel.Visibility = Visibility.Collapsed;
            Choice.Visibility = Actions.Visibility = Visibility.Visible;
            Heading.Text = remove ? "Couldn’t remove Builder" : "Couldn’t install Builder";
            UpdateMotion();
            Description.Text = remove ? "Close the app and retry removal." : "Check the folder and try again.";
            Primary.Content = "Try again";
            if (!remove) { Check(); if (!Primary.IsEnabled) refresh.Start(); }
            if (!remove && insufficient) return;
            Message(error is UnauthorizedAccessException && !remove ? "Choose a folder you have permission to use." : error.Message);
        }
    }
}
