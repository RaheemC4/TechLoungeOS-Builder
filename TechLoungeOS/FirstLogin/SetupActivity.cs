using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TechLoungeOS.FirstLogin
{
    // Keep the native read-only editor for selection, copying and assistive
    // technology. Draw the rail using its actual wrapped lines, at screen DPI.
    internal sealed class SetupActivity : Panel
    {
        private readonly LogText log;
        private int dragOffset=-1;
        private bool hovering;
        private int wheelDelta;

        internal SetupActivity(Font face)
        {
            DoubleBuffered=true;
            ResizeRedraw=true;
            log=new LogText(this) {
                Font=face,AccessibleName="Setup activity",BorderStyle=BorderStyle.None,
                Multiline=true,ReadOnly=true,WordWrap=true,ScrollBars=ScrollBars.None,
                AutoSize=false,HideSelection=false
            };
            Controls.Add(log);
        }
        private static int Px(int n){return (int)Math.Round(n*SetupDrawing.Scale);}
        internal int TopLine {get{return log.MessageValue(0xce,0);}} // EM_GETFIRSTVISIBLELINE
        private int Lines {get{return log.MessageValue(0xba,0);}} // EM_GETLINECOUNT
        private int lineHeight;
        private int Page {get{return Math.Max(1,log.Height/Math.Max(1,lineHeight));}}
        internal int Maximum {get{return Math.Max(0,Lines-Page);}}
        internal void FocusLog(){log.Focus();}
        internal void ScrollTo(int line)
        {
            int target=Math.Max(0,Math.Min(Maximum,line));
            log.MessageValue(0xb6,target-TopLine); // EM_LINESCROLL
            Invalidate();
        }
        internal void UpdateLog(string value)
        {
            if(value==log.Text)return;
            int previous=TopLine,start=log.SelectionStart,length=log.SelectionLength;
            bool follow=length==0 && previous>=Maximum;
            log.Text=value;
            PerformLayout();
            if(follow)log.Select(log.TextLength,0);
            else log.Select(Math.Min(start,log.TextLength),length);
            ScrollTo(follow?Maximum:previous);
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if(log==null)return;
            // Snap the viewport to full text lines so descenders and a final
            // wrapped message cannot disappear under the bottom inset.
            lineHeight=TextRenderer.MeasureText("Ag",log.Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding).Height;
            // The native EDIT can round a private typeface differently from
            // GDI+. Use the actual row spacing as soon as two lines exist.
            if(log.IsHandleCreated && Lines>1){
                int start=log.GetFirstCharIndexFromLine(1);
                if(start>0){
                    int distance=log.GetPositionFromCharIndex(start).Y-log.GetPositionFromCharIndex(0).Y;
                    if(distance>0 && distance<2*lineHeight)lineHeight=distance;
                }
            }
            int h=Math.Max(1,Height/lineHeight)*lineHeight;
            log.SetBounds(Px(21),Math.Max(0,(Height-h)/2),Math.Max(1,Width-Px(42)),h);
        }
        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            if(log!=null)log.ForeColor=ForeColor;
        }
        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            if(log!=null)log.BackColor=BackColor;
        }
        private Rectangle Thumb {
            get {
                int total=Lines;
                if(total<=Page)return Rectangle.Empty;
                int height=Math.Min(Height,Math.Max(Px(27),(int)((long)Height*Page/total)));
                int width=Px(hovering||Capture?7:5);
                int top=(int)Math.Round((Height-height)*Math.Min(1,TopLine/(double)(total-Page)));
                return new Rectangle(Width-Px(8)-width/2,top,width,height);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(!log.IsHandleCreated)return;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool contrast=SystemInformation.HighContrast;
            var thumb=Thumb;
            if(!thumb.IsEmpty){
                var tint=contrast?SystemColors.WindowText:hovering||Capture?SetupDrawing.Accent:Color.FromArgb(148,131,191);
                using(var shape=SetupDrawing.Rounded(thumb,thumb.Width*.5f))
                using(var brush=new SolidBrush(tint))g.FillPath(brush,shape);
            }
            // A marker belongs to the first line of each entry, never a wrap.
            int first=TopLine,limit=Math.Min(Lines,first+Page);
            string text=log.Text;
            using(var marker=new SolidBrush(contrast?SystemColors.WindowText:SetupDrawing.Accent)){
                for(int i=first;i<limit;i++){
                    int index=log.GetFirstCharIndexFromLine(i);
                    if(index<0 || index>=text.Length || text[index]=='\r' || text[index]=='\n' || (index>0 && text[index-1]!='\n'))continue;
                    int y=log.Top+log.GetPositionFromCharIndex(index).Y+lineHeight/2+Px(1);
                    int d=Px(6);
                    g.FillEllipse(marker,Px(2),y-d/2,d,d);
                }
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var thumb=Thumb;
            if(e.Button!=MouseButtons.Left || thumb.IsEmpty || e.X<Width-Px(19))return;
            FocusLog();
            if(e.Y>=thumb.Top && e.Y<thumb.Bottom){dragOffset=e.Y-thumb.Top;Capture=true;}
            else ScrollTo(TopLine+(e.Y<thumb.Top?-Page:Page));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool over=e.X>=Width-Px(19);
            if(over!=hovering){hovering=over;Invalidate();}
            if(dragOffset>=0 && Capture){
                int range=Height-Thumb.Height;
                if(range>0)ScrollTo((int)Math.Round((double)(e.Y-dragOffset)*Maximum/range));
            }
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if(!Capture){dragOffset=-1;Invalidate();}
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovering=false;Invalidate();}
        private void Wheel(int delta)
        {
            wheelDelta+=delta;
            int step=SystemInformation.MouseWheelScrollLines;
            if(wheelDelta/120!=0)ScrollTo(TopLine-wheelDelta/120*(step<0?Page:step));
            wheelDelta%=120;
        }
        protected override void OnMouseWheel(MouseEventArgs e){Wheel(e.Delta);}

        private sealed class LogText : TextBox
        {
            private readonly SetupActivity owner;
            internal LogText(SetupActivity owner){this.owner=owner;}
            [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);
            internal int MessageValue(int id,int lines){return (int)SendMessage(Handle,id,IntPtr.Zero,(IntPtr)lines);}
            protected override void WndProc(ref Message m)
            {
                if(m.Msg==0x20a){owner.Wheel(unchecked((short)(m.WParam.ToInt64()>>16)));return;}
                base.WndProc(ref m);
                if(m.Msg==0x100 || m.Msg==0x115 || m.Msg==0x202 || (m.Msg==0x200 && Capture))owner.Invalidate();
            }
        }
    }
}
