using System;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;

partial class MemoryTray {
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attribute,ref int value,int size);
    [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    static void EnableDpi(){
        try{if(SetProcessDpiAwarenessContext(new IntPtr(-4)))return;}catch(EntryPointNotFoundException){}
        SetProcessDPIAware();
    }
    float scale=1;
    float baseScale=1;
    void UpdateScale(){
        opt.界面缩放=Math.Max(100,Math.Min(150,opt.界面缩放));
        var bounds=(opt.X==int.MinValue?Screen.PrimaryScreen:Screen.FromPoint(new Point(opt.X,opt.Y))).WorkingArea;
        float fit=Math.Min((bounds.Width-22)/622f,(bounds.Height-28)/548f);
        scale=Math.Min(baseScale*opt.界面缩放/100f,Math.Max(.8f,fit));
    }
    int U(float dip){return (int)Math.Round(dip*scale);}
    int W{get{return InPill?194:opt.模式==View.迷你?178:opt.模式==View.极简?154:208;}}
    int H{get{return InPill?30:opt.模式==View.迷你?48:opt.模式==View.极简?42:opt.模式==View.日常?86:130;}}
    int CornerRadius{get{return InPill?15:opt.模式==View.极简?10:12;}}
    bool extraPage;
    Color C(int dark,int light){return Color.FromArgb(unchecked((int)0xff000000)|(Light?light:dark));}
    Color surface{get{return C(0x1b1d20,0xf8f9f8);}}
    Color raised{get{return C(0x24272b,0xffffff);}}
    Color fg{get{return C(0xeff1f0,0x1d2624);}}
    Color sub{get{return C(0xabb2b4,0x586461);}}
    Color accent{get{return C(0x9bd5bd,0x206b54);}}
    Color blue{get{return C(0xa6bddb,0x42638d);}}
    Color green{get{return accent;}}
    Color border{get{return C(0x35383c,0xdfe4e1);}}
    Color lift{get{return C(0x2d403b,0xe0efe8);}}
    Color danger{get{return C(0xefa59d,0xab403d);}}
    Color hoverFill{get{return C(0x303438,0xe9edeb);}}
    Color primaryInk{get{return C(0x142e24,0xffffff);}}
    Color frame{get{return C(0x404549,0xcfd7d3);}}
    static GraphicsPath PathRound(float x,float y,float w,float h,float r){
        GraphicsPath p=new GraphicsPath();
        float d=2*Math.Min(Math.Min(w/2,h/2),r);
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void Box(Graphics g,Color c,float x,float y,float w,float h,float r){
        if(w<=0||h<=0)return;
        using(var b=new SolidBrush(c))using(var p=PathRound(x,y,w,h,r))g.FillPath(b,p);
    }
    static void Line(Graphics g,Color c,float x,float y,float a,float b,float thickness=1){
        using(var p=new Pen(c,thickness){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x,y,a,b);
    }
    static void Prepare(Graphics g,float zoom){
        g.ScaleTransform(zoom,zoom);g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    }
    // Paths use a 16-unit grid so outlines and text share the same DPI scale.
    enum Mark { None, Close, Shield, Sweep, Info, Folder, Pin, Monitor, Exit, Down, Refresh, Chevron }
    static void DrawMark(Graphics g,Mark mark,float x,float y,float size,Color ink){
        var state=g.Save();
        g.TranslateTransform(x,y);g.ScaleTransform(size/16,size/16);
        using(var p=new Pen(ink,1.35f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            switch(mark){
            case Mark.Close:
                g.DrawLine(p,3,3,13,13);g.DrawLine(p,13,3,3,13);break;
            case Mark.Shield:
                using(var path=new GraphicsPath()){
                    path.AddLines(new[]{new Point(2,3),new Point(8,1),new Point(14,3),new Point(14,7)});
                    path.AddBezier(14,7,14,11,11,13,8,15);
                    path.AddBezier(8,15,5,13,2,11,2,7);path.CloseFigure();
                    g.DrawPath(p,path);
                }
                g.DrawLines(p,new[]{new PointF(5.4f,7.6f),new PointF(7.3f,9.5f),new PointF(10.8f,5.9f)});break;
            case Mark.Sweep:
                g.DrawLine(p,10,6,14.5f,1.5f);
                using(var path=new GraphicsPath()){
                    path.AddLines(new[]{new Point(5,7),new Point(8,4),new Point(12,8),new Point(9,11)});
                    path.AddLine(9,11,8,15);
                    path.AddBezier(8,15,5,14,2,11,1,8);path.CloseFigure();
                    g.DrawPath(p,path);
                }
                g.DrawLine(p,5,7,9,11);g.DrawLine(p,4,12,5.5f,10.5f);g.DrawLine(p,11,14,15,14);break;
            case Mark.Info:
                g.DrawEllipse(p,1.5f,1.5f,13,13);g.DrawLine(p,8,7,8,11);g.DrawLine(p,8,4.8f,8,5);break;
            case Mark.Folder:
                g.DrawLines(p,new[]{new Point(1,7),new Point(1,3),new Point(6,3),new Point(8,5),new Point(14,5),new Point(14,7)});
                g.DrawPolygon(p,new[]{new Point(1,7),new Point(15,7),new Point(14,13),new Point(2,13)});break;
            case Mark.Pin:
                g.DrawLines(p,new[]{new Point(8,2),new Point(14,8),new Point(12,8),new Point(9,11),new Point(9,14),new Point(2,7),new Point(5,7),new Point(8,4),new Point(8,2)});
                g.DrawLine(p,2,14,5.5f,10.5f);break;
            case Mark.Monitor:
                using(var box=PathRound(1,2,14,12,2))g.DrawPath(p,box);
                g.DrawLines(p,new[]{new Point(3,9),new Point(5,9),new Point(7,5),new Point(9,11),new Point(11,7),new Point(13,7)});break;
            case Mark.Exit:
                g.DrawEllipse(p,1.5f,1.5f,13,13);
                g.DrawLine(p,5.8f,5.8f,10.2f,10.2f);g.DrawLine(p,10.2f,5.8f,5.8f,10.2f);break;
            case Mark.Down:
                g.DrawLine(p,8,2,8,13);g.DrawLines(p,new[]{new Point(4,9),new Point(8,13),new Point(12,9)});break;
            case Mark.Chevron:
                g.DrawLines(p,new[]{new Point(4,6),new Point(8,10),new Point(12,6)});break;
            case Mark.Refresh:
                g.DrawArc(p,2,2,12,12,35,290);
                g.DrawLines(p,new[]{new Point(13,1),new Point(13,5),new Point(9,5)});break;
            }
        }
        g.Restore(state);
    }
    sealed class SoftButton : Button {
        public Mark Symbol;
        public Color HoverInk;
        readonly Tween glow,press;
        public SoftButton(MemoryTray app){
            DoubleBuffered=true;glow=new Tween(app,this);press=new Tween(app,this);
        }
        protected override void OnMouseEnter(EventArgs e){glow.To(1,105);base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){glow.To(0,135);press.To(0,105);base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left)press.To(1,70,.62f);
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e){press.To(0,140);base.OnMouseUp(e);}
        protected override void OnMouseCaptureChanged(EventArgs e){
            if(!Capture)press.To(0,130);base.OnMouseCaptureChanged(e);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter)press.To(1,70,.65f);
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e){press.To(0,130);base.OnKeyUp(e);}
        protected override void OnLostFocus(EventArgs e){press.To(0,130);base.OnLostFocus(e);}
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            float r=Height*.22f, pad=1+press.Value*Math.Min(2,Height*.04f);
            float hover=Enabled?glow.Value:0;
            Color bg=Mix(BackColor,FlatAppearance.MouseOverBackColor,hover);
            Color ink=Mix(ForeColor,HoverInk.IsEmpty?ForeColor:HoverInk,hover);
            Box(g,Mix(bg,ink,press.Value*.11f),pad,pad,Width-pad*2,Height-pad*2,r);
            bool onlyIcon=Symbol==Mark.Close;
            float x=0,mid=Height/2f;
            using(var fmt=new StringFormat(StringFormat.GenericTypographic)){
                fmt.Alignment=StringAlignment.Center;fmt.LineAlignment=StringAlignment.Center;
                fmt.FormatFlags=StringFormatFlags.NoWrap;fmt.Trimming=StringTrimming.EllipsisCharacter;
                if(Symbol!=Mark.None){
                    float size=Height*.43f,space=Height*.19f;
                    float tw=onlyIcon?0:g.MeasureString(Text,Font,Width,fmt).Width;
                    float start=onlyIcon?(Width-size)/2:Math.Max(2,(Width-tw-size-space)/2);
                    if(Symbol==Mark.Chevron){
                        DrawMark(g,Symbol,Width-size-Height*.26f,mid-size/2,size,ink);
                        x=-Height*.6f;
                    }else{
                        DrawMark(g,Symbol,start,mid-size/2,size,ink);x=size+space;
                    }
                }
                if(!onlyIcon)using(var b=new SolidBrush(ink))
                    g.DrawString(Text,Font,b,new RectangleF(Math.Max(0,x),0,Width-Math.Abs(x),Height),fmt);
            }
            if(Focused&&ShowFocusCues)
                using(var p=new Pen(ForeColor))using(var path=PathRound(3,3,Width-6,Height-6,r))g.DrawPath(p,path);
        }
    }
    static Font Face(float size,bool bold=false,bool latin=false){
        return new Font(latin?(bold?"Segoe UI Semibold":"Segoe UI"):"Microsoft YaHei UI",size,(!latin&&bold)?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    static void T(Graphics g,string s,float x,float y,float w,float size,Color col,bool bold=false,int align=0,bool latin=false,string typeface=null){
        // Snap the baseline to device pixels and rasterize each glyph at its final size.

        using(var matrix=g.Transform){
            float vertical=matrix.Elements[3];
            if(vertical>0)y=(float)Math.Round(y*vertical)/vertical;
        }
        using(var f=typeface==null?Face(size,bold,latin):new Font(typeface,size,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var b=new SolidBrush(col))
        using(var fmt=new StringFormat(StringFormat.GenericTypographic)){
            fmt.FormatFlags=StringFormatFlags.NoWrap;
            fmt.Alignment=align==1?StringAlignment.Far:align==2?StringAlignment.Center:StringAlignment.Near;
            fmt.LineAlignment=StringAlignment.Center;fmt.Trimming=StringTrimming.EllipsisCharacter;
            g.DrawString(s,f,b,new RectangleF(x,y-size,w,size*2),fmt);
        }
    }
    static Icon NumberIcon(int n){
        using(var bitmap=new Bitmap(64,64))using(var g=Graphics.FromImage(bitmap)){
            Prepare(g,1);
            Box(g,n>=90?Color.FromArgb(199,62,75):n>=80?Color.FromArgb(151,83,22):Color.FromArgb(0,113,101),0,0,64,64,13);
            T(g,n<0?"?":n.ToString(),-2,30,68,n==100?34:47,Color.White,true,2,true);
            IntPtr h=bitmap.GetHicon();try{using(var ic=Icon.FromHandle(h))return (Icon)ic.Clone();}finally{DestroyIcon(h);}
        }
    }
    readonly Dictionary<string,Bitmap> logos=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
    void AppIcon(Graphics g,Group app,float x,float y,int side){
        Bitmap bmp;
        if(!logos.TryGetValue(app.name,out bmp)){
            if(logos.Count>=64){foreach(var b in logos.Values)if(b!=null)b.Dispose();logos.Clear();}
            try{
                using(var p=Process.GetProcessById(app.ids[0])){
                    string path=p.MainModule.FileName;
                    if(!path.StartsWith(@"\\")&&p.ProcessName==app.name)
                        using(var icon=Icon.ExtractAssociatedIcon(path))if(icon!=null)bmp=icon.ToBitmap();
                }
            }catch{}
            logos[app.name]=bmp;
        }
        if(bmp!=null)g.DrawImage(bmp,x,y,side,side);
        else{
            Box(g,lift,x,y,side,side,side*.26f);
            T(g,app.name.Substring(0,1).ToUpperInvariant(),x,y+side/2,side,side*.55f,accent,true,2);
        }
    }
    void Graph(Graphics g,float x,float y,float w,float h,Color tone){
        var data=samples.Select(v=>v.Item2).Where(v=>v>=0).ToArray();
        for(int j=0;j<3;j++)Line(g,Color.FromArgb(110,border),x,y+j*h/2,x+w,y+j*h/2);
        if(data.Length==0)return;
        double low=data.Min(),high=data.Max(),span=Math.Max(2,high-low+.6);
        double bottom=Math.Max(0,Math.Min(100-span,(high+low-span)*.5));
        PointF[] pts=data.Select((d,j)=>new PointF(x+w*(j+1-data.Length)/Math.Max(1,data.Length-1)+w,y+h-(float)((d-bottom)/span*h))).ToArray();
        PointF end=pts[pts.Length-1];
        if(pts.Length>=2){
            using(var path=new GraphicsPath()){
                path.AddCurve(pts,.26f);
                using(var p=new Pen(tone,2.1f){LineJoin=LineJoin.Round})g.DrawPath(p,path);
                path.AddLine(end.X,end.Y,end.X,y+h+2);path.AddLine(end.X,y+h+2,x,y+h+2);path.CloseFigure();
                using(var b=new LinearGradientBrush(new RectangleF(x,y-1,w,h+5),Color.FromArgb(100,tone),Color.FromArgb(0,tone),90f))g.FillPath(b,path);
            }
        }
        Box(g,Color.FromArgb(49,tone),end.X-6,end.Y-6,12,12,6);
        Box(g,tone,end.X-3,end.Y-3,6,6,3);
    }
    void Arrow(Graphics g,float x,float y,bool down,Color color){
        int d=down?1:-1;
        Line(g,color,x,y-d*5,x,y+d*5,1.7f);
        Line(g,color,x,y+d*5,x-4,y+d,1.7f);Line(g,color,x,y+d*5,x+4,y+d,1.7f);
    }
    static string DeskRate(double n){
        if(n>=1073741824)return (n/1073741824.0).ToString("0.0")+"G/s";
        if(n>=1048576)return (n/1048576.0).ToString(n<104857600?"0.0":"0")+"M/s";
        return (n/1024).ToString("0")+"K/s";
    }
    void SmallHeat(Graphics g,float x,float y,float width){
        var t=CurrentHeat();
        if(t.Source==null){T(g,L("温度 —"),x,y,width,11,sub,false,1);return;}
        string sensor=t.Source.Label=="CPU 核心峰值"?"CPU":t.Source.Label=="系统热区"?L("热区"):L(t.Source.Label);
        string value=sensor+" "+t.Source.Degrees;
        if(!t.Delta.HasValue){
            T(g,value,x,y,width-26,10.6f,sub,false,1);
            Box(g,border,x+width-20,y-1,20,2,1);
            Box(g,green,x+width-20,y-1,20*(float)Math.Min(1,t.Coverage/60),2,1);
            return;
        }
        string delta=t.Delta.Value==0?"±0°":t.Delta.Value.ToString("+0.#;-0.#")+"°";
        Color tone=t.Delta>0?amber:t.Delta<0?green:sub;
        float suffix=delta.Length>4?34:26;
        if(value.Length>8&&width-suffix<60)value=sensor+" "+t.Source.Value.ToString("0")+"°C";
        T(g,value,x,y,width-suffix-2,10.6f,sub,false,1);
        T(g,delta,x+width-suffix,y,suffix,10.8f,tone,true,1,true);
    }
    void CompactRow(Graphics g,float y,bool slim){
        if(!slim)Box(g,raised,5,y-10,W-10,20,7);
        Feedback(g,panelTouch[3],5,y-10,W-10,20,7);
        var r=FocusGroup();
        if(r==null){T(g,IsPinned?L("应用未运行"):L("读取中"),12,y,W-24,11,sub);return;}
        float x=10;
        if(!slim&&!Redact){AppIcon(g,r,11,y-7,14);x=29;}
        var tag=FocusTag(r);
        if(tag.Length>0){T(g,tag,x,y,23,10.3f,accent,true);x+=24;}
        string amount=slim?ShortSize(r.bytes):MB(r.bytes);
        float right=slim?42:65;
        T(g,TitleOf(r),x,y,W-x-right-15,11.5f,fg,true);
        T(g,amount,W-right-10,y,right,11.2f,sub,true,1,true);
    }
    void CompactExtras(Graphics g){
        const float a=68,b=88;
        Feedback(g,panelTouch[4],4,58,W-8,40,7);
        var h=hw;
        var state=g.Save();
        float page=turn.Active?turn.Value:extraPage?1:0;
        if(turn.Active){
            g.SetClip(new RectangleF(5,58,174,40),CombineMode.Intersect);
            g.TranslateTransform(SecondPage?(1-page)*28:-page*28,0);
        }
        if(!SecondPage){
            T(g,"GPU  "+P(h.gpu),10,a,75,10.9f,fg,true,0,true);
            T(g,L("磁盘  ")+P(h.busy),85,a,79,10.6f,fg,true);
            T(g,L("延迟  ")+h.ping,10,b,85,10.6f,sub);
            T(g,L("电池健康  ")+h.battery,98,b,82,10.6f,sub);
        }else{
            T(g,L("显存"),10,a,34,10.5f,sub);
            T(g,h.vram.Replace(" MiB","M").Replace(" GiB","G"),40,a,137,11,fg,true,1,true);
            T(g,L("读写"),10,b,34,10.5f,sub);
            string rate=h.read<0?"—":DeskRate(h.read)+" / "+DeskRate(h.write);
            T(g,rate,40,b,137,10.8f,fg,true,1,true);
        }
        g.Restore(state);
        // Mask only the secondary data while the page changes.
        if(turn.Active)Box(g,Color.FromArgb((int)(245*(1-Math.Abs(2*page-1))),surface),5,58,174,40,7);
        float d=Push(panelTouch[4]);
        Box(g,Mix(lift,accent,.18f*panelTouch[4]),181+d,59+d,20-2*d,38-2*d,6);
        T(g,SecondPage?"2/2":"1/2",181,69,20,9,accent,true,2,true);
        float dir=1-2*page;
        Line(g,accent,191-2*dir,80,191+2*dir,84,1.4f);
        Line(g,accent,191+2*dir,84,191-2*dir,88,1.4f);
    }
    void HeaderActions(Graphics g,float open){
        int cx=W-36,cy=opt.模式==View.极简?12:15;
        float arrow=panelTouch[1],dots=panelTouch[2];
        Feedback(g,arrow,cx-10,cy-10,20,20,6);
        Feedback(g,dots,W-23,cy-10,20,20,6);
        float d=(1-2*open)*(2-.45f*Push(arrow)),span=4-Push(arrow);
        Color ink=Mix(sub,accent,arrow);
        Line(g,ink,cx-span,cy-d,cx,cy+d,1.5f);
        Line(g,ink,cx,cy+d,cx+span,cy-d,1.5f);
        for(int j=-1;j<=1;j++)Box(g,Mix(sub,accent,dots),W-14.3f+(4.6f-Push(dots))*j,cy-1.3f,2.6f,2.6f,1.3f);
    }
    void PaintWidget(Graphics g,float zoom,float animatedHeight=0){
        Prepare(g,zoom);
        if(InPill){Capsule(g);return;}
        if(opt.模式==View.迷你){Mini(g);return;}
        bool slim=opt.模式==View.极简,more=opt.模式==View.详细;
        float height=animatedHeight>0?animatedHeight:H;
        float open=Math.Max(0,Math.Min(1,(height-86)/44));
        double ram=valid?Math.Floor(Percent(current)):-1;
        Color hue=MeterColor(ram);
        using(var path=PathRound(.5f,.5f,W-1,height-1,CornerRadius))
        using(var bg=new LinearGradientBrush(new RectangleF(0,0,W,height),raised,surface,60f))
        using(var pen=new Pen(frame,1)){
            g.FillPath(bg,path);g.DrawPath(pen,path);
        }
        if(slim){
            Box(g,hue,10,8,3,9,1.5f);
            T(g,P(ram),18,12,44,14,fg,true,0,true);
            if(panelTouch.Hot==1||panelTouch.Hot==2)HeaderActions(g,0);
            else SmallHeat(g,57,12,87);
            CompactRow(g,31,true);return;
        }
        T(g,P(ram),10,15,56,18,fg,true,0,true);
        Graph(g,60,9,35,13,hue);
        T(g,"CPU "+P(cpu),106,15,56,10.9f,sub,true,0,true);
        HeaderActions(g,open);
        Arrow(g,14,36,true,green);T(g,DeskRate(down),23,36,49,10.9f,fg,true,0,true);
        Arrow(g,81,36,false,blue);T(g,DeskRate(up),90,36,51,10.9f,fg,true,0,true);
        T(g,valid?L("余 ")+(current.available/1073741824.0).ToString("0.0")+"G":"—",140,36,57,10.7f,sub,false,1);
        string mem=valid?((current.total-current.available)/1073741824.0).ToString("0.0")+" / "+
            (current.total/1073741824.0).ToString("0.0")+" G":"—";
        var temps=hw.temp;
        if(more&&SecondPage&&temps.Contains("°")){
            T(g,"CPU / GPU",10,52,65,10.6f,sub,false,0,true);
            T(g,temps,75,52,122,10.6f,sub,false,1,true);
        }else{
            T(g,mem,10,52,90,10.6f,sub,false,0,true);
            SmallHeat(g,99,52,98);
        }
        if(open>0){
            var clip=g.Save();
            g.SetClip(new RectangleF(0,58,W,44*open),CombineMode.Intersect);
            CompactExtras(g);g.Restore(clip);
        }
        CompactRow(g,height-14,false);
    }
    void Draw(object sender,PaintEventArgs e){
        if(Docked){
            if(dock!=null)DrawBar(e.Graphics,panel.ClientSize,dock.Tall,dock.Dpi);
            return;
        }
        if(resize.Active)DrawResize(e.Graphics);else PaintWidget(e.Graphics,scale);
    }
    void ChangeMode(View mode){
        if(Docked){opt.模式=mode;SwitchDock(false);return;}
        // Layout uses the previous target as its anchor. A second click reverses
        // the expansion from the *current* height instead of jumping to the end.
        var previous=resize.Active?lastBounds.Size:panel.Size;
        if(resize.Active&&expandingRows&&mode!=opt.模式&&(mode==View.日常||mode==View.详细))
            resize.Stop();
        else FinishResize();
        Rectangle b=Screen.FromControl(panel).WorkingArea;
        bool right=opt.X+previous.Width/2>b.Left+b.Width/2,lower=opt.Y+previous.Height/2>b.Top+b.Height/2;
        CancelPointer();
        panelTouch.Clear();panel.Cursor=Cursors.Default;
        BeginResize(mode);
        if(mode!=View.详细){extraPage=false;turn.Snap(0);}
        opt.模式=mode;UpdateScale();extraAt=networkDue=0;
        if(right)opt.X+=previous.Width-U(W);
        if(lower)opt.Y+=previous.Height-U(H);
        LayoutPanel();Save();
    }
    void LayoutPanel(){
        FinishResize();
        if(Docked){PrepareDock();StyleMenu();return;}
        var size=new Size(U(W),U(H));
        panel.BackColor=surface;
        panel.Opacity=exerciseMotion?0:Math.Max(.3,Math.Min(1,opt.不透明度百分比/100.0));panel.TopMost=opt.置顶;
        Rectangle b=opt.X==int.MinValue?Screen.PrimaryScreen.WorkingArea:Screen.FromPoint(new Point(opt.X,opt.Y)).WorkingArea;
        lastArea=b;ApplyCorner(b,size);
        if(opt.X==int.MinValue){opt.X=b.Right-size.Width-U(22);opt.Y=b.Bottom-size.Height-U(22);}
        opt.X=Math.Max(b.Left,Math.Min(b.Right-size.Width,opt.X));opt.Y=Math.Max(b.Top,Math.Min(b.Bottom-size.Height,opt.Y));
        PlacePanel(new Rectangle(new Point(opt.X,opt.Y),size));folded=false;
        RestartRotation();
        StyleMenu();
    }
    void StyleMenu(){
        if(Math.Abs(menu.Font.Size-U(13))>.1)menu.Font=Face(U(13));
        if(!(menu.Renderer is MenuStyle))menu.Renderer=new MenuStyle(this);
        FormatMenu(menu);
        panel.Invalidate();
    }
    void FormatMenu(ToolStripDropDown strip){
        strip.SuspendLayout();
        try{
            strip.Padding=new Padding(0,U(3),0,U(3));
            foreach(ToolStripItem item in strip.Items){
                if(item is ToolStripSeparator)continue;
                item.Padding=new Padding(U(4),U(3),U(4),U(3));
                item.Margin=Padding.Empty;
                var branch=item as ToolStripMenuItem;
                if(branch!=null&&branch.HasDropDownItems){
                    branch.DropDown.Font=menu.Font;
                    branch.DropDown.Renderer=menu.Renderer;
                    FormatMenu(branch.DropDown);
                }
            }
        }finally{strip.ResumeLayout(true);}
    }
    int Hit(Point pt){
        if(Docked)return 3;
        if(InPill)return pt.X>=U(65)?3:5;
        if(opt.模式==View.迷你)return pt.X>U(47)&&pt.Y<U(24)?3:0;
        if(pt.Y<U(opt.模式==View.极简?22:27)&&pt.X>=U(W-47))return pt.X>=U(W-24)?2:1;
        if(opt.模式==View.极简)return pt.Y>=U(22)?3:0;
        if(pt.Y>=U(H-25))return 3;
        if(opt.模式==View.详细&&pt.Y>=U(58)&&pt.Y<U(100))return 4;
        return 0;
    }
    class MenuStyle:ToolStripProfessionalRenderer{
        readonly Dictionary<ToolStripItem,Tween> highlights=new Dictionary<ToolStripItem,Tween>();
        MemoryTray owner;
        public MenuStyle(MemoryTray mt){owner=mt;RoundedEdges=false;}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(owner.raised);}
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
        // WinForms can lay out an item wider than the visible drop-down.
        // Align every part of the row to the same inset, visible rectangle.
        Rectangle Inner(ToolStripItem item){
            var parent=item.GetCurrentParent();
            int width=parent==null?item.Width:Math.Min(item.Width,parent.ClientSize.Width-item.Bounds.Left);
            int dx=owner.U(3),dy=owner.U(1);
            return new Rectangle(dx,dy,Math.Max(1,width-2*dx),Math.Max(1,item.Height-2*dy));
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){
            Rectangle r=Inner(e.Item);
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            float k=owner.scale,x=r.Left+10*k,y=r.Top+r.Height*.5f;
            Line(g,owner.accent,x-3.5f*k,y,x-k,y+2.5f*k,1.4f*k);
            Line(g,owner.accent,x-k,y+2.5f*k,x+4*k,y-3*k,1.4f*k);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            var r=Inner(e.Item);
            r.Inflate(-owner.U(14),0);
            // GDI rounds centered text down for odd client widths.
            r.Width+=r.Width%2;
            var flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|
                TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,r,e.Item.Enabled?owner.fg:owner.sub,flags);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            Tween hot;
            bool selected=e.Item.Selected&&e.Item.Enabled;
            if(!highlights.TryGetValue(e.Item,out hot)){
                if(!selected)return;
                var strip=e.Item.GetCurrentParent();
                if(strip==null)return;
                hot=new Tween(owner,strip);
                highlights.Add(e.Item,hot);
                strip.VisibleChanged+=(s,args)=>{if(!strip.Visible&&hot.Goal!=0)hot.Snap(0);};
            }
            hot.To(selected?1:0,selected?88:105,selected?.42f:0);
            if(hot.Value<=0)return;
            Rectangle r=Inner(e.Item);
            Color bg=Mix(owner.raised,e.Item.Pressed?Mix(owner.lift,owner.accent,.13f):owner.lift,hot.Value);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            Box(e.Graphics,bg,r.Left-.5f,r.Top-.5f,r.Width,r.Height,owner.U(5));
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
            var r=Inner(e.Item);
            float k=owner.scale,x=r.Right-9*k,y=r.Top+r.Height/2f;
            float sign=e.Direction==ArrowDirection.Left?-1:1;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            Line(e.Graphics,owner.sub,x-sign*1.5f*k,y-3*k,x+sign*1.5f*k,y,1.2f*k);
            Line(e.Graphics,owner.sub,x+sign*1.5f*k,y,x-sign*1.5f*k,y+3*k,1.2f*k);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            var r=Inner(e.Item);
            float y=e.Item.Height*.5f;
            Line(e.Graphics,owner.border,r.Left+owner.U(5),y,r.Right-owner.U(5),y);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){using(var pen=new Pen(owner.border))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
    }
    void WireWidget(){
        using(var g=Graphics.FromHwnd(IntPtr.Zero))baseScale=Math.Max(1,g.DpiX/96f);
                UpdateScale();
        panel.DpiChangedBySystem=dpi=>{
            if(dpi<=0||panel.IsDisposed)return;
            baseScale=dpi/96f;
            if(Docked){UpdateScale();scanAt=0;return;}
            FinishResize();opt.X=panel.Left;opt.Y=panel.Top;
            UpdateScale();LayoutPanel();
        };
        menu.Opening+=(s,e)=>{FinishResize();panelTouch.Clear();FormatMenu(menu);};
        int pressed=0;
        bool moved=false;
        panel.MouseDown+=(s,e)=>{
            if(e.Button!=MouseButtons.Left||dodging)return;
            if(!expandingRows||Hit(e.Location)!=1)FinishResize();
            pressed=Hit(panel.PointToClient(Cursor.Position));
            if(pressed!=5)CloseFly();
            start=Cursor.Position;origin=panel.Location;drag=true;moved=false;panel.Capture=true;
            panelTouch.Press(ActionIndex(pressed));
        };
        panel.MouseMove+=(s,e)=>{
            if(resize.Active&&!drag)return;
            int mark=ActionIndex(Hit(e.Location));
            if(!drag||!moved)panelTouch.Move(mark);
            panel.Cursor=mark<0?Cursors.Default:Cursors.Hand;
            if(!drag)return;
            Point p=Cursor.Position;
            if(!moved&&Math.Abs(start.X-p.X)+Math.Abs(start.Y-p.Y)<4)return;
            if(!moved){FinishResize();CloseFly();panelTouch.Clear();moved=true;}
            if(Docked||opt.锁定位置)return;
            Rectangle b=Screen.FromPoint(p).WorkingArea;
            int x=origin.X+p.X-start.X,y=origin.Y+p.Y-start.Y;
            panel.Location=new Point(x<b.Left+16?b.Left:x+panel.Width>b.Right-16?b.Right-panel.Width:x,y<b.Top+16?b.Top:y+panel.Height>b.Bottom-16?b.Bottom-panel.Height:y);
        };
        panel.MouseLeave+=(s,e)=>panelTouch.Move(-1);
        panel.MouseUp+=async (s,e)=>{
            if(e.Button!=MouseButtons.Left||!drag)return;
            drag=false;panelTouch.Release();panel.Capture=false;
            if(moved||Math.Abs(start.X-Cursor.Position.X)+Math.Abs(start.Y-Cursor.Position.Y)>=4){
                if(Docked||opt.锁定位置)return;opt.常驻位置=Corner.自由放置;opt.X=panel.Left;opt.Y=panel.Top;lastArea=Screen.FromControl(panel).WorkingArea;Save();return;
            }
            if(pressed!=Hit(e.Location))return;
            if(pressed==2)menu.Show(Cursor.Position);
            if(pressed==4)TurnPage();
            if(pressed==5)ToggleFly();
            if(pressed==1)ChangeMode(opt.模式==View.详细?View.日常:View.详细);
            if(pressed==3&&!Redact)await Ranking();
        };
        panel.MouseCaptureChanged+=(s,e)=>{if(!panel.Capture&&drag){drag=false;panelTouch.Clear();}};
    }
    int ActionIndex(int hit){return hit==0||hit==3&&Redact?-1:hit;}
    class SoftPanel:Panel{
        public SoftPanel(){DoubleBuffered=true;}
    }
    class Switch:CheckBox{
        public Color on,off;
        readonly Tween thumb;
        public Switch(MemoryTray app){AutoSize=false;Cursor=Cursors.Hand;DoubleBuffered=true;thumb=new Tween(app,this);}
        protected override void OnCheckedChanged(EventArgs e){
            if(thumb!=null)thumb.To(Checked?1:0,IsHandleCreated?155:0);
            base.OnCheckedChanged(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            float y=Height*.08f,s=Height-2*y;
            Box(g,Mix(off,on,thumb.Value),0,0,Width,Height,Height/2f);
            Box(g,Color.White,y+(Width-s-2*y)*thumb.Value,y,s,s,s/2f);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
        }
    }
    // Only the immediate parent waits for its child. ShowDialog would also
    // disable the desktop widget and its non-activating preview on this thread.
    SheetForm page;
    sealed class SheetForm:Form {
        const int WM_ACTIVATEAPP=0x001c;
        public Action LeavingApp;
        public SheetForm(){DoubleBuffered=true;ShowInTaskbar=false;}
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if(m.Msg==WM_ACTIVATEAPP&&m.WParam==IntPtr.Zero&&Visible&&LeavingApp!=null)LeavingApp();
        }
    }
    void ClosePages(SheetForm keep=null){
        for(var top=page;top!=null&&top!=keep;){
            var parent=top.Owner as SheetForm;
            top.Close();
            if(page!=parent)break;
            top=parent;
        }
    }
    bool BeginPage(string name){
        CancelPointer();
        // A repeat click toggles the page. From a child, return to the
        // existing page instead of rebuilding its list and losing selection.
        for(var p=page;p!=null;p=p.Owner as SheetForm){
            if(p.Name!=name)continue;
            if(p==page)p.Close();
            else ClosePages(p);
            return false;
        }
        ClosePages();
        return page==null;
    }
    SheetForm Sheet(string title,string desc,int w,int h,Func<string> heading=null){
        var f=new SheetForm{Text=title+"    ·    MemoryTray",StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.None,MaximizeBox=false,MinimizeBox=false,ShowIcon=false,AutoScaleMode=AutoScaleMode.None,ClientSize=new Size(U(w),U(h)),BackColor=surface,ForeColor=fg,Font=Face(U(13)),KeyPreview=true};
        using(var clip=PathRound(0,0,f.Width,f.Height,U(15)))f.Region=new Region(clip);
        var close=QuietButton(f,L("关闭"),w-53,16,36,()=>f.Close(),Mark.Close);
        close.AccessibleName=L("关闭");
        Point mouse=Point.Empty;
        f.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left&&e.Y<U(73))mouse=e.Location;};
        f.MouseMove+=(s,e)=>{if(e.Button==MouseButtons.Left&&!mouse.IsEmpty)f.Location=new Point(Cursor.Position.X-mouse.X,Cursor.Position.Y-mouse.Y);};
        f.MouseUp+=(s,e)=>mouse=Point.Empty;
        f.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)f.Close();};
        f.HandleCreated+=(s,e)=>{try{int value=Light?0:1;DwmSetWindowAttribute(f.Handle,20,ref value,4);}catch{}};
        f.Paint+=(s,e)=>{
            Prepare(e.Graphics,scale);
            using(var line=new Pen(border))using(var rim=PathRound(.5f,.5f,w-1,h-1,15))e.Graphics.DrawPath(line,rim);
            T(e.Graphics,heading==null?title:heading(),24,33,w-72,20,fg,true);
            T(e.Graphics,desc,24,61,w-48,12.5f,sub);
        };
        return f;
    }
    async void ShowDetails(Form owner,string title,string content){
        using(var f=Sheet(title,"",460,274)){
            f.StartPosition=FormStartPosition.CenterParent;
            var body=new TextBox{Text=content.Replace("\r\n","\n").Replace("\n",Environment.NewLine),
                Multiline=true,ReadOnly=true,WordWrap=true,BorderStyle=BorderStyle.None,
                BackColor=surface,ForeColor=fg,Font=Face(U(14)),AccessibleName=title};
            Position(f,body,24,65,412,125);
            if(body.TextLength>0&&body.GetPositionFromCharIndex(body.TextLength-1).Y+body.Font.Height>body.Height)
                body.ScrollBars=ScrollBars.Vertical;
            f.ActiveControl=ActionButton(f,L("关闭"),340,214,96,()=>f.Close());
            await OpenSheet(f,"details",owner);
        }
    }
    void Position(Control parent,Control c,int x,int y,int w,int h){
        c.Bounds=new Rectangle(U(x),U(y),U(w),U(h));parent.Controls.Add(c);
    }
    SoftButton ActionButton(Control parent,string text,int x,int y,int w,Action click,bool hot=false){
        var b=new SoftButton(this){Text=text,FlatStyle=FlatStyle.Flat,BackColor=hot?accent:raised,
            ForeColor=hot?primaryInk:fg,Cursor=Cursors.Hand,Font=Face(U(13),hot),UseVisualStyleBackColor=false,TabStop=true};
        b.FlatAppearance.BorderSize=0;
        b.FlatAppearance.MouseOverBackColor=hot?C(0xb1e0cc,0x185b46):hoverFill;
        Position(parent,b,x,y,w,36);
        b.Click+=(s,e)=>click();
        return b;
    }
    SoftButton QuietButton(Control parent,string text,int x,int y,int w,Action click,Mark symbol=Mark.None){
        var b=ActionButton(parent,text,x,y,w,click);
        b.BackColor=parent.BackColor;b.ForeColor=sub;b.HoverInk=fg;b.Symbol=symbol;
        return b;
    }
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    static bool PointerDown(){return GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0;}
    bool InPlugin(IntPtr window){
        int pid;
        return page!=null&&GetWindowThreadProcessId(window,out pid)==GetWindowThreadProcessId(page.Handle,out pid);
    }
    void CheckOutsidePress(IntPtr hit){
        if(page==null||drag||menu.Visible||InPlugin(hit))return;
        CancelPointer();ClosePages();
    }
    void WatchUnfocusedPage(SheetForm root){
        // Windows may leave focus in the previous app when a tool window
        // opens from a non-activating widget. In that case we cannot lose
        // activation. Check mouse presses only until activation or dismissal.
        if(InPlugin(GetForegroundWindow()))return;
        bool wasDown=PointerDown();
        var watch=new System.Windows.Forms.Timer{Interval=32};
        watch.Tick+=(s,e)=>{
            if(page==null||InPlugin(GetForegroundWindow())){watch.Stop();return;}
            bool down=PointerDown();
            if(down&&!wasDown)CheckOutsidePress(WindowFromPoint(Cursor.Position));
            wasDown=down;
        };
        root.Disposed+=(s,e)=>watch.Dispose();
        watch.Start();
    }
    Task<DialogResult> OpenSheet(SheetForm f,string name,Form owner=null){
        if(test){
            PreviewSheet(f,name);
            return Task.FromResult(DialogResult.Cancel);
        }
        var parent=owner as SheetForm;
        if(parent!=page||ending)return Task.FromResult(DialogResult.Cancel);
        CancelPointer();
        if(Animate){
            var fade=new Tween(this,f,t=>f.Opacity=.5+.5*t);
            f.Opacity=.5;f.Shown+=(s,e)=>fade.To(1,125);
        }
        var closed=new TaskCompletionSource<DialogResult>();
        f.Name=name;
        f.LeavingApp=()=>{
            // WM_ACTIVATEAPP reaches every window. Let Windows finish switching
            // focus, then dismiss only the chain that actually lost activation.
            if(page==f)f.BeginInvoke((Action)(()=>{
                if(page==f&&!f.IsDisposed){CancelPointer();ClosePages();}
            }));
        };
        f.FormClosing+=(s,e)=>{
            if(parent!=null&&!parent.IsDisposed)parent.Enabled=true;
        };
        f.Disposed+=(s,e)=>{
            if(page==f)page=parent;
            closed.TrySetResult(f.DialogResult==DialogResult.None?DialogResult.Cancel:f.DialogResult);
        };
        page=f;
        if(parent==null){
            f.Show();
            if(page==f){f.Activate();WatchUnfocusedPage(f);}
        }
        else{
            if(f.StartPosition==FormStartPosition.CenterParent){
                var area=Screen.FromControl(parent).WorkingArea;
                f.StartPosition=FormStartPosition.Manual;
                f.Location=new Point(
                    Math.Max(area.Left,Math.Min(area.Right-f.Width,parent.Left+(parent.Width-f.Width)/2)),
                    Math.Max(area.Top,Math.Min(area.Bottom-f.Height,parent.Top+(parent.Height-f.Height)/2)));
            }
            f.Show(parent);
            if(page==f)parent.Enabled=false;
        }
        return closed.Task;
    }
    void PreviewSheet(Form f,string name){
        f.Opacity=0;f.Show();
        f.Refresh();
        using(var bmp=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));bmp.Save(Path.Combine(Application.StartupPath,name+".png"));
        }
        f.Hide();
    }
    void Tabs(Form f,string[] labels,int w,Action<int> select){
        var tabs=new List<Button>();
        Action<int> activate=idx=>{
            for(int i=0;i<tabs.Count;i++){
                var b=tabs[i];b.ForeColor=i==idx?accent:sub;b.BackColor=i==idx?lift:surface;
            }
            select(idx);
        };
        for(int i=0;i<labels.Length;i++){
            int j=i;
            tabs.Add(ActionButton(f,labels[i],22+i*(w+5),88,w,()=>activate(j)));
        }
        activate(test&&labels.Length==4?3:0);
    }
    class StepField:SoftPanel{
        public TextBox input;
        public int min,max;
        public int Number{
            get {int n;if(!Int32.TryParse(input.Text,out n))return min;return Math.Max(min,Math.Min(max,n));}
            set {input.Text=Math.Max(min,Math.Min(max,value)).ToString();}
        }
        public StepField(MemoryTray app,int initial,int low,int high){
            min=low;max=high;BackColor=app.lift;
            input=new TextBox{BorderStyle=BorderStyle.None,BackColor=BackColor,ForeColor=app.fg,TextAlign=HorizontalAlignment.Center,Font=Face(app.U(13),true,true),MaxLength=6};
            app.Position(this,input,26,4,56,21);Number=initial;
            input.KeyPress+=(s,e)=>{if(!char.IsDigit(e.KeyChar)&&!char.IsControl(e.KeyChar))e.Handled=true;};
            input.Leave+=(s,e)=>Number=Number;
            input.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Up)Number++;if(e.KeyCode==Keys.Down)Number--;};
            foreach(int sign in new[]{-1,1}){
                int step=sign;
                var btn=new SoftButton(app){FlatStyle=FlatStyle.Flat,Text=step>0?"+":"−",Font=Face(app.U(15),true,true),Cursor=Cursors.Hand,BackColor=BackColor,ForeColor=app.accent,AccessibleName=step>0?L("增加"):L("减少")};
                btn.FlatAppearance.MouseOverBackColor=app.surface;btn.FlatAppearance.BorderSize=0;btn.Click+=(s,e)=>Number+=step;
                app.Position(this,btn,step>0?82:0,0,26,28);
            }
            using(var clip=PathRound(0,0,app.U(108),app.U(28),app.U(7)))Region=new Region(clip);
        }
    }
    async Task Settings(){
        if(!BeginPage("settings"))return;
        using(var f=Sheet(L("偏好设置"),L("自定义悬浮窗和提醒，保存后生效。"),476,548)){
            var copy=json.Deserialize<Options>(json.Serialize(opt));
            View originalMode=copy.模式;
            var bodies=new List<Panel>();
            var readback=new List<Action>();
            for(int page=0;page<4;page++){
                var body=new SoftPanel{BackColor=raised};
                Position(f,body,22,138,432,338);
                using(var shape=PathRound(0,0,body.Width,body.Height,U(14)))body.Region=new Region(shape);
                bodies.Add(body);
                int row=0;
                Action<string,Control,int> add=(title,c,width)=>{
                    int y=row*48;
                    body.Paint+=(s,e)=>{
                        var st=e.Graphics.Save();Prepare(e.Graphics,scale);
                        T(e.Graphics,title,17,y+24,239,13,fg);
                        if(y>0)Line(e.Graphics,border,17,y,414,y);
                        e.Graphics.Restore(st);
                    };
                    c.AccessibleName=title;
                    Position(body,c,413-width,y+(c is Switch?13:11),width,c is Switch?22:28);row++;
                };
                Action<string,bool,Action<bool>> toggle=(title,v,set)=>{
                    var sw=new Switch(this){Checked=v,on=C(0x418669,0x277359),off=C(0x61676a,0x86928e)};
                    add(title,sw,40);readback.Add(()=>{if(sw.Checked!=v)set(sw.Checked);});
                };
                Action<string,int,int,int,Action<int>> number=(title,v,min,max,set)=>{
                    var n=new StepField(this,v,min,max);
                    add(title,n,108);readback.Add(()=>{if(n.Number!=v)set(n.Number);});
                };
                if(page==0){
                    var selector=new SoftPanel{BackColor=raised};
                    var choices=new List<Button>();
                    Action choose=()=>{
                        for(int i=0;i<choices.Count;i++){
                            var b=choices[i];b.BackColor=(View)b.Tag==copy.模式?lift:raised;b.ForeColor=(View)b.Tag==copy.模式?accent:sub;
                        }
                    };
                    foreach(View v in new[]{View.胶囊,View.迷你,View.极简,View.日常,View.详细}){
                        View pick=v;
                        var b=ActionButton(selector,L(v.ToString()),choices.Count*51,0,50,()=>{copy.模式=pick;choose();});b.Tag=v;
                        b.Height=U(28);b.Font=Face(U(12));

                        choices.Add(b);
                    }
                    add(L("显示模式"),selector,255);choose();
                    number(L("界面及字体缩放（100–150%）"),copy.界面缩放,100,150,v=>copy.界面缩放=v);
                    number(L("前三名轮播间隔（秒）"),copy.轮播秒数,1,100000,v=>copy.轮播秒数=v);
                    number(L("不透明度（%）"),copy.不透明度百分比,30,100,v=>copy.不透明度百分比=v);
                    toggle(L("使用浅色主题"),copy.浅色,v=>copy.浅色=v);
                    toggle(L("窗口置顶"),copy.置顶,v=>copy.置顶=v);
                    toggle(L("靠近屏幕边缘时收起"),copy.靠边收起,v=>copy.靠边收起=v);

                }else if(page==1){
                    toggle(L("弹出异常提醒"),copy.弹出提醒,v=>copy.弹出提醒=v);
                    number(L("内存占用达到（%）"),copy.内存百分比,1,100,v=>copy.内存百分比=v);
                    number(L("内存持续时间（秒）"),copy.内存持续秒,1,100000,v=>copy.内存持续秒=v);
                    number(L("CPU 占用达到（%）"),copy.CPU百分比,1,100,v=>copy.CPU百分比=v);
                    number(L("CPU 持续时间（秒）"),copy.CPU持续秒,1,100000,v=>copy.CPU持续秒=v);
                    number(L("系统盘剩余不足（GiB）"),copy.系统盘剩余GiB,1,100000,v=>copy.系统盘剩余GiB=v);
                    number(L("同类提醒间隔（分钟）"),copy.冷却分钟,1,100000,v=>copy.冷却分钟=v);
                }else if(page==2){
                    toggle(L("全屏时隐藏"),copy.全屏时隐藏,v=>copy.全屏时隐藏=v);
                    toggle(L("登录 Windows 后启动"),copy.开机启动,v=>copy.开机启动=v);
                    number(L("半小时内存增长（MiB）"),copy.半小时增长MiB,1,100000,v=>copy.半小时增长MiB=v);
                    number(L("网络延迟达到（毫秒）"),copy.延迟毫秒,1,100000,v=>copy.延迟毫秒=v);
                    var target=new TextBox{Text=copy.测速主机,BackColor=lift,ForeColor=fg,BorderStyle=BorderStyle.FixedSingle};
                    add(L("延迟测试地址"),target,185);readback.Add(()=>copy.测速主机=target.Text.Trim());
                    body.Paint+=(s,e)=>{
                        var st=e.Graphics.Save();Prepare(e.Graphics,scale);
                        T(e.Graphics,L("留空时测试默认网关，也可以填写主机名或 IP。"),17,269,400,12,sub);
                        e.Graphics.Restore(st);
                    };
                }else{
                    toggle(L("在主任务栏显示"),copy.任务栏显示,v=>copy.任务栏显示=v);
                    body.Paint+=(s,e)=>{
                        var g=e.Graphics;var state=g.Save();Prepare(g,scale);
                        Line(g,border,16,48,416,48);
                        T(g,L("横向任务栏"),20,80,130,14,fg,true);
                        T(g,L("左右排列"),20,104,140,12,sub);
                        T(g,L("纵向任务栏"),20,164,130,14,fg,true);
                        T(g,L("上下排列"),20,188,140,12,sub);
                        var one=g.Save();g.TranslateTransform(214,75);DrawBar(g,new Size(191,33),false,1);g.Restore(one);
                        var two=g.Save();g.TranslateTransform(281,124);DrawBar(g,new Size(48,96),true,1);g.Restore(two);
                        Line(g,border,16,239,416,239);
                        T(g,L("随任务栏方向自动切换，悬停查看内存排行。"),18,262,399,12,sub);
                        T(g,L("空间不足时仅显示托盘图标，空位恢复后自动返回。"),18,290,400,12,sub);
                        T(g,L("关闭后恢复桌面小窗和原来的位置。"),18,317,398,12,sub);
                        g.Restore(state);
                    };
                }
            }
            Tabs(f,new[]{L("外观"),L("提醒"),L("监控"),L("任务栏")},100,i=>{for(int j=0;j<4;j++)bodies[j].Visible=j==i;});
            QuietButton(f,L("取消"),254,492,92,()=>f.Close());
            ActionButton(f,L("保存设置"),356,492,98,()=>{
                try{
                    // Keep changes made via the live widget while settings was open.
                    View selectedMode=copy.模式;
                    copy=json.Deserialize<Options>(json.Serialize(opt));
                    if(selectedMode!=originalMode)copy.模式=selectedMode;
                    foreach(var fn in readback)fn();
                    if(!test&&copy.开机启动!=opt.开机启动)using(var key=Registry.CurrentUser.CreateSubKey(reg)){
                        if(copy.开机启动)key.SetValue("MemoryTrayPlus","\""+Application.ExecutablePath+"\"");
                        else key.DeleteValue("MemoryTrayPlus",false);
                    }
                    if(copy.浅色!=opt.浅色)copy.跟随系统=false;
                    bool wasDocked=Docked,desired=copy.任务栏显示;
                    View requested=copy.模式;
                    if(!wasDocked&&!desired)copy.模式=opt.模式;
                    opt=copy;
                    if(wasDocked!=desired){opt.任务栏显示=wasDocked;SwitchDock(desired);}
                    else if(desired){LayoutPanel();Save();panel.Invalidate();}
                    else ChangeMode(requested);
                    f.Close();
                }catch(Exception ex){MessageBox.Show(f,ex.Message);}
            },true);
            await OpenSheet(f,"settings");
        }
    }
    // Leave keyboard and UI Automation to the ListBox. The thumb follows TopIndex,
    // including after live updates, paging and changes in the result count.
    sealed class SheetList:ListBox {
        readonly MemoryTray app;
        readonly ScrollThumb scroll;
        int hovered=-1,wheelDelta;
        public bool HighlightSelection=true;
        public Control Thumb{get{return scroll;}}
        public SheetList(MemoryTray app,Control host,int row){
            this.app=app;
            DrawMode=DrawMode.OwnerDrawFixed;IntegralHeight=false;BorderStyle=BorderStyle.None;
            // Keep native input and accessibility, but present the whole viewport at once.
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                     ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
            ItemHeight=app.U(row);BackColor=host.BackColor;ForeColor=app.fg;
            scroll=new ScrollThumb(this,app);
            int gutter=app.U(13);
            Bounds=new Rectangle(0,0,host.Width-gutter,host.Height);
            scroll.Bounds=new Rectangle(Right,0,gutter,host.Height);
            host.Controls.Add(this);host.Controls.Add(scroll);
        }
        protected override CreateParams CreateParams{
            get{var cp=base.CreateParams;cp.Style&=~0x00200000;return cp;} // WS_VSCROLL
        }
        protected override void OnDrawItem(DrawItemEventArgs e){
            // Native focus/selection notifications can draw directly to the window
            // between paints. Queue the affected row for the buffered pass instead.
            if(e.Index>=0&&e.Bounds.IntersectsWith(ClientRectangle))Invalidate(e.Bounds);
        }
        protected override void OnPaint(PaintEventArgs e){
            using(var brush=new SolidBrush(BackColor))e.Graphics.FillRectangle(brush,e.ClipRectangle);
            int top=Math.Max(0,TopIndex),height=ItemHeight,selected=SelectedIndex;
            int first=top+Math.Max(0,e.ClipRectangle.Top)/height;
            int end=Math.Min(Items.Count,top+(e.ClipRectangle.Bottom+height-1)/height);
            for(int i=first;i<end;i++){
                var bounds=new Rectangle(0,(i-top)*height,ClientSize.Width,height);
                var flags=i==selected?DrawItemState.Selected:DrawItemState.None;
                if(i==selected&&Focused)flags|=DrawItemState.Focus;
                var saved=e.Graphics.Save();
                e.Graphics.SetClip(bounds,CombineMode.Intersect);
                PaintRow(new DrawItemEventArgs(e.Graphics,Font,bounds,i,flags,ForeColor,BackColor));
                e.Graphics.Restore(saved);
            }
        }
        void PaintRow(DrawItemEventArgs e){
            bool selected=HighlightSelection&&(e.State&DrawItemState.Selected)!=0;
            var state=e.Graphics.Save();
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            if(selected||hovered==e.Index){
                int pad=app.U(2);
                Box(e.Graphics,selected?app.lift:app.hoverFill,0,e.Bounds.Y+pad,Width,ItemHeight-2*pad,app.U(8));
            }
            e.Graphics.Restore(state);
            base.OnDrawItem(e);
            if((e.State&DrawItemState.Focus)!=0&&ShowFocusCues){
                var g=e.Graphics;state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
                int inset=app.U(2);
                using(var p=new Pen(app.accent,Math.Max(1,app.scale)))
                using(var r=PathRound(1,e.Bounds.Y+inset,Width-2,ItemHeight-2*inset,app.U(8)))g.DrawPath(p,r);
                g.Restore(state);
            }
        }
        void HoverRow(int index){
            if(index==hovered)return;
            int prior=hovered;hovered=index;
            if(prior>=0&&prior<Items.Count)Invalidate(GetItemRectangle(prior));
            if(index>=0&&index<Items.Count)Invalidate(GetItemRectangle(index));
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);HoverRow(IndexFromPoint(e.Location));}
        protected override void OnMouseLeave(EventArgs e){HoverRow(-1);base.OnMouseLeave(e);}
        // Without WS_VSCROLL the native control ignores wheel messages. Preserve the
        // Windows lines/page preference and accumulate partial high-resolution wheel steps.
        public void ScrollTo(int index){
            int page=Math.Max(1,ClientSize.Height/ItemHeight);
            int target=Math.Max(0,Math.Min(Items.Count-page,index));
            if(target==TopIndex)return;
            // LB_SETTOPINDEX normally shifts old pixels on screen before redrawing.
            // Batch it with the thumb and hover change, even during a fast drag.
            BeginUpdate();
            try{TopIndex=target;}
            finally{EndUpdate();}
        }
        void Wheel(int delta){
            int page=Math.Max(1,ClientSize.Height/ItemHeight);
            int lines=SystemInformation.MouseWheelScrollLines;
            if(lines<0||lines>page)lines=page;
            wheelDelta+=delta*lines;
            int move=wheelDelta/120;
            wheelDelta%=120;
            if(move!=0&&Items.Count>page)ScrollTo(TopIndex-move);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x020a){Wheel((short)(m.WParam.ToInt64()>>16));m.Result=IntPtr.Zero;return;}
            base.WndProc(ref m);
            if(scroll==null||!IsHandleCreated||scroll.IsDisposed)return;
            switch(m.Msg){
                case 0x000f: case 0x0115: case 0x0100: case 0x0197: // paint, scroll, key, LB_SETTOPINDEX
                    if(scroll.Sync()&&hovered>=0)HoverRow(IndexFromPoint(PointToClient(Cursor.Position)));
                    break;
            }
        }
        sealed class ScrollThumb:Control {
            readonly SheetList list;
            readonly MemoryTray app;
            int top=-1,count=-1,grab=-1;
            bool over;
            int Page{get{return Math.Max(1,Height/list.ItemHeight);}}
            int Limit{get{return Math.Max(0,count-Page);}}
            int Pad{get{return app.U(4);}}
            int Track{get{return Height-2*Pad;}}
            int Length{get{return Math.Min(Track,Math.Max(app.U(26),Track*Page/Math.Max(1,count)));}}
            int Travel{get{return Math.Max(1,Track-Length);}}
            int Offset{get{return Pad+(int)Math.Round(Travel*(double)top/Math.Max(1,Limit));}}
            public ScrollThumb(SheetList list,MemoryTray app){
                this.list=list;this.app=app;TabStop=false;
                SetStyle(ControlStyles.Selectable,false);DoubleBuffered=true;
                BackColor=list.BackColor;AccessibleRole=AccessibleRole.ScrollBar;AccessibleName=L("垂直滚动");
            }
            public bool Sync(){
                int n=list.Items.Count,t=Math.Max(0,list.TopIndex);
                if(n==count&&t==top)return false;
                count=n;top=t;Invalidate();return true;
            }
            protected override void OnPaint(PaintEventArgs e){
                if(Limit<=0)return;
                float w=app.U((over||Capture)?6:4);
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                Color ink=Capture?app.sub:Mix(BackColor,app.sub,over ? .9f : .68f);
                Box(e.Graphics,ink,(Width-w)/2,Offset,w,Length,w/2);
            }
            protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnMouseDown(MouseEventArgs e){
                base.OnMouseDown(e);
                if(Limit==0||e.Button!=MouseButtons.Left)return;
                list.Focus();
                if(e.Y<Offset)list.ScrollTo(top-Page);
                else if(e.Y>=Offset+Length)list.ScrollTo(top+Page);
                else{grab=e.Y-Offset;Capture=true;}
                Invalidate();
            }
            protected override void OnMouseMove(MouseEventArgs e){
                base.OnMouseMove(e);
                if(Capture&&grab>=0&&Limit>0){
                    int next=(int)Math.Round((e.Y-grab-Pad)*(double)Limit/Travel);
                    list.ScrollTo(next);
                }
            }
            protected override void OnMouseCaptureChanged(EventArgs e){
                if(!Capture)grab=-1;Invalidate();base.OnMouseCaptureChanged(e);
            }
            protected override void WndProc(ref Message m){
                if(m.Msg==0x020a&&list!=null&&list.IsHandleCreated){
                    list.Wheel((short)(m.WParam.ToInt64()>>16));m.Result=IntPtr.Zero;return;
                }
                base.WndProc(ref m);
            }
        }
    }
    SheetList Rows(Form f,int y,int width,int height,int row){
        // Whole rows avoid showing a few pixels of an extra item at fractional scales.
        var host=new SoftPanel{BackColor=surface};
        Position(f,host,22,y,width,height);
        host.Height=U(row)*(height/row);
        return new SheetList(this,host,row);
    }
    async Task Ranking(string previewName="ranking"){
        if(!BeginPage(previewName))return;
        using(var f=Sheet(L("内存排行"),"",604,510))
        using(var tips=new ToolTip{InitialDelay=550,AutoPopDelay=8500}){
            string status="";
            bool restarting=false,canElevate=!administrator&&HasAdminTokenAvailable();
            Action<string> reportStatus=text=>{status=text;f.Invalidate();};
            var clean=ActionButton(f,L("一键清理"),427,18,108,async ()=>await OpenCleanup(f),true);
            clean.Symbol=Mark.Sweep;
            tips.SetToolTip(clean,L("选择游戏，查看可以关闭的应用"));
            if(canElevate){
                var admin=QuietButton(f,L("以管理员运行"),285,18,132,()=>{
                    if(AskAdministrator(f)){restarting=true;f.Close();}
                    else reportStatus(L("当前为普通权限，监控仍在运行。"));
                },Mark.Shield);
                admin.Font=Face(U(12));
            }
            var list=Rows(f,104,560,336,48);
            list.AccessibleName=L("内存排行，按内存从高到低，回车查看详情");
            f.Paint+=(s,e)=>{
                var g=e.Graphics;
                if(!canElevate){
                    DrawMark(g,Mark.Shield,administrator?331:343,29,14,sub);
                    T(g,administrator?L("管理员模式"):L("标准账户"),346,36,65,12,sub,false,1);
                }
                T(g,status.Length==0?L("同名进程已合并   ·   每 3 秒更新"):status,24,59,status.Length==0?344:553,12,sub);
                T(g,L("应用"),64,86,159,12,sub);
                T(g,L("进程数"),231,86,58,12,sub,false,1);
                T(g,L("内存占用"),381,86,67,12,sub,false,1);
                DrawMark(g,Mark.Down,451,79,14,sub);
                T(g,"CPU",481,86,66,12,sub,false,1,true);
                Line(g,border,24,101,580,101,.8f);
                Line(g,border,24,444,580,444,.8f);
                Line(g,border,473,467,473,485,.8f);
            };
            list.DrawItem+=(s,e)=>{
                var g=e.Graphics;var st=g.Save();g.TranslateTransform(0,e.Bounds.Y);Prepare(g,scale);
                var app=list.Items[e.Index] as Group;
                if(app==null){T(g,L("正在读取应用占用…"),0,24,547,13,sub,false,2);g.Restore(st);return;}
                bool selected=(e.State&DrawItemState.Selected)!=0;
                T(g,(e.Index+1).ToString(),4,24,31,12,selected?accent:sub,false,2,true);
                AppIcon(g,app,42,14,20);
                T(g,app.name,73,24,144,14,fg,true,0,true);
                T(g,app.ids.Count.ToString(),221,24,46,13,sub,false,1,true);
                double max=Math.Max(1,((Group)list.Items[0]).bytes);
                Box(g,selected?Mix(lift,sub,.18f):border,294,22,66,4,2);
                Box(g,selected?accent:Mix(surface,accent,.77f),294,22,(float)(app.bytes/max*66),4,2);
                T(g,MB(app.bytes),365,24,77,13.5f,fg,true,1,true);
                T(g,P(app.cpu),457,24,68,13,sub,false,1,true);
                g.Restore(st);
            };
            bool initial=true;
            Action update=()=>{
                var old=list.SelectedItem as Group;int top=Math.Max(0,list.TopIndex);
                list.BeginUpdate();
                try{
                    list.Items.Clear();
                    foreach(var app in ranks)list.Items.Add(app);
                    if(ranks.Count==0)list.Items.Add(L("正在读取应用占用"));
                    if(old!=null)list.SelectedIndex=ranks.FindIndex(a=>a.name==old.name);
                    else if(initial&&ranks.Count>0)list.SelectedIndex=Math.Min(place,ranks.Count-1);
                    initial=false;
                    list.ScrollTo(top);
                }finally{list.EndUpdate();}
            };
            Action<Action<Group>> use=fn=>{
                var app=list.SelectedItem as Group;
                if(app==null){reportStatus(L("请先选择要操作的应用。"));return;}
                try{fn(app);}catch(Exception ex){MessageBox.Show(f,ex.Message);}
            };
            Action details=()=>use(a=>ShowDetails(f,L("进程详情"),a+"\nCPU  "+P(a.cpu)+"\nPID  "+String.Join(", ",a.ids)));
            list.DoubleClick+=(s,e)=>details();
            list.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;details();}};
            string hovered=null;
            list.MouseMove+=(s,e)=>{
                int index=list.IndexFromPoint(e.Location);
                var app=index<0?null:list.Items[index] as Group;
                string name=app==null?"":app.name;
                if(hovered==name)return;
                hovered=name;
                string hint="";
                if(name.Length>0){
                    using(var font=Face(14*scale,true,true))
                    using(var g=list.CreateGraphics()){
                        if(g.MeasureString(name,font,4096,StringFormat.GenericTypographic).Width>=U(144))
                            hint=name;
                    }
                }
                tips.SetToolTip(list,hint);
            };
            f.ActiveControl=list;
            QuietButton(f,L("进程详情"),15,458,102,details,Mark.Info).ForeColor=fg;
            var folder=QuietButton(f,L("文件位置"),120,458,102,()=>use(a=>{
                using(var proc=Process.GetProcessById(a.ids[0]))if(proc.ProcessName==a.name)Launch("explorer.exe","/select,\""+proc.MainModule.FileName+"\"");
            }),Mark.Folder);
            folder.AccessibleName=L("打开文件位置");
            QuietButton(f,L("固定显示"),225,458,102,()=>use(a=>{SetPin(a.name);f.Close();}),Mark.Pin);
            QuietButton(f,L("任务管理器"),335,458,118,()=>Launch("taskmgr.exe"),Mark.Monitor);
            using(var t=new System.Windows.Forms.Timer{Interval=3000}){
                var closeApp=QuietButton(f,L("关闭应用"),487,458,102,async ()=>{
                    var app=list.SelectedItem as Group;
                    if(app==null){reportStatus(L("请先选择要操作的应用。"));return;}
                    t.Stop();
                    try{
                        TaskPlan plan=PlanTasks(app);
                        if(plan.Error!=null){reportStatus(plan.Error);return;}
                        if(!await ConfirmTasks(f,plan)||f.IsDisposed)return;
                        reportStatus(ApplyPlan(plan));
                        ReadRanks(clock.Elapsed.TotalSeconds);
                        rankDue=clock.Elapsed.TotalSeconds+2.8;
                        if(place>=ranks.Count)place=0;
                        update();
                    }catch(Exception ex){if(!f.IsDisposed)MessageBox.Show(f,ex.Message);}
                    finally{if(!f.IsDisposed)t.Start();}
                },Mark.Exit);
                closeApp.ForeColor=danger;closeApp.HoverInk=danger;
                closeApp.FlatAppearance.MouseOverBackColor=Mix(surface,danger,.11f);
                rankingOpen=true;
                try{
                    ReadRanks(clock.Elapsed.TotalSeconds);if(place>=ranks.Count)place=0;
                    rankDue=clock.Elapsed.TotalSeconds+2.8;
                    t.Tick+=(s,e)=>update();update();t.Start();await OpenSheet(f,previewName);
                    if(test&&previewName=="ranking")CheckList(f,list,update);
                }finally{rankingOpen=false;times.Clear();}
            }
            if(restarting)ExitThread();
        }
    }
    async Task History(){
        if(!BeginPage("history"))return;
        using(var f=Sheet(L("历史记录"),L("按时间倒序排列。双击一条记录可查看完整数据。"),622,514)){
            var list=Rows(f,139,578,352,87);
            string[] data=new string[0];
            list.DrawItem+=(s,e)=>{
                if(e.Index<0||e.Index>=data.Length)return;
                string item=data[e.Index];int cut=item.IndexOf("   ");
                var g=e.Graphics;var st=g.Save();g.TranslateTransform(0,e.Bounds.Y);Prepare(g,scale);
                T(g,cut>0?item.Substring(0,cut):L("本机记录"),16,18,530,12,accent);
                string info=cut>0?item.Substring(cut).Trim():item;
                int disk=info.IndexOf("磁盘 ");
                if(disk<0)disk=info.IndexOf("Disk ",StringComparison.Ordinal);
                int appStart=disk<0?-1:info.IndexOf("   ",disk+3);
                T(g,appStart>0?info.Substring(0,appStart):info,16,42,534,13,fg);
                if(appStart>0)T(g,info.Substring(appStart).Trim(),16,65,536,12,sub);
                g.Restore(st);
            };
            list.DoubleClick+=(s,e)=>{if(list.SelectedIndex>=0)ShowDetails(f,L("记录详情"),data[list.SelectedIndex]);};
            Tabs(f,new[]{L("每分钟采样"),L("异常快照")},117,i=>{
                string file=i==0?history:eventsFile;
                try{data=File.Exists(file)?File.ReadAllLines(file).Reverse().Take(1500).ToArray():new string[0];}
                catch(Exception ex){data=new[]{ex.Message};}
                if(data.Length==0)data=new[]{i==0?L("尚无采样记录"):L("暂无异常记录")};
                list.BeginUpdate();list.Items.Clear();list.Items.AddRange(data);list.EndUpdate();
            });
            await OpenSheet(f,"history");
        }
    }
    void CarouselPreview(){
        int saved=place;
        for(int i=0;i<Math.Min(3,ranks.Count);i++){
            place=i;
            using(var image=new Bitmap(U(W),U(H)))using(var g=Graphics.FromImage(image)){
                PaintWidget(g,scale);
                image.Save(Path.Combine(Application.StartupPath,"rank-"+(i+1)+".png"));
            }
        }
        place=saved;
    }
    void MenuPreview(ToolStripDropDown strip,ToolStripItem selected,string name){
        double old=strip.Opacity;
        strip.Opacity=0;
        try{
            strip.Show(new Point(lastArea.Left+40,lastArea.Top+40));
            selected.Select();strip.PerformLayout();strip.Refresh();
            using(var bmp=new Bitmap(strip.Width,strip.Height)){
                strip.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));
                bmp.Save(Path.Combine(Application.StartupPath,name+".png"));
            }
            Trace(name+" selection "+selected.Text+" at "+selected.Bounds+" in "+strip.Size);
        }finally{strip.Close();strip.Opacity=old;}
    }
    void CheckCompact(){
        View old=opt.模式;int left=opt.X,top=opt.Y;
        foreach(View mode in new[]{View.胶囊,View.迷你,View.极简,View.日常,View.详细}){
            ChangeMode(mode);
            if(!lastArea.Contains(panel.Bounds)||panel.Width>U(208)||panel.Height>U(130))throw new Exception("Invalid monitor bounds");
            if((mode==View.详细||mode==View.日常||mode==View.极简)&&
                (Hit(new Point(U(W-36),U(12)))!=1||Hit(new Point(U(W-13),U(12)))!=2))throw new Exception("Header buttons");
            if(mode==View.详细&&Hit(new Point(U(194),U(78)))!=4)throw new Exception("Detail page button");
            Trace(mode+" "+panel.Width+"x"+panel.Height);
            for(int pg=0;pg<(mode==View.详细?2:1);pg++){
                extraPage=pg>0;
                using(var bmp=new Bitmap(panel.Width,panel.Height))using(var g=Graphics.FromImage(bmp)){
                    using(var clip=PathRound(0,0,panel.Width,panel.Height,U(CornerRadius)))g.SetClip(clip);
                    PaintWidget(g,scale);
                    bmp.Save(Path.Combine(Application.StartupPath,"screen-"+mode+(pg==0?"":"-2")+".png"));
                }
            }
        }
        extraPage=false;opt.模式=old;opt.X=left;opt.Y=top;LayoutPanel();
        var historyItem=menu.Items.Cast<ToolStripItem>().First(i=>i.Text==L("历史记录与异常"));
        MenuPreview(menu,historyItem,"menu");
        var modes=menu.Items.OfType<ToolStripMenuItem>().First(i=>i.Text==L("显示模式"));
        MenuPreview(modes.DropDown,modes.DropDownItems[2],"submenu");
        int zoom=opt.界面缩放;
        Corner corner=opt.常驻位置;
        foreach(int pct in new[]{100,150}){
            opt.界面缩放=pct;
            UpdateScale();
            opt.常驻位置=Corner.自由放置;
            opt.X=lastArea.Left;opt.Y=lastArea.Bottom-U(H);LayoutPanel();
            foreach(View v in Enum.GetValues(typeof(View))){
                ChangeMode(v);
                if(!lastArea.Contains(panel.Bounds)||panel.Left!=lastArea.Left||panel.Bottom!=lastArea.Bottom)
                    throw new Exception("Mode change moved the anchored edge");
            }
            MenuPreview(menu,historyItem,"menu-"+pct);
            MenuPreview(modes.DropDown,modes.DropDownItems[2],"submenu-"+pct);
        }
        opt.界面缩放=zoom;opt.常驻位置=corner;opt.X=left;opt.Y=top;opt.模式=old;UpdateScale();LayoutPanel();
    }
    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern IntPtr ListTestInput(IntPtr window,uint message,IntPtr w,IntPtr l);
    void CheckList(Form f,SheetList list,Action update){
        if(list.Items.Count<=14)return;
        f.Show();
        list.TopIndex=0;
        int lines=SystemInformation.MouseWheelScrollLines;
        int step=lines<0?7:Math.Min(7,lines);
        for(int i=0;i<4;i++)ListTestInput(list.Handle,0x020a,new IntPtr(-30<<16),IntPtr.Zero);
        if(list.TopIndex!=step)throw new Exception("List wheel "+list.TopIndex+" expected "+step);
        Control thumb=list.Thumb;
        ListTestInput(thumb.Handle,0x020a,new IntPtr(120<<16),IntPtr.Zero);
        if(list.TopIndex!=0)throw new Exception("List reverse wheel");
        Action<uint,int> drag=(msg,y)=>ListTestInput(thumb.Handle,msg,new IntPtr(msg==0x0202?0:1),new IntPtr((y<<16)+thumb.Width/2));
        drag(0x0201,U(10));drag(0x0200,thumb.Height);drag(0x0202,thumb.Height);
        if(list.TopIndex!=list.Items.Count-7)throw new Exception("List drag failed "+list.TopIndex);
        drag(0x0201,U(10));drag(0x0202,U(10));
        if(list.TopIndex!=list.Items.Count-14)throw new Exception("List page failed "+list.TopIndex);
        list.TopIndex=7;list.SelectedIndex=10;
        var selected=list.SelectedItem;
        update();
        if(list.TopIndex!=7||list.SelectedItem!=selected)throw new Exception("List refresh lost position");
        ListTestInput(list.Handle,0x0100,new IntPtr((int)Keys.End),IntPtr.Zero);
        if(list.SelectedIndex!=list.Items.Count-1||list.TopIndex!=list.Items.Count-7)throw new Exception("List End");
        PreviewSheet(f,"ranking-end");
        ListTestInput(list.Handle,0x0100,new IntPtr((int)Keys.Home),IntPtr.Zero);
        if(list.SelectedIndex!=0||list.TopIndex!=0)throw new Exception("List Home");
        Trace("Wheel, fractional deltas, drag, track paging, refresh, Home and End verified");
    }
    void Preview(){
        TestBars();SaveFly();CarouselPreview();CheckCompact();CheckMotion();
        Trace("Scale "+scale+" / size "+panel.Width+"x"+panel.Height);
        using(var native=new Bitmap(panel.Width,panel.Height))using(var g=Graphics.FromImage(native)){
            using(var clip=PathRound(0,0,native.Width,native.Height,U(CornerRadius)))g.SetClip(clip);
            PaintWidget(g,scale);
            native.Save(Path.Combine(Application.StartupPath,"native.png"));
        }
        foreach(View v in Enum.GetValues(typeof(View))){
            opt.模式=v;
            foreach(bool light in new[]{false,true}){
                opt.浅色=light;
                using(var bmp=new Bitmap(W*2,H*2))using(var g=Graphics.FromImage(bmp)){
                    using(var clip=PathRound(0,0,W*2,H*2,CornerRadius*2))g.SetClip(clip);
                    PaintWidget(g,2);
                    bmp.Save(Path.Combine(Application.StartupPath,v+(light?"-light":"")+".png"));
                }
            }
        }
        opt.浅色=false;
        opt.模式=View.胶囊;
        if(!minuteTest){
            Ranking().GetAwaiter().GetResult();Settings().GetAwaiter().GetResult();History().GetAwaiter().GetResult();
            OpenRises().GetAwaiter().GetResult();OpenCleanup().GetAwaiter().GetResult();
            // Render both permission labels in preview mode only. No elevation is requested.
            bool admin=administrator;int zoom=opt.界面缩放;
            try{
                administrator=true;
                Ranking("ranking-admin").GetAwaiter().GetResult();
                opt.浅色=true;Ranking("ranking-light").GetAwaiter().GetResult();
                opt.浅色=false;
                foreach(int value in new[]{100,150}){
                    opt.界面缩放=value;UpdateScale();Ranking("ranking-"+value).GetAwaiter().GetResult();
                }
            }finally{administrator=admin;opt.界面缩放=zoom;UpdateScale();}
        }
    }
}
