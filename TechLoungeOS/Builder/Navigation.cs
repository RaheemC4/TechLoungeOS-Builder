using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Input;

namespace TechLoungeOS;

public partial class MainWindow
{
    private int currentStep;
    private readonly List<int> backSteps=[],forwardSteps=[];
    private bool visitingHistory;
    private void ClearStepHistory(){backSteps.Clear();forwardSteps.Clear();}
    private static void RememberStep(List<int> steps,int index)
    {
        if(steps.Count==40)steps.RemoveAt(0);
        steps.Add(index);
    }
    private void ConfigureSideButtons()
    {
        PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton is MouseButton.XButton1 or MouseButton.XButton2)e.Handled=true;
        };
        PreviewMouseUp+=(_,e)=>{
            if(e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2))return;
            e.Handled=true;
            NavigateSide(e.ChangedButton==MouseButton.XButton2);
        };
        PreviewKeyDown+=(_,e)=>{
            var key=e.Key==Key.System?e.SystemKey:e.Key;
            var alt=Keyboard.Modifiers==ModifierKeys.Alt;
            if(key is not (Key.BrowserBack or Key.BrowserForward) && !(alt && key is Key.Left or Key.Right))return;
            e.Handled=true;
            if(!e.IsRepeat)NavigateSide(key is Key.Right or Key.BrowserForward);
        };
    }

    internal void NavigateSide(bool forward)
    {
        if(running || checkingUpdate || recoveryRequired || !IsEnabled)return;
        if(ForgetOverlay.IsVisible){if(!forward)FinishForget(CancelForget,new RoutedEventArgs());return;}
        if(ResetOverlay.IsVisible){if(!forward)ResetChoicesClick(KeepEditing,new RoutedEventArgs());return;}
        if(HelpOverlay.IsVisible){if(!forward)HelpClick(CloseHelp,new RoutedEventArgs());return;}
        if(AppPickerPopup.IsOpen){if(!forward)AppPickerPopup.IsOpen=false;return;}
        if(!Shell.IsEnabled || !Navigation.IsEnabled)return;
        var from=forward?forwardSteps:backSteps;
        var to=forward?backSteps:forwardSteps;
        var target=from.Count>0?from[^1]:currentStep+(forward?1:-1);
        if(target<0||target>4||target>0 && Editions.SelectedItem is not Edition)return;
        if(from.Count>0)from.RemoveAt(from.Count-1);
        RememberStep(to,currentStep);
        visitingHistory=true;
        try{ShowStep(target);}finally{visitingHistory=false;}
    }
    private void NextStepClick(object sender,RoutedEventArgs e){if(!running && !recoveryRequired && currentStep<4)ShowStep(currentStep+1);}
    private void PreviousStepClick(object sender,RoutedEventArgs e){if(!running && !recoveryRequired && currentStep>0)ShowStep(currentStep-1);}
    private void StepChecked(object sender, RoutedEventArgs e)
    {
        var index=int.Parse((string)((RadioButton)sender).Tag);
        if (SourcePage is not null && currentStep!=index) ShowStep(index);
    }

    private void ShowStep(int index)
    {
        FrameworkElement[] pages = [SourcePage, ComponentsPage, AppsPage, PersonalisationPage, ExportPage];
        var titles = new[] { "Windows image", "Remove optional components", "Apps & setup", "Personalisation", "Finish" };
        var descriptions = new[] { "Choose a Windows 11 ISO to customise.", "Remove optional extras while keeping the essentials protected.", "Choose optional apps to finish installing quietly after your desktop opens.", "Choose your wallpaper, region and keyboard.", "Choose a setup USB, a saved ISO, or both." };
        if (index < 0 || index >= pages.Length) throw new ArgumentOutOfRangeException(nameof(index));
        int direction=Math.Sign(index-currentStep);
        if(direction!=0&&!visitingHistory)
        {
            RememberStep(backSteps,currentStep);
            forwardSteps.Clear();
        }
        currentStep=index;
        if(index!=2 && AppPickerPopup is not null)AppPickerPopup.IsOpen=false;
        for (var i = 0; i < pages.Length; i++) pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        ((RadioButton)Navigation.Children[index]).IsChecked = true;
        StepTitle.Text = titles[index]; StepDescription.Text = descriptions[index]; SettingsScroll.ScrollToTop();
        BuildButton.Visibility=index==4?Visibility.Visible:Visibility.Collapsed;
        NextStepButton.Visibility=index<4?Visibility.Visible:Visibility.Collapsed;
        PreviousStepButton.Visibility=index>0?Visibility.Visible:Visibility.Collapsed;
        NextStepButton.IsEnabled=!running && !recoveryRequired && (index!=0 || Editions.SelectedItem is Edition);
        StepTitle.BeginAnimation(OpacityProperty, null); StepDescription.BeginAnimation(OpacityProperty, null);
        var page = pages[index];
        page.BeginAnimation(OpacityProperty, null);
        if (page.RenderTransform is not System.Windows.Media.TranslateTransform offset)
            page.RenderTransform = offset = new System.Windows.Media.TranslateTransform();
        offset.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
        if (direction!=0 && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            StepTitle.BeginAnimation(OpacityProperty, new DoubleAnimation(.7, 1, TimeSpan.FromMilliseconds(140)) { FillBehavior = FillBehavior.Stop });
            StepDescription.BeginAnimation(OpacityProperty, new DoubleAnimation(.8, 1, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop });
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(.85, 1, TimeSpan.FromMilliseconds(100)) { FillBehavior = FillBehavior.Stop });
            offset.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty,
                new DoubleAnimation(14*direction, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }
    }
}
