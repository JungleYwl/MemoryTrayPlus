using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using UIA=System.Windows.Automation;

partial class MemoryTray {
    // Reserve only a visibly empty run between controls on the primary taskbar.
    // Explorer keeps ownership of its windows and lays them out independently.
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls,string caption);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr wnd);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr wnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr wnd,IntPtr after,int left,int top,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr wnd,uint flags);

    sealed class BarSpace {
        public IntPtr Shell;
        public Rectangle Strip,Slot;
        public float Dpi;
        public bool Tall {get{return Strip.Height>Strip.Width;}}
    }
    static Rectangle ShellRect(IntPtr handle){
        RECT r;
        if(handle==IntPtr.Zero||!IsWindowVisible(handle)||!GetWindowRect(handle,out r))return Rectangle.Empty;
        var b=Rectangle.FromLTRB(r.x,r.y,r.right,r.bottom);
        var full=Screen.FromRectangle(b).Bounds;
        var visible=Rectangle.Intersect(full,b);
        if(b.Width<=0||b.Height<=0||visible.Height<12||visible.Width<12||
           visible.Width<b.Width*.93||visible.Height<b.Height*.93)return Rectangle.Empty;
        return visible;
    }
    static Rectangle ChooseSlot(Rectangle strip,List<Rectangle> occupied,float z){
        bool tall=strip.Height>strip.Width;
        int thickness=tall?strip.Width:strip.Height;
        int first=tall?strip.Top:strip.Left,limit=tall?strip.Bottom:strip.Right;
        int pad=Math.Max(3,(int)Math.Round(z*4));
        int cursor=first+pad,from=cursor,room=0;
        int minLength=(int)Math.Ceiling((tall?32:45)*z);
        if(thickness<(tall?28:18)*z||occupied.Count==0)return Rectangle.Empty;
        var spans=occupied.Select(r=>Rectangle.Intersect(r,strip)).Where(r=>r.Width>0&&r.Height>0)
            .OrderBy(r=>tall?r.Top:r.Left).ToList();
        if(spans.Count==0)return Rectangle.Empty;
        foreach(var r in spans){
            int lo=(tall?r.Top:r.Left)-pad,hi=(tall?r.Bottom:r.Right)+pad;
            if(lo-cursor>room){from=cursor;room=lo-cursor;}
            cursor=Math.Max(cursor,hi);
        }
        if(limit-pad-cursor>room){room=limit-pad-cursor;from=cursor;}
        if(room<minLength)return Rectangle.Empty;
        int desired=(int)Math.Round(z*(tall?110:191));
        int length=Math.Min(room,desired);
        int breadth=Math.Min(thickness-2*Math.Max(1,(int)(2*z)),(int)Math.Round(z*(tall?56:33)));
        int offset=(thickness-breadth)/2;
        // Keep horizontal content close to the notification area, with vertical
        // content centered in the available gap on the side rail.
        int pos=from+(tall?(room-length)/2:room-length);
        return tall?new Rectangle(strip.Left+offset,pos,breadth,length):new Rectangle(pos,strip.Top+offset,length,breadth);
    }
    static BarSpace InspectBar(IntPtr handle,Rectangle strip){
        var result=new BarSpace{Shell=handle,Strip=strip,Dpi=1};
        if(strip.IsEmpty)return result;
        try{result.Dpi=Math.Max(.8f,GetDpiForWindow(handle)/96f);}catch(EntryPointNotFoundException){}
        try{
            var occupied=new List<Rectangle>();
            bool buttons=false,notification=false;
            var bar=UIA.AutomationElement.FromHandle(handle);
            {
                var cache=new UIA.CacheRequest();
                cache.Add(UIA.AutomationElement.ControlTypeProperty);
                cache.Add(UIA.AutomationElement.BoundingRectangleProperty);
                cache.Add(UIA.AutomationElement.ClassNameProperty);
                cache.AutomationElementMode=UIA.AutomationElementMode.None;
                using(cache.Activate()){
                    var controls=bar.FindAll(UIA.TreeScope.Descendants,UIA.Condition.TrueCondition);
                    foreach(UIA.AutomationElement el in controls){
                        var info=el.Cached;
                        var type=info.ControlType;
                        var cls=info.ClassName??"";
                        bool tray=cls=="TrayNotifyWnd"||cls.StartsWith("SystemTray.");
                        bool button=type==UIA.ControlType.Button||type==UIA.ControlType.MenuItem||
                            type==UIA.ControlType.ListItem||type==UIA.ControlType.Edit||
                            type==UIA.ControlType.TabItem||type==UIA.ControlType.CheckBox||
                            type==UIA.ControlType.Hyperlink||type==UIA.ControlType.ComboBox||
                            type==UIA.ControlType.Image||type==UIA.ControlType.SplitButton;
                        if(!tray&&!button)continue;
                        var b=info.BoundingRectangle;
                        if(b.IsEmpty||b.Width<=0||b.Height<=0)continue;
                        var r=Rectangle.FromLTRB((int)Math.Floor(b.Left),(int)Math.Floor(b.Top),(int)Math.Ceiling(b.Right),(int)Math.Ceiling(b.Bottom));
                        if(!strip.IntersectsWith(r))continue;
                        if(tray)notification=true;
                        if(!tray&&button)buttons=true;
                        occupied.Add(r);
                    }
                }
            }
            if(buttons&&notification)result.Slot=ChooseSlot(strip,occupied,result.Dpi);
        }catch(Exception){result.Slot=Rectangle.Empty;}
        return result;
    }
    BarSpace dock;
    bool Docked {get{return opt.任务栏显示;}}
    volatile bool dockBusy;
    double scanAt,lastScan=-100;
    int scanVersion;
    string dockStatus="等待识别";
    ToolStripMenuItem dockSwitch;
    void ClearDock(){
        scanVersion++;scanAt=0;lastScan=-100;dock=null;dockStatus="等待识别";
        CloseFly();panel.Hide();
    }
    void SwitchDock(bool value){
        if(value==Docked&&!hidden)return;
        FinishResize();panelTouch.Clear();CancelPointer();
        ClearDock();
        opt.任务栏显示=value;hidden=opt.仅托盘=false;
        UpdateScale();LayoutPanel();Save();
        if(!test)Visibility();
    }
    void AddDock(){
        dockSwitch=new ToolStripMenuItem("在任务栏显示");
        dockSwitch.Click+=(s,e)=>SwitchDock(!Docked);
        menu.Items.Insert(1,dockSwitch);
        menu.Opening+=(s,e)=>{
            dockSwitch.Checked=Docked;
            dockSwitch.Text=Docked?L("在任务栏显示  ·  ")+(hidden?L("仅托盘"):L(dockStatus)):L("在任务栏显示");
        };
    }
    void PrepareDock(){
        folded=false;panel.BackColor=surface;
        IntPtr created=panel.Handle;
        panel.Opacity=1;panel.TopMost=true;
        RestartRotation();scanAt=0;
    }
    void PositionDock(BarSpace found){
        if(!Docked||hidden||ending)return;
        dock=found;
        if(found==null||found.Slot.IsEmpty){
            dockStatus=found==null||found.Strip.IsEmpty?"任务栏已隐藏":"空间不足，暂用托盘";
            panel.Hide();return;
        }
        dockStatus=found.Tall?"竖排":"横排";
        var r=found.Slot;
        if(panel.Bounds!=r||!panel.Visible){
            CloseFly();
            panel.Bounds=r;
            float radius=Math.Min(Math.Min(r.Width,r.Height)/2f,10*found.Dpi);
            using(var shape=PathRound(0,0,r.Width,r.Height,radius)){
                var old=panel.Region;panel.Region=new Region(shape);if(old!=null)old.Dispose();
            }
            panel.Invalidate();
            if(!panel.Visible)panel.Show();
        }
        if(!fly.Visible&&!menu.Visible&&!opt.鼠标穿透){
            var pt=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
            if(GetAncestor(WindowFromPoint(pt),2)==found.Shell)
                SetWindowPos(panel.Handle,new IntPtr(-1),0,0,0,0,0x0013);
        }
    }
    void SyncDock(){
        IntPtr shell=FindWindow("Shell_TrayWnd",null);
        Rectangle bounds=ShellRect(shell);
        if(hidden||bounds.IsEmpty||(opt.全屏时隐藏&&Full())){
            if(panel.Visible)panel.Hide();
            dockStatus=hidden?"仅托盘":"已隐藏";dock=null;scanAt=0;return;
        }
        if(dock!=null&&(shell!=dock.Shell||bounds!=dock.Strip)){
            panel.Hide();dock=null;scanAt=0;
        }
        if(Now-lastScan>5&&panel.Visible)panel.Hide();
        if(dockBusy||Now<scanAt)return;
        scanAt=Now+1.85;dockBusy=true;
        int version=scanVersion;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            BarSpace result=InspectBar(shell,bounds);
            try{
                if(ending)return;
                panel.BeginInvoke((Action)(()=>{
                    dockBusy=false;
                    if(ending||!Docked||hidden||scanVersion!=version)return;
                    if(shell!=FindWindow("Shell_TrayWnd",null)||ShellRect(shell)!=bounds||
                        (opt.全屏时隐藏&&Full())){panel.Hide();scanAt=0;return;}
                    lastScan=Now;
                    PositionDock(result);
                }));
            }catch(InvalidOperationException){dockBusy=false;}
        });
    }
    static Rectangle SideFly(Rectangle anchor,Rectangle area,int w,int h,int margin){
        int left=anchor.Left<area.Left+area.Width/2?anchor.Right+margin:anchor.Left-w-margin;
        int top=anchor.Top+(anchor.Height-h)/2;
        return new Rectangle(Math.Max(area.Left,Math.Min(area.Right-w,left)),
            Math.Max(area.Top,Math.Min(area.Bottom-h,top)),w,h);
    }
    bool SideBridge(Point pos){
        if(!Docked||dock==null||!dock.Tall)return false;
        Rectangle a=panel.Bounds,b=fly.Bounds;
        int start=a.Left<b.Left?a.Right:b.Right;
        int end=a.Left<b.Left?b.Left:a.Left;
        return pos.X>=start&&pos.X<=end&&pos.Y>=Math.Max(a.Top,b.Top)&&pos.Y<Math.Min(a.Bottom,b.Bottom);
    }

    void DrawBar(Graphics g,Size dimensions,bool tall,float dpi){
        float z=Math.Max(.75f,Math.Min(dpi,tall?dimensions.Width/34f:dimensions.Height/23f));
        Prepare(g,z);
        float w=dimensions.Width/z,h=dimensions.Height/z;
        float x=w*.5f,y=h*.5f;
        var heat=CurrentHeat();
        int pct=valid?(int)Percent(current):-1;
        var hue=lowMemory||pagePressure?danger:MeterColor(pct);
        var app=FocusGroup();
        string name=app==null?(IsPinned?L("未运行"):"—"):TitleOf(app);
        string size=app==null?"":ShortSize(app.bytes);
        string tag=FocusTag(app);
        double phase=rotation.Active?rotation.Value:1;
        if(phase<.5){name=Redact?L("应用"):priorName;size=priorSize;tag=priorBadge;}
        int alpha=phase<1?60+(int)(195*Math.Abs(phase*2-1)):255;
        var tint=Color.FromArgb(alpha,fg);
        var muted=Color.FromArgb(alpha,sub);
        float r=Math.Min(10,Math.Min(w,h)/2);

        using(var shape=PathRound(.45f,.45f,w-.9f,h-.9f,r))
        using(var fill=new LinearGradientBrush(new RectangleF(0,0,w,h),raised,surface,62f))
        using(var pen=new Pen(frame,.85f)){
            g.FillPath(fill,shape);g.DrawPath(pen,shape);
        }
        if(Docked&&dock!=null&&dimensions==panel.ClientSize)
            Feedback(g,panelTouch[3],2,2,w-4,h-4,r);
        bool tagged=tag.Length>0;
        if(tall){
            float sizeNum=Math.Min(15,(w-3)/(pct==100?2.8f:2.25f));
            if(h<51){
                T(g,P(pct),0,y,w,sizeNum,hue,true,2,true);
                return;
            }
            float top=h>=87?20:h>=66?16:14;
            float radius=Math.Min(17,w/2-2.2f);
            if(h>=87){
                using(var pen=new Pen(border,2.3f))g.DrawEllipse(pen,x-radius,top-radius,2*radius,2*radius);
                if(pct>0)using(var pen=new Pen(hue,2.3f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                    g.DrawArc(pen,x-radius,top-radius,2*radius,2*radius,-90,pct*3.6f);
                sizeNum=Math.Min(sizeNum,(2*radius-4)/(pct==100?2.65f:2.05f));
            }
            T(g,P(pct),0,top,w,sizeNum,h>=87?fg:hue,true,2,true);
            float baseY=h>=87?40:top+9;
            if(h>=100){
                Line(g,border,6,43,w-6,43);
                if(tagged)T(g,tag,1,54,w-2,10.6f,Color.FromArgb(alpha,accent),true,2);
                T(g,name,2,tagged?71:60,w-4,10.8f,tint,true,2);
                T(g,size,1,tagged?86:81,w-2,10.3f,muted,true,2,true);
                if(heat.Source!=null){
                    string deg=(heat.Source.Label=="硬盘"?L("盘 "):heat.Source.Label=="GPU"?"GPU ":heat.Source.Label=="系统热区"?L("热区 "):"CPU ")+heat.Source.Value.ToString("0")+"°";
                    T(g,deg,1,101,w-2,10.5f,heat.Delta>0?amber:sub,true,2,true);
                }
            }else{
                float span=h-baseY;
                if(span>36){
                    if(tagged)T(g,tag,1,baseY+span*.16f,w-2,10.2f,accent,true,2);
                    T(g,name,2,baseY+span*(tagged?.49f:.30f),w-4,10.2f,tint,true,2);
                    T(g,size,1,baseY+span*.8f,w-2,10.3f,muted,true,2,true);
                }else{
                    T(g,tagged?tag:name,1,baseY+span*.21f,w-2,10,tagged?accent:tint,true,2);
                    T(g,size,1,baseY+span*.68f,w-2,10,muted,true,2,true);
                }
            }
        }else{
            if(w<75){T(g,P(pct),0,y,w,14,hue,true,2,true);return;}
            float cx=14,rad=Math.Min(7,h*.26f);
            using(var p=new Pen(border,2.5f))g.DrawEllipse(p,cx-rad,y-rad,rad*2,rad*2);
            if(pct>0)using(var p=new Pen(hue,2.5f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                g.DrawArc(p,cx-rad,y-rad,rad*2,rad*2,-90,3.6f*pct);
            T(g,P(pct),27,y-.3f,39,14,fg,true,0,true);
            if(w<93)return;
            Line(g,border,65,y-7,65,y+7);
            if(tagged)T(g,tag,68,y,24,10.4f,Color.FromArgb(alpha,accent),true,2);
            if(!tagged)T(g,name,73,y,w-73-(w>=132?46:5),11.3f,tint,true);
            else if(w>138)T(g,name,96,y,w-139,11.3f,tint,true);
            else if(w>112&&w<132)T(g,name,94,y,w-99,10.6f,tint,true);
            if(w>=132)T(g,size,w-44,y,37,11,muted,true,1,true);
        }
    }
    void BarPreview(string file,Size dim,bool vertical,float dpi){
        using(var bmp=new Bitmap(dim.Width,dim.Height))
        using(var g=Graphics.FromImage(bmp)){
            using(var clip=PathRound(0,0,dim.Width,dim.Height,10*dpi))g.SetClip(clip);
            DrawBar(g,dim,vertical,dpi);
            bmp.Save(System.IO.Path.Combine(Application.StartupPath,file+".png"));
        }
    }
    void TestBars(){
        var previous=json.Serialize(opt);
        var oldPos=new Point(opt.X,opt.Y);
        foreach(bool tall in new[]{true,false})foreach(int end in new[]{0,1}){
            Rectangle bar=tall?new Rectangle(end*1860,0,60,1080):new Rectangle(0,end*1020,1920,60);
            var used=tall?new List<Rectangle>{new Rectangle(bar.X,0,60,574),new Rectangle(bar.X,735,60,345)}:
                new List<Rectangle>{new Rectangle(0,bar.Y,1300,60),new Rectangle(1650,bar.Y,270,60)};
            Rectangle free=ChooseSlot(bar,used,1.25f);
            if(free.IsEmpty||!bar.Contains(free)||used.Any(item=>item.IntersectsWith(free)))throw new Exception("bar slot");
            opt.任务栏显示=true;dock=new BarSpace{Strip=bar,Slot=free,Dpi=1.25f};
            Rectangle work=tall?new Rectangle(end==0?60:0,0,1860,1080):new Rectangle(0,end==0?60:0,1920,1020);
            var popup=FlyArea(free,work);
            if(!work.Contains(popup)||popup.IntersectsWith(free))throw new Exception("fly direction");
            used.Add(bar);
            if(!ChooseSlot(bar,used,1.25f).IsEmpty)throw new Exception("crowded");
            if(end==0)BarPreview(tall?"vertical":"horizontal",free.Size,tall,1.25f);
        }
        var slim=new Rectangle(0,0,60,1080);
        var gap=ChooseSlot(slim,new List<Rectangle>{new Rectangle(0,0,60,600),new Rectangle(0,658,60,422)},1.25f);
        if(gap.IsEmpty||gap.Height>=58)throw new Exception("compact");
        opt=json.Deserialize<Options>(previous);dock=null;
        SwitchDock(true);SwitchDock(false);
        if(panel.Location!=oldPos||Docked)throw new Exception("desktop restore");
        Trace("Four edges, shrink, popup direction, no-space fallback and desktop position OK");
        Trace("Bar test begin");
        IntPtr shell=FindWindow("Shell_TrayWnd",null);
        var bounds=ShellRect(shell);
        var actual=InspectBar(shell,bounds);
        Trace("Detected "+bounds+" free "+actual.Slot+" dpi "+actual.Dpi);
        if(!actual.Slot.IsEmpty){
            BarPreview("detected",actual.Slot.Size,actual.Tall,actual.Dpi);
            opt.任务栏显示=true;PrepareDock();PositionDock(actual);panel.Refresh();
            var p=panel.Bounds;
            var center=new Point(p.Left+p.Width/2,p.Top+p.Height/2);
            Trace("Live dock "+panel.Visible+" "+p+" on top "+(GetAncestor(WindowFromPoint(center),2)==panel.Handle));
            SwitchDock(false);
        }
    }
}
