using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

namespace TechLoungeOS;

// Only the byte counter assembles the disc. A separate, bounded stream stays
// in motion during a network stall without rebuilding the material underneath.
internal sealed class DownloadDisc : FrameworkElement
{
    private const double Radius=108,Center=142,Plane=177,Tilt=.525;
    private const double FunnelSpeed=.85;
    private readonly BitmapImage disc=new(new Uri("pack://application:,,,/TechLoungeOS.Builder;component/Assets/DownloadDisc.png"));
    private readonly DrawingGroup assembled=new();
    private readonly TranslateTransform reflection=new();
    private readonly TimeSpan frameInterval;
    private TimeSpan lastFrame;
    private readonly StreamBlock[] stream;
    private readonly DrawingImage[] cubes=[
        Cube("#AD89FB","#7D53CF","#4E3296","#D3BAFF"),Cube("#E3CAFF","#AF88FA","#8562DF","#F6E6FF"),
        Cube("#CFADFF","#A26EDD","#7048B6","#EFD9FF"),Cube("#D3C7FF","#9885EF","#6759BE","#E6DDFF")];
    private readonly Brush sky=new RadialGradientBrush(Color.FromRgb(92,55,144),Color.FromRgb(38,29,58))
        {Center=new Point(.45,.53),GradientOrigin=new Point(.45,.53),RadiusX=.75,RadiusY=.8};
    private double front;
    internal int Percent {get;private set;}=-1;
    internal bool Moving {get;private set;}
    private bool CanAnimate=>IsLoaded && IsVisible && ActivityPresentation.Motion &&
        Window.GetWindow(this)?.WindowState!=WindowState.Minimized;
    private readonly record struct StreamBlock(double Angle,double Phase,double Curve,double Lane,double Size,DrawingImage Image);

    public DownloadDisc()
    {
        bool modest=(RenderCapability.Tier>>16)<2||Environment.ProcessorCount<=4;
        // Even arrival times and a golden-angle offset keep consecutive cubes apart.
        double goldenAngle=Math.PI*(3-Math.Sqrt(5));
        stream=new StreamBlock[modest?200:420];
        for(int i=0;i<stream.Length;i++)
            stream[i]=new(i*goldenAngle,(i+.65*Noise(i))/stream.Length,.27+.22*Noise(i+2),
                .32+.68*Math.Sqrt(Noise(i+5)),3.7+3.45*Noise(i+1),cubes[i%cubes.Length]);
        disc.Freeze();sky.Freeze();
        frameInterval=TimeSpan.FromMilliseconds(modest?32:13);
        IsVisibleChanged+=(_,_)=>RefreshMotion();
        Loaded+=(_,_)=>{SystemParameters.StaticPropertyChanged+=PreferencesChanged;RefreshMotion();};
        Unloaded+=(_,_)=>{SystemParameters.StaticPropertyChanged-=PreferencesChanged;StopMotion();};
        Update(0);
    }

    private void PreferencesChanged(object? sender,System.ComponentModel.PropertyChangedEventArgs e)
    {
        if(e.PropertyName is nameof(SystemParameters.HighContrast) or nameof(SystemParameters.ClientAreaAnimation))RefreshMotion();
    }
    private static double Noise(int i)
    {
        double n=Math.Sin(i*127.1+311.7)*43758.5453;
        return n-Math.Floor(n);
    }

    private static DrawingImage Cube(string top,string left,string right,string edge)
    {
        static SolidColorBrush Fill(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
        var pen=new Pen(Fill(edge),.72){LineJoin=PenLineJoin.Round};
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open())
        {
            dc.DrawGeometry(Fill(left),pen,Geometry.Parse("M0,5 L10,10 10,20 0,15 Z"));
            dc.DrawGeometry(Fill(right),pen,Geometry.Parse("M20,5 L10,10 10,20 20,15 Z"));
            dc.DrawGeometry(Fill(top),pen,Geometry.Parse("M0,5 L10,0 20,5 10,10 Z"));
        }
        var image=new DrawingImage(drawing);image.Freeze();return image;
    }

    private void RenderFrame(object? sender,EventArgs e)
    {
        var time=((RenderingEventArgs)e).RenderingTime;
        if(time-lastFrame<frameInterval)return;
        lastFrame=time;
        InvalidateVisual();
    }

    private void StopMotion()
    {
        if(Moving)CompositionTarget.Rendering-=RenderFrame;
        Moving=false;
        reflection.BeginAnimation(TranslateTransform.XProperty,null);
    }

