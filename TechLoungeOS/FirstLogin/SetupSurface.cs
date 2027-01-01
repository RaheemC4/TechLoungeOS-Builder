using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace TechLoungeOS.FirstLogin
{
    internal static class SetupDrawing
    {
        // Standalone Framework helpers can report Control.DeviceDpi as 96 even
        // after opting into system DPI awareness. Match the DC used by GDI text.
        internal static readonly float Scale=ScreenScale();
        private static float ScreenScale()
        {
            using(var g=Graphics.FromHwnd(IntPtr.Zero))return g.DpiX/96f;
        }
        internal static readonly Color Background=Color.FromArgb(18,17,25);
        internal static readonly Color Surface=Color.FromArgb(31,29,42);
        internal static readonly Color Border=Color.FromArgb(59,55,76);
        internal static readonly Color Text=Color.FromArgb(246,245,255);
        internal static readonly Color Secondary=Color.FromArgb(193,190,211);
        internal static readonly Color Accent=Color.FromArgb(200,180,255);
        internal static readonly Color Warning=Color.FromArgb(255,201,130);
        internal static GraphicsPath Rounded(RectangleF bounds,float radius)
        {
            var path=new GraphicsPath();float d=Math.Min(radius*2,Math.Min(bounds.Width,bounds.Height));
            if(d<=0)return path;
            path.AddArc(bounds.Left,bounds.Top,d,d,180,90);path.AddArc(bounds.Right-d,bounds.Top,d,d,270,90);
            path.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90);path.AddArc(bounds.Left,bounds.Bottom-d,d,d,90,90);path.CloseFigure();return path;
        }
        internal static Color Mix(Color from,Color to,double amount)
        {
            amount=Math.Max(0,Math.Min(1,amount));
            return Color.FromArgb((int)Math.Round(from.R+(to.R-from.R)*amount),(int)Math.Round(from.G+(to.G-from.G)*amount),(int)Math.Round(from.B+(to.B-from.B)*amount));
        }
    }

    // A compact native version of Builder's three-layer setup chip. Only a
    // change in setup state moves the layers. No web runtime or idle timer.
    internal sealed class SetupArt : Control
    {
        private readonly Timer timer=new Timer {Interval=33};
        private readonly Stopwatch clock=new Stopwatch();
        private SetupProgressState state;
        private float spacing=16,from=8,to=16;
        private double changed,phase;
        private bool active;
        internal void SetActive(bool value)
        {
            if(active==value)return;
            active=value;
            UpdateMotion();
        }
        internal bool Animating {get{return timer.Enabled;}}
        internal void StartStep()
        {
            from=spacing;
            changed=clock.Elapsed.TotalSeconds;
            UpdateMotion();
        }
        internal SetupProgressState State {
            set {
                if(state==value)return;
                state=value;
                to=value==SetupProgressState.Working?16:8;
                StartStep();
            }
        }
        internal SetupArt()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            AccessibleRole=AccessibleRole.Graphic;
            AccessibleName="TechLoungeOS";
            timer.Tick+=delegate { UpdateMotion(); };
        }
        private void UpdateMotion()
        {
            bool animate=active && IsHandleCreated && Visible && SetupProgress.Motion;
            double t=clock.Elapsed.TotalSeconds;
            double age=t-changed;
            bool working=state==SetupProgressState.Working;
            timer.Enabled=animate && (working || age<.55);
            if(timer.Enabled)clock.Start();else clock.Stop();
            phase=working && animate?t:0;
            double left=animate?Math.Max(0,1-age/.4):0;
            spacing=to+(from-to)*(float)(left*left*left);
            if(working && animate)
                spacing+=(float)(4*Math.Sin(t*2.6)-6*Math.Sin(Math.PI*Math.Min(1,age/.42)));
            Invalidate();
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);UpdateMotion();}
        protected override void OnHandleDestroyed(EventArgs e){timer.Stop();clock.Stop();base.OnHandleDestroyed(e);}
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateMotion();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(BackColor);
            if(SystemInformation.HighContrast || Width<1 || Height<1)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float scale=Math.Min(Width/196f,Height/132f);
            g.TranslateTransform(Width*.53f,Height*.49f);
            g.ScaleTransform(scale,scale);
            using(var field=new GraphicsPath()){
                field.AddEllipse(-90,-64,176,128);
                using(var glow=new PathGradientBrush(field)){
                    glow.CenterColor=Color.FromArgb(114+(int)(22*Math.Sin(phase*2.6)),55,220);
                    glow.SurroundColors=new[]{BackColor};
                    g.FillPath(glow,field);
                }
            }
            for(int side=-1;side<=1;side+=2){
                using(var line=new Pen(Color.FromArgb(115,161,123,252),.85f))
                using(var pin=new SolidBrush(Color.FromArgb(220,194,255))){
                    foreach(int y in new[]{-26,-17,9,18}){
                        int x=(y%2==0?76:85)*side;
                        g.DrawLines(line,new[]{new PointF(32*side,y+9),new PointF(58*side,y-4),new PointF(x,y-4)});
                        g.FillEllipse(pin,x-1.4f,y-5.4f,2.8f,2.8f);
                        if(phase>0){
                            float u=(float)((phase*.7+y*.014+1)%1);
                            float px=(Math.Abs(x)-(Math.Abs(x)-32)*u)*side;
                            float py=y-4+Math.Max(0,58-Math.Abs(px))*.5f;
                            using(var spark=new SolidBrush(Color.FromArgb((int)(252*Math.Sin(u*Math.PI)),Color.White)))
                                g.FillEllipse(spark,px-2,py-2,4,4);
                        }
                    }
                }
            }
            for(int i=1;i>=-1;i--){
                var saved=g.Save();
                g.TranslateTransform(0,i*spacing-4+(float)(2.5*Math.Sin(phase*2.1)));
                using(var matrix=new Matrix(1,.5f,-1,.5f,0,0))
                using(var plate=SetupDrawing.Rounded(new RectangleF(-31,-31,62,62),6)){
                    plate.Transform(matrix);
                    g.TranslateTransform(0,6);
                    using(var rim=new LinearGradientBrush(new RectangleF(-63,-34,126,68),Color.FromArgb(86,52,186),Color.FromArgb(156,94,255),0f)){
                        rim.InterpolationColors=new ColorBlend {
                            Positions=new[]{0f,.08f,.44f,.51f,.62f,1f},
                            Colors=new[]{SetupDrawing.Accent,Color.FromArgb(84,44,179),Color.FromArgb(114,76,246),Color.FromArgb(211,177,255),Color.FromArgb(140,99,246),Color.FromArgb(75,46,172)}
                        };
                        using(var edge=new Pen(rim,2))for(int row=0;row<6;row++){g.DrawPath(edge,plate);g.TranslateTransform(0,-1);}
                    }
                    using(var fill=new LinearGradientBrush(new RectangleF(-62,-32,124,64),
                        i<0?Color.FromArgb(249,212,255):Color.FromArgb(97,50,193),
                        i<0?Color.FromArgb(101,50,251):Color.FromArgb(32,19,85),60f))
                    using(var line=new Pen(i<0?Color.FromArgb(246,218,255):Color.FromArgb(171,145,255),1.5f)){
                        g.FillPath(fill,plate);
                        if(i<0 && phase>0){
                            var clip=g.Save();
                            g.SetClip(plate,CombineMode.Intersect);
                            float x=(float)(phase/2.5%1)*205-105;
                            using(var shine=new LinearGradientBrush(new PointF(x-19,-9),new PointF(x+19,9),
                                  Color.Transparent,Color.FromArgb(123,255,248,255))){
                                shine.SetBlendTriangularShape(.5f);
                                shine.WrapMode=WrapMode.TileFlipX;
                                g.FillPolygon(shine,new[]{new PointF(x-5,-34),new PointF(x+39,-34),new PointF(x+5,34),new PointF(x-39,34)});
                            }
                            g.Restore(clip);
                        }
                        g.DrawPath(line,plate);
                    }
                    if(i<0){
                        if(state==SetupProgressState.Working){
                            g.MultiplyTransform(matrix);
                            foreach(int x in new[]{-17,1})foreach(int y in new[]{-17,1})
                                g.FillRectangle(Brushes.White,x,y,16,16);
                        }else{
                            using(var pen=new Pen(SetupDrawing.Text,5){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                                if(state==SetupProgressState.Complete){
                                    double t=clock.Elapsed.TotalSeconds-changed;
                                    float zoom=timer.Enabled?(float)(1-Math.Exp(-10*t)*Math.Cos(16*t)):1;
                                    g.ScaleTransform(Math.Max(.01f,zoom),Math.Max(.01f,zoom));
                                    g.DrawLines(pen,new[]{new Point(-14,0),new Point(-5,10),new Point(14,-11)});
                                }
                                else {g.DrawLine(pen,0,-14,0,3);g.FillEllipse(Brushes.White,-3,10,6,6);}
                            }
                        }
                    }
                }
                g.Restore(saved);
            }
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }

    internal sealed class RoundedStatusPanel : Panel
    {
        internal int Divider;
        internal bool ShowReport;
        internal Rectangle Symbol;
        private SetupProgressState state;
        internal SetupProgressState State {set{state=value;Invalidate();}}
        internal RoundedStatusPanel(){DoubleBuffered=true;ResizeRedraw=true;ApplyColors();}
        private void ApplyColors(){BackColor=SystemInformation.HighContrast?SystemColors.Window:SetupDrawing.Surface;Invalidate(true);}
        protected override void OnSystemColorsChanged(EventArgs e){base.OnSystemColorsChanged(e);ApplyColors();}
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Parent==null?BackColor:Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool contrast=SystemInformation.HighContrast;
            float scale=SetupDrawing.Scale;
            using(var shape=SetupDrawing.Rounded(new RectangleF(.5f,.5f,Width-1,Height-1),14*scale))
            using(var fill=new SolidBrush(BackColor))
            using(var edge=new Pen(contrast?SystemColors.WindowText:SetupDrawing.Border)){
                g.FillPath(fill,shape);
                g.DrawPath(edge,shape);
                g.DrawLine(edge,0,Divider,Width,Divider);
                if(ShowReport)return;
            }
            if(Symbol.Width<=0)return;
            using(var pen=new Pen(contrast?SystemColors.WindowText:state==SetupProgressState.Attention?SetupDrawing.Warning:SetupDrawing.Accent,1.8f*scale)
                {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                var saved=g.Save();
                g.TranslateTransform(Symbol.Left,Symbol.Top);
                g.ScaleTransform(scale,scale);
                pen.Width=1.8f;
                if(state==SetupProgressState.Complete)
                    g.DrawLines(pen,new[]{new Point(1,9),new Point(6,14),new Point(17,3)});
                else if(state==SetupProgressState.Attention){
                    g.DrawEllipse(pen,1,1,16,16);
                    g.DrawLine(pen,9,5,9,10);g.DrawLine(pen,9,13,9,13.2f);
                }else{
                    g.DrawArc(pen,1,1,16,16,0,255);
                    g.DrawLines(pen,new[]{new Point(4,1),new Point(7,1),new Point(7,4)});
                }
                g.Restore(saved);
            }
        }
    }

    internal sealed class SmoothButton : Button
    {
        private readonly Timer timer=new Timer {Interval=16};
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private double hover,press,last;
        private bool inside,pressed;
        private bool primary;
        internal bool Primary {get{return primary;}set{primary=value;Invalidate();}}
        internal bool Quiet {get;set;}
        internal SmoothButton()
        {
            Height=40;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Margin=new Padding(8,0,0,0);Cursor=Cursors.Hand;UseVisualStyleBackColor=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            timer.Tick+=delegate {
                double now=clock.Elapsed.TotalSeconds,dt=Math.Min(.05,Math.Max(0,now-last));last=now;
                double h=Enabled&&inside?1:0,p=Enabled&&pressed?1:0;
                hover+=(h-hover)*(1-Math.Exp(-dt*17));press+=(p-press)*(1-Math.Exp(-dt*24));
                if(Math.Abs(h-hover)<.002&&Math.Abs(p-press)<.002){hover=h;press=p;timer.Stop();}Invalidate();
            };
        }
        private void Animate(){if(Visible&&SetupProgress.Motion){last=clock.Elapsed.TotalSeconds;timer.Start();}else{timer.Stop();hover=Enabled&&inside?1:0;press=Enabled&&pressed?1:0;Invalidate();}}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);inside=true;Animate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);inside=false;pressed=false;Animate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){pressed=true;Animate();}}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Animate();}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Space){pressed=true;Animate();}}
        protected override void OnKeyUp(KeyEventArgs e){base.OnKeyUp(e);pressed=false;Animate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);pressed=false;Animate();}
        protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);if(!Enabled){inside=false;pressed=false;}Cursor=Enabled?Cursors.Hand:Cursors.Default;Animate();}
        protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible){timer.Stop();hover=press=0;inside=pressed=false;}}
        // Never let the native rectangular button background leak around the rounded face.
        protected override void OnPaintBackground(PaintEventArgs e){e.Graphics.Clear(Parent==null?BackColor:Parent.BackColor);}
        protected override void OnPaint(PaintEventArgs e)
        {
            if(SystemInformation.HighContrast){base.OnPaint(e);using(var pen=new Pen(SystemColors.WindowText))e.Graphics.DrawRectangle(pen,0,0,Width-1,Height-1);return;}
            // Button's native paint path can skip OnPaintBackground entirely.
            e.Graphics.Clear(Parent==null?BackColor:Parent.BackColor);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            float scale=SetupDrawing.Scale,inset=(float)press*scale;
            var bounds=new RectangleF(1+inset,1+inset,Width-3-2*inset,Height-3-2*inset);
            Color rest=Primary?SetupDrawing.Accent:Parent==null?SetupDrawing.Background:Parent.BackColor;
            if(!Primary&&!Quiet)rest=Color.FromArgb(40,37,54);
            Color fill=SetupDrawing.Mix(rest,Primary?Color.FromArgb(227,209,255):Color.FromArgb(66,60,84),hover);
            fill=SetupDrawing.Mix(fill,Primary?Color.FromArgb(167,129,247):Color.FromArgb(80,70,103),press*.6);
            if(!Enabled)fill=Color.FromArgb(29,34,42);
            using(var shape=SetupDrawing.Rounded(bounds,10*scale)){
                using(var brush=new SolidBrush(fill))e.Graphics.FillPath(brush,shape);
                if(Focused||(!Quiet&&!Primary))using(var pen=new Pen(Focused?Color.FromArgb(236,206,255):Color.FromArgb(90,82,112),Focused?2*scale:scale))e.Graphics.DrawPath(pen,shape);
            }
            if(Focused)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-5,-5),Primary?Color.Black:Color.White,fill);
            if(Quiet){
                // The title-bar close mark should never acquire text ellipses.
                float x=Width/2f,y=Height/2f+inset,r=4*scale;
                using(var pen=new Pen(SetupDrawing.Text,1.5f*scale){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                    e.Graphics.DrawLine(pen,x-r,y-r,x+r,y+r);
                    e.Graphics.DrawLine(pen,x-r,y+r,x+r,y-r);
                }
                return;
            }
            var textBounds=Rectangle.Round(bounds);textBounds.Y+=(int)Math.Round(press*scale);
            TextRenderer.DrawText(e.Graphics,Text,Font,textBounds,!Enabled?Color.FromArgb(130,143,161):Primary?Color.FromArgb(32,20,61):SetupDrawing.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }

    internal sealed class AnimatedLabel : Label
    {
        internal bool SingleLine {get;set;}
        private readonly Timer timer=new Timer {Interval=16};
        private readonly Stopwatch clock=new Stopwatch();
        private string previous="",current="";
        internal AnimatedLabel()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            timer.Tick+=delegate{if(clock.Elapsed.TotalMilliseconds>=240||!SetupProgress.Motion){timer.Stop();previous="";}Invalidate();};
        }
        protected override void OnTextChanged(EventArgs e)
        {
            previous=current;current=Text;base.OnTextChanged(e);
            if(IsHandleCreated&&Visible&&SetupProgress.Motion&&previous.Length>0){clock.Restart();timer.Start();}
            else{previous="";timer.Stop();}Invalidate();
        }
        protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible){timer.Stop();previous="";}}
        protected override void OnPaint(PaintEventArgs e)
        {
            Color background=Parent==null?BackColor:Parent.BackColor;
            e.Graphics.Clear(background);
            var flags=TextFormatFlags.Left|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
            if(SingleLine)flags|=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
            else flags|=TextFormatFlags.Top|TextFormatFlags.WordBreak;
            Color foreground=SystemInformation.HighContrast?SystemColors.WindowText:ForeColor;
            double t=timer.Enabled?Math.Min(1,clock.Elapsed.TotalMilliseconds/240):1;
            // Draw one label at a time, keeping the full line height during a transition.
            bool leaving=t<.30;
            double intensity=leaving?1-t/.30:1-Math.Pow((1-t)/.70,3);
            var area=ClientRectangle;
            area.Offset((int)Math.Round((leaving?-7:10)*(1-intensity)),0);
            TextRenderer.DrawText(e.Graphics,leaving?previous:Text,Font,area,SetupDrawing.Mix(background,foreground,intensity),flags);
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }

    internal enum SetupProgressState {Working,Complete,Attention}
    internal sealed class ProgressTrack : Control
    {
        private readonly Timer timer=new Timer {Interval=20};
        private readonly Stopwatch clock=new Stopwatch();
        private SetupProgressState state;
        private int progress=-1;
        private double displayed=-1,from;
        internal int Progress {
            get{return progress;}
            set {
                if(progress==value)return;
                progress=value;
                from=displayed;
                Animate();
            }
        }
        internal SetupProgressState State {
            get{return state;}
            set{state=value;from=displayed;Animate();}
        }
        internal bool Animating {get{return timer.Enabled;}}
        internal ProgressTrack()
        {
            AccessibleRole=AccessibleRole.ProgressBar;
            AccessibleName="Overall setup progress";
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            timer.Tick+=delegate {
                if(!SetupProgress.Motion){Settle();return;}
                if(progress>=0){
                    double left=Math.Max(0,1-clock.Elapsed.TotalMilliseconds/260);
                    if(left==0){Settle();return;}
                    displayed=progress+(from-progress)*left*left*left;
                }
                Invalidate();
            };
        }
        private void Settle(){timer.Stop();displayed=progress;Invalidate();}
        private void Animate()
        {
            if(!Visible || !SetupProgress.Motion || state==SetupProgressState.Attention ||
               (progress>=0 && (from<0 || progress==from))){Settle();return;}
            clock.Restart();
            timer.Start();
            Invalidate();
        }
        protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);from=progress;Animate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(BackColor);
            if(Width<1||Height<1)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float height=Math.Min(8*SetupDrawing.Scale,Height);
            var bounds=new RectangleF(0,(Height-height)/2,Width,height);
            bool contrast=SystemInformation.HighContrast;
            using(var shape=SetupDrawing.Rounded(bounds,height/2))
            using(var brush=new SolidBrush(contrast?SystemColors.ControlDark:Color.FromArgb(64,58,81))){
                g.FillPath(brush,shape);
                bool waiting=progress<0;
                if(waiting && !timer.Enabled)return;
                float fraction=waiting?.30f:(float)displayed/100;
                if(fraction<=0)return;
                bounds.Width=Math.Min(Width,Math.Max(2,fraction*Width));
                if(waiting)bounds.X=(Width-bounds.Width)*(float)(.5-.5*Math.Cos(clock.Elapsed.TotalSeconds*Math.PI/1.6));
                using(var portion=SetupDrawing.Rounded(bounds,height/2))
                using(var fill=new LinearGradientBrush(bounds,
                    contrast?SystemColors.Highlight:state==SetupProgressState.Attention?SetupDrawing.Warning:Color.FromArgb(139,87,255),
                    contrast?SystemColors.Highlight:state==SetupProgressState.Attention?SetupDrawing.Warning:Color.FromArgb(227,193,255),0f))
                    g.FillPath(fill,portion);
            }
        }
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
    }
}
