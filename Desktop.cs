using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Linq;

partial class MemoryTray {
    bool sensorProvider;
    IntPtr diskQuery,diskCounter;
    bool diskTried;
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]
    static extern uint PdhOpenQuery(string data,IntPtr context,out IntPtr handle);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)]
    static extern uint PdhAddEnglishCounter(IntPtr q,string path,IntPtr data,out IntPtr counter);
    [DllImport("pdh.dll")]static extern uint PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll")]static extern uint PdhCloseQuery(IntPtr q);
    [StructLayout(LayoutKind.Explicit)]
    struct Value { [FieldOffset(0)] public uint status; [FieldOffset(8)] public double number; }
    [DllImport("pdh.dll")]static extern uint PdhGetFormattedCounterValue(IntPtr counter,uint format,IntPtr type,out Value v);
    double DiskActivity(){
        try{
            if(!diskTried){
                diskTried=true;
                if(PdhOpenQuery(null,IntPtr.Zero,out diskQuery)!=0)return -1;
                if(PdhAddEnglishCounter(diskQuery,@"\PhysicalDisk(_Total)\% Idle Time",IntPtr.Zero,out diskCounter)!=0)return -1;
            }
            Value value;
            if(diskCounter!=IntPtr.Zero&&PdhCollectQueryData(diskQuery)==0&&
               PdhGetFormattedCounterValue(diskCounter,0x200,IntPtr.Zero,out value)==0&&value.status<2)
                return Math.Max(0,Math.Min(100,100-value.number));
        }catch{}
        return -1;
    }
    Rectangle lastArea;
    string lastPaint;
    void RefreshVisible(){
        if(!panel.Visible||folded)return;
        if(InPill||opt.模式==View.迷你||opt.模式==View.极简){
            var heat=CurrentHeat();
            string key=previous+"|"+Carousel()+"|"+heat.Summary+"|"+(int)Math.Min(60,heat.Coverage);
            if(lastPaint==key)return;
            lastPaint=key;
        }
        panel.Invalidate();
    }
    void SetTrayOnly(bool trayOnly){
        hidden=opt.仅托盘=trayOnly;
        if(hidden)panel.Hide();
        else{
            rankDue=extraAt=networkDue=0;LayoutPanel();
            if(Docked)Visibility();else if(!opt.全屏时隐藏||!Full())panel.Show();
        }
        Save();
    }
    void ApplyCorner(Rectangle area,Size size){
        if(opt.常驻位置==Corner.自由放置)return;
        bool right=opt.常驻位置==Corner.右下角||opt.常驻位置==Corner.右上角;
        bool lower=opt.常驻位置==Corner.右下角||opt.常驻位置==Corner.左下角;
        int margin=opt.靠边收起&&!opt.鼠标穿透?0:U(8);
        opt.X=right?area.Right-size.Width-margin:area.Left+margin;
        opt.Y=lower?area.Bottom-size.Height-U(8):area.Top+U(8);
    }
    void SetAnchor(Corner c){
        if(Docked)SwitchDock(false);
        opt.常驻位置=c;opt.锁定位置=c!=Corner.自由放置;
        if(c!=Corner.自由放置){
            var screen=Screen.FromPoint(Cursor.Position);
            opt.X=screen.WorkingArea.Left;opt.Y=screen.WorkingArea.Top;
        }
        SetTrayOnly(false);
    }
    void AddDesktopMenu(){
        var trayOnly=new ToolStripMenuItem("仅托盘显示");
        trayOnly.Click+=(s,e)=>SetTrayOnly(!hidden);
        menu.Items.Add(trayOnly);
        var modes=new ToolStripMenuItem("显示模式");
        foreach(View v in new[]{View.胶囊,View.迷你,View.极简,View.日常,View.详细}){
            var item=new ToolStripMenuItem(v.ToString()){Tag=v};
            item.Click+=(s,e)=>{ChangeMode(v);if(hidden)SetTrayOnly(false);};
            modes.DropDownItems.Add(item);
        }
        menu.Items.Add(modes);
        var anchor=new ToolStripMenuItem("常驻位置");
        foreach(Corner c in Enum.GetValues(typeof(Corner))){
            var item=new ToolStripMenuItem(c.ToString()){Tag=c};
            item.Click+=(s,e)=>SetAnchor(c);
            anchor.DropDownItems.Add(item);
        }
        anchor.DropDownItems.Add(new ToolStripSeparator());
        var pin=new ToolStripMenuItem("锁定位置");
        pin.Click+=(s,e)=>{opt.锁定位置=!opt.锁定位置;Save();};
        anchor.DropDownItems.Add(pin);
        menu.Items.Add(anchor);
        var quiet=new ToolStripMenuItem("静默运行");
        quiet.Click+=(s,e)=>{opt.弹出提醒=!opt.弹出提醒;Save();};
        menu.Items.Add(quiet);
        var pass=new ToolStripMenuItem("鼠标穿透（托盘取消）");
        pass.Click+=(s,e)=>{opt.鼠标穿透=!opt.鼠标穿透;panel.Pass(opt.鼠标穿透);LayoutPanel();Save();};
        menu.Items.Add(pass);
        menu.Items.Add(new ToolStripSeparator());
        menu.Opening+=(s,e)=>{
            anchor.Enabled=!Docked;
            modes.Text=Docked?L("返回桌面并选择模式"):L("显示模式");
            trayOnly.Checked=hidden;pin.Checked=opt.锁定位置;pass.Checked=opt.鼠标穿透;quiet.Checked=!opt.弹出提醒;
            foreach(ToolStripItem item in modes.DropDownItems)
                ((ToolStripMenuItem)item).Checked=(View)item.Tag==opt.模式;
            foreach(ToolStripItem item in anchor.DropDownItems)
                if(item.Tag is Corner)((ToolStripMenuItem)item).Checked=(Corner)item.Tag==opt.常驻位置;
        };
        panel.Pass(opt.鼠标穿透);
    }
    // The meter and foreground use device-scaled paths, so the same compact layout
    // works with fractional display scaling without resizing a cached bitmap.
    Color ice{get{return blue;}}
    Color amber{get{return C(0xe9bd84,0x965411);}}
    Color MeterColor(double value){return value>=90?danger:value>=80?amber:accent;}
    void Dial(Graphics g,float x,float y,float radius,double percent){
        Color end=MeterColor(percent);
        Color start=percent>=90?amber:percent>=80?C(0xffdc97,0xd9851b):ice;
        var bounds=new RectangleF(x-radius,y-radius,radius*2,radius*2);
        const float angle=129, sweep=282;
        using(var track=new Pen(border,2.55f){StartCap=LineCap.Round,EndCap=LineCap.Round})
            g.DrawArc(track,bounds,angle,sweep);
        if(percent>0){
            using(var brush=new LinearGradientBrush(bounds,start,end,12f))
            using(var p=new Pen(brush,2.65f){StartCap=LineCap.Round,EndCap=LineCap.Round})
                g.DrawArc(p,bounds,angle,sweep*(float)Math.Min(100,percent)/100);
        }
        string digits=percent<0?"—":((int)percent).ToString();
        float size=digits.Length==3?13.4f:16.4f;
        float width;
        using(var font=Face(size,true,true))width=g.MeasureString(digits,font,80,StringFormat.GenericTypographic).Width;
        float left=x-(width+9)*.5f;
        T(g,digits,left,y-1.5f,width+1.5f,size,fg,true,0,true);
        if(percent>=0)T(g,"%",left+width+.4f,y+.4f,10,9.8f,sub,true,0,true);
        T(g,"RAM",x-17,y+11.7f,34,8.1f,sub,true,2,true);
    }
    void TemperatureMark(Graphics g,float x,float y,Color tone){
        using(var p=new Pen(tone,1.15f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
            g.DrawArc(p,x-1.8f,y-5.6f,3.6f,3.6f,180,180);
            g.DrawLine(p,x-1.8f,y-3.8f,x-1.8f,y+.5f);
            g.DrawLine(p,x+1.8f,y-3.8f,x+1.8f,y+.5f);
            g.DrawArc(p,x-3.1f,y-.12f,6.2f,6.2f,-54,288);
            g.DrawLine(p,x,y-1.8f,x,y+2.9f);
        }
        Box(g,tone,x-1.2f,y+1.8f,2.4f,2.4f,1.2f);
    }
    void Mini(Graphics g){
        var b=new RectangleF(0,0,W,H);
        using(var edge=PathRound(.5f,.5f,W-1,H-1,12))
        using(var fill=new LinearGradientBrush(b,raised,surface,40f))
        using(var stroke=new LinearGradientBrush(b,frame,border,75f))
        using(var pen=new Pen(stroke,.8f)){
            g.FillPath(fill,edge);g.DrawPath(pen,edge);
        }
        Dial(g,24,24,18,valid?Percent(current):-1);
        Feedback(g,panelTouch[3],47,4,127,21,7);
        var row=FocusGroup();
        string tag=FocusTag(row);
        float nameX=tag.Length==0?49:72;
        if(tag.Length>0){
            Box(g,lift,48,8,21,14,4.6f);
            T(g,tag,48,14.6f,21,9.6f,accent,true,2,true);
        }
        string app=row==null?"—":TitleOf(row);
        string amount=row==null?"":MB(row.bytes);
        if(amount.EndsWith(" MiB"))amount=(row.bytes/1048576.0).ToString("0")+" MiB";
        float reserved;
        using(var font=Face(11.5f,true,true))reserved=(float)Math.Ceiling(g.MeasureString(amount,font,120,StringFormat.GenericTypographic).Width)+1;
        float available=171-reserved-4-nameX;
        float nameSize=12.3f;
        using(var font=Face(nameSize,true,true))
            if(g.MeasureString(app,font,400,StringFormat.GenericTypographic).Width>available)nameSize=11.4f;
        T(g,app,nameX,14.4f,available,nameSize,fg,true,0,true);
        if(row!=null)T(g,amount,171-reserved,14.5f,reserved,11.5f,fg,true,1,true);
        var heat=CurrentHeat();
        TemperatureMark(g,58,34.5f,sub);
        if(heat.Source==null){
            T(g,latest.When==0?L("正在读取温度"):L("暂无温度读数"),72,34.7f,99,11,sub);
            return;
        }
        var source=heat.Source;
        string name=source.Label=="CPU 核心峰值"?"CPU":source.Label=="系统热区"?L("热区"):L(source.Label);
        T(g,name+" "+source.Degrees,72,34.7f,60,11.2f,sub);
        var delta=heat.Delta;
        string change=delta.HasValue?(delta==0?L("持平"):delta.Value.ToString("+0.#;-0.#")+"°"):L("采样中");
        Color c=delta>0?amber:delta<0?green:sub;
        if(delta.HasValue&&delta!=0)
            T(g,change,131,34.7f,40,11.8f,c,true,1,true);
        else if(delta.HasValue)
            T(g,L("持平"),133,34.7f,38,10.8f,sub,false,1);
        else{
            T(g,L("采样中"),131,34.0f,40,10,sub,false,1);
            float t=(float)Math.Max(0,Math.Min(1,heat.Coverage/60));
            Box(g,border,141,41,30,1.25f,.6f);
            Box(g,green,141,41,30*t,1.25f,.6f);
        }
    }
    void CheckDesktop(){
        var before=json.Serialize(opt);
        foreach(Corner c in Enum.GetValues(typeof(Corner))){
            if(c==Corner.自由放置)continue;
            opt.常驻位置=c;LayoutPanel();
            if(!lastArea.Contains(panel.Bounds))throw new Exception("corner outside work area");
        }
        SetTrayOnly(true);
        if(panel.Visible||!opt.仅托盘)throw new Exception("tray visibility");
        opt=json.Deserialize<Options>(before);hidden=opt.仅托盘;
        LayoutPanel();Trace("Corners, tray mode and saved options OK");
    }
}