    internal void RefreshMotion()
    {
        if(!CanAnimate||Percent==100)StopMotion();
        else if(!Moving)
        {
            Moving=true;
            CompositionTarget.Rendering+=RenderFrame;
        }
        InvalidateVisual();
    }

    // A single compositor sweep on the verified file. No particle loop at 100%.
    internal TimeSpan Shine()
    {
        if(Percent!=100 || !CanAnimate)return TimeSpan.Zero;
        var duration=TimeSpan.FromMilliseconds(860);
        reflection.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,360,duration)
        {
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop
        });
        return duration;
    }

    private void DrawReflection(DrawingContext dc)
    {
        var centre=new Point(Center,Plane);
        var face=new EllipseGeometry(centre,Radius,Radius*Tilt);
        var hole=new EllipseGeometry(centre,Radius*.11,Radius*.11*Tilt);
        var light=new LinearGradientBrush(new GradientStopCollection
        {
            new(Colors.Transparent,0),new(Color.FromArgb(110,196,181,255),.31),
            new(Colors.White,.45),new(Color.FromArgb(150,255,238,215),.52),
            new(Colors.Transparent,.75),new(Color.FromArgb(145,255,252,255),.8),new(Colors.Transparent,.9)
        },new Point(0,0),new Point(.87,.35));
        light.Freeze();
        dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude,face,hole));
        dc.PushTransform(reflection);
        dc.DrawRectangle(light,null,new Rect(-90,Plane-60,116,120));
        dc.Pop();dc.Pop();
    }

    internal void Update(int percent)
    {
        percent=Math.Clamp(percent,0,100);
        if(percent==Percent)return;
        Percent=percent;
        RefreshMotion();
        front=Math.Sqrt(.11*.11+(1-.11*.11)*percent/100);
        using var dc=assembled.Open();
        if(percent==0)return;
        double fade=Math.Min(1,(100-percent)/12d),solid=Math.Max(0,front-.14*fade);
        if(percent<100)dc.PushClip(new EllipseGeometry(new Point(Center,Plane),Radius*solid,Radius*Tilt*solid));
        dc.DrawImage(disc,new Rect(Center-Radius,Plane-Radius*.53376,Radius*2,Radius*1.112));
        if(percent==100)return;
        dc.Pop();
        const int grid=15;
        const double size=Radius*2.13/grid;
        // Sort by projected row so the nearest faces overlap the ones behind.
        for(int row=-grid;row<=grid;row++)
        for(int col=-grid+(row+grid)%2;col<=grid;col+=2)
        {
            double x=(double)col/grid,y=(double)row/grid,d=Math.Sqrt(x*x+y*y);
            if(d<=.135||d>=1||d<solid-.065)continue;
            int k=(row+grid)*37+col+grid;
            double offset=front-d-(Noise(k)-.5)*.145*fade;
            if(offset<0)continue;
            dc.PushOpacity(Math.Min(1,(d-solid+.065)*8)*fade);
            dc.DrawImage(cubes[k%4],new Rect(Center+x*Radius-size/2,Plane+y*Radius*Tilt-size*(.5+Math.Max(0,.4-5*offset)),size,size));
            dc.Pop();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.PushTransform(new ScaleTransform(ActualWidth/284,ActualHeight/256));
        dc.DrawRoundedRectangle(sky,null,new Rect(0,0,284,256),16,16);
        dc.DrawDrawing(assembled);
        if(Percent==100)DrawReflection(dc);
        if(Moving)
        {
            double now=FunnelSpeed*Stopwatch.GetTimestamp()/Stopwatch.Frequency;
            for(int i=0;i<stream.Length;i++)
            {
                var p=stream[i];
                double u=(p.Phase+now*.54)%1;
                double t=u-p.Curve*u*(1-u),bend=Math.Max(0,(t-.65)/.35);
                double aperture=(.095+1.27*(1-t)*(1-t))*p.Lane;
                double spread=aperture+(front*(.78+.22*p.Lane)-aperture)*bend*bend*(3-2*bend);
                double angle=p.Angle+1.75*t+now*.28;
                double x=Center+Radius*spread*Math.Cos(angle);
                double y=Plane*t+Radius*spread*Math.Sin(angle)*(.08+.445*bend);
                double size=p.Size*Math.Min(1,(1-t)*19);
                dc.PushOpacity(Math.Min(1,8*t)*(.10+.89*t)*Math.Min(1,(100-Percent)/6d));
                dc.DrawImage(p.Image,new Rect(x-size/2,y-size/2,size,size));
                dc.Pop();
            }
        }
        dc.Pop();
    }
}
