using System;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

partial class MemoryTray {
    bool InPill {get{return Docked||opt.模式==View.胶囊;}}
    bool Redact {get{return opt.隐私;}}
    bool Hovering, dodging, pointing, themeLight, lowMemory, pagePressure, ending;
    bool Frozen {get{return opt.暂停||Hovering||menu.Visible||fly.Visible;}}
    double hoverStarted, lastInside, alertStart=-100, checkThemeAt, nextSample, lastSeries, idleUntil;
    double Now {get{return clock.Elapsed.TotalSeconds;}}
    Point stillPoint;
    readonly Widget fly=new Widget();
    readonly Timer pointerTimer=new Timer{Interval=80};
    readonly Timer rotate=new Timer();
    string held="", priorName="", priorSize="", priorBadge="";
    bool IsPinned {get{return !String.IsNullOrEmpty(opt.固定应用);}}
    string TitleOf(Group app){return Redact?L("应用"):app.name;}
    string FocusName(){
        if(previewApp!=null&&ranks.Any(a=>a.name==previewApp))return previewApp;
        if(IsPinned)return opt.固定应用;
        if(opt.暂停&&!String.IsNullOrEmpty(opt.停留应用))return opt.停留应用;
        if(Frozen&&held.Length>0&&ranks.Any(a=>a.name==held))return held;
        return ranks.Count>place?ranks[place].name:"";
    }
    Group FocusGroup(){
        string name=FocusName();
        return ranks.FirstOrDefault(g=>g.name==name);
    }
    string FocusTag(Group item){
        if(IsPinned)return "";
        if(opt.暂停)return L("暂停");
        return item==null?"—":"#"+(ranks.IndexOf(item)+1);
    }
    string FocusText(){
        var app=FocusGroup();
        if(app==null)return IsPinned?L("应用未运行"):L("正在采样");
        string tag=FocusTag(app);
        return (tag.Length==0?"":tag+" ")+TitleOf(app)+" "+MB(app.bytes);
    }
    void Freeze(bool on){
        if(on&&!Hovering)held=FocusName();
        Hovering=on;
        if(on){rotation.Snap(1);panel.Invalidate();}
        else if(!opt.暂停)held="";
    }
    void SetPin(string name){
        opt.固定应用=name;opt.停留应用="";opt.暂停=false;held="";
        rotation.Snap(1);RestartRotation();Save();Redraw();
    }
    void Pause(){
        if(IsPinned){SetPin("");return;}
        string app=FocusName();
        opt.暂停=!opt.暂停;
        opt.停留应用=opt.暂停?app:"";
        held=app;rotation.Snap(1);RestartRotation();Save();Redraw();
    }
    void RestartRotation(){
        rotate.Stop();
        rotate.Interval=Math.Max(1,Math.Min(100000,opt.轮播秒数))*1000;
        if(!IsPinned&&!opt.暂停)rotate.Start();
    }
    void MoveNext(){
        if(Frozen||IsPinned||ranks.Count<2||(!test&&(!panel.Visible||folded)))return;
        Group old=FocusGroup();
        if(old!=null){
            priorBadge=FocusTag(old);
            priorName=TitleOf(old);priorSize=ShortSize(old.bytes);
        }
        place=(place+1)%Math.Min(3,ranks.Count);
        if(InPill&&panel.Visible&&!folded&&old!=null&&Animate&&!resize.Active){
            rotation.Snap(0);rotation.To(1,215);
        }
        RefreshVisible();
        SetTip();
    }
    void Redraw(){
        lastPaint=null;
        panel.Invalidate();if(fly.Visible)fly.Invalidate();
        SetTip();
    }
    void SetTip(){
        string msg=L("内存 ")+P(valid?Percent(current):-1)+"   CPU "+P(cpu)+"\n"+CurrentHeat().Summary+"\n"+FocusText();
        msg=msg.Substring(0,Math.Min(62,msg.Length));
        if(tray.Text!=msg)tray.Text=msg;
    }
    static string ShortSize(long bytes){
        return bytes>=1073741824?(bytes/1073741824.0).ToString(bytes>=10737418240L?"0.0":"0.00")+" G":(bytes/1048576.0).ToString("0")+" M";
    }
    static string Diff(long d){return (d>0?"+":d<0?"−":"")+ShortSize(Math.Abs(d));}
    class Rise{
        public Group App;
        public long Delta;
        public double Span;
    }
    class Baseline{
        public double Timestamp;
        public Dictionary<string,long> Work;
    }
    readonly Queue<Baseline> snapshots=new Queue<Baseline>();
    List<Rise> changes=new List<Rise>();
    long systemShift;
    readonly Queue<Tuple<double,long>> freeTrend=new Queue<Tuple<double,long>>();
    double trendSpan;
    void TakeHistory(double t){
        if(valid){
            long available=(long)current.available;
            if(freeTrend.Count>0&&t-freeTrend.Last().Item1>35)freeTrend.Clear();
            freeTrend.Enqueue(Tuple.Create(t,available));
            while(freeTrend.Count>1&&freeTrend.ElementAt(1).Item1<=t-60)freeTrend.Dequeue();
            systemShift=freeTrend.Peek().Item1<=t-60?freeTrend.Peek().Item2-available:0;
        }
        if(t-lastSeries>65)snapshots.Clear();
        if(t-lastSeries>=20||snapshots.Count==0){
            lastSeries=t;
            snapshots.Enqueue(new Baseline{Timestamp=t,Work=ranks.ToDictionary(g=>g.name,g=>g.bytes,StringComparer.OrdinalIgnoreCase)});
        }
        while(snapshots.Count>1&&snapshots.ElementAt(1).Timestamp<=t-600)snapshots.Dequeue();
        var start=snapshots.Peek();
        trendSpan=t-start.Timestamp;
        if(trendSpan<10){changes.Clear();return;}
        var now=new List<Rise>();
        foreach(var app in ranks){
            long old;
            if(!start.Work.TryGetValue(app.name,out old))continue;
            now.Add(new Rise{App=app,Delta=app.bytes-old,Span=trendSpan});
        }
        changes=now.OrderByDescending(g=>g.Delta).ToList();
    }
    string SpanText(){return trendSpan<60?((int)trendSpan)+L(" 秒"):Math.Min(10,(int)(trendSpan/60))+L(" 分钟");}
    string GrowthHint(){
        if(changes.Count==0)return L("正在建立应用占用基线");
        var up=changes.FirstOrDefault(g=>g.Delta>=1048576);
        if(up==null)return L("近 ")+SpanText()+L(" 没有明显增长");
        return L("近 ")+SpanText()+"   "+TitleOf(up.App)+"   "+Diff(up.Delta);
    }
    string Pressure(){
        if(!valid)return L("暂无数据");
        if(lowMemory)return L("可用内存紧张");
        if(pagePressure)return L("换页频繁");
        return Percent(current)>=opt.内存百分比?L("占用偏高"):L("内存平稳");
    }
    bool Urgent {get{return lowMemory||pagePressure||valid&&Percent(current)>=opt.内存百分比||cpu>=opt.CPU百分比||hw.busy>=95;}}
    int Cadence(){
        if(rankingOpen)return 1000;
        if(!test&&(!panel.Visible||folded||hidden))return Urgent?2000:5000;
        return Urgent||fly.Visible||rankingOpen?1000:2000;
    }
    IntPtr pagesQuery,pagesCounter;
    bool triedPages;
    int busyReadings;
    void ReadPressure(){
        lowMemory=valid&&current.available<Math.Max(536870912UL,current.total/20);
        double reads=-1;
        try{
            if(!triedPages){
                triedPages=true;
                if(PdhOpenQuery(null,IntPtr.Zero,out pagesQuery)==0)
                    PdhAddEnglishCounter(pagesQuery,@"\Memory\Pages Input/sec",IntPtr.Zero,out pagesCounter);
            }
            Value v;
            if(pagesCounter!=IntPtr.Zero&&PdhCollectQueryData(pagesQuery)==0&&
               PdhGetFormattedCounterValue(pagesCounter,0x200,IntPtr.Zero,out v)==0&&v.status<2)reads=v.number;
        }catch{}
        busyReadings=valid&&Percent(current)>=85&&reads>250?Math.Min(3,busyReadings+1):0;
        pagePressure=busyReadings>=3;
    }
    void Theme(){
        checkThemeAt=Now+12;
        if(!opt.跟随系统)return;
        bool light=opt.浅色;
        try{light=Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))!=0;}catch{}
        if(light!=themeLight){themeLight=light;Redraw();}
    }
    bool Light {get{return opt.跟随系统?themeLight:opt.浅色;}}
    // Layout and hit testing share the same logical coordinates at every DPI.
    const int flyW=286,flyH=194,flyRadius=14;
    const int listTop=57,rowHeight=32,footerTop=157,actionW=92;
    Rectangle FlyArea(Rectangle anchor,Rectangle desktop){
        int w=U(flyW),h=U(flyH),gap=U(5);
        if(Docked&&dock!=null&&dock.Tall)return SideFly(anchor,desktop,w,h,gap);
        int x=anchor.Left+anchor.Width/2-w/2;
        int y=anchor.Top-desktop.Top>=h+gap?anchor.Top-h-gap:anchor.Bottom+gap;
        return new Rectangle(Math.Max(desktop.Left,Math.Min(desktop.Right-w,x)),Math.Max(desktop.Top,Math.Min(desktop.Bottom-h,y)),w,h);
    }
    bool dismissed;
    void ToggleFly(){
        dismissed=fly.Visible&&previewFade.Goal!=0;
        if(dismissed)FlyAway();
        else if(fly.Visible)previewFade.To(1,90);
        else ShowFly();
    }
    void ShowFly(){
        if(test||hidden||!panel.Visible||folded||drag||menu.Visible||opt.鼠标穿透||dodging||fly.Visible||!InPill)return;
        rotation.Snap(1);rankDue=0;nextSample=0;
        fly.Bounds=FlyArea(panel.Bounds,Screen.FromControl(panel).WorkingArea);
        fly.BackColor=surface;fly.TopMost=Docked||opt.置顶;
        using(var shape=PathRound(0,0,fly.Width,fly.Height,U(flyRadius))){
            var old=fly.Region;fly.Region=new Region(shape);if(old!=null)old.Dispose();
        }
        FlyIn();fly.Invalidate();
        pointerTimer.Start();
    }
    void CloseFly(){
        if(fly.Visible)previewFade.Snap(0);
        alertStart=-100;
    }
    void CancelPointer(){
        CloseFly();pointerTimer.Stop();
        if(dodging){panel.Pass(opt.鼠标穿透);panel.Opacity=Docked?1:opt.不透明度百分比/100.0;dodging=false;}
        pointing=false;dismissed=false;Freeze(false);
    }
    bool Crossing(Point pos){
        if(!fly.Visible)return false;
        return SideBridge(pos)||Between(pos,panel.Bounds,fly.Bounds);
    }
    static bool Between(Point pos,Rectangle a,Rectangle b){
        int top=a.Bottom<=b.Top?a.Bottom:b.Bottom;
        int bottom=a.Bottom<=b.Top?b.Top:a.Top;
        return pos.X>=Math.Max(a.Left,b.Left)&&pos.X<Math.Min(a.Right,b.Right)&&pos.Y>=top&&pos.Y<=bottom;
    }
    void Track(){
        if(hidden||!panel.Visible||!InPill||opt.鼠标穿透){CancelPointer();return;}
        if(drag||menu.Visible||resize.Active)return;
        if(fly.Visible&&flyTouch.Hot==4&&!growthPreview&&Now-growthHoverAt>=.28){
            growthPreview=true;fly.Invalidate();
        }
        Point pos=Cursor.Position;
        bool inside=panel.Bounds.Contains(pos),overFly=fly.Visible&&fly.Bounds.Contains(pos);
        if(dodging){
            if(!inside)CancelPointer();
            return;
        }
        if(inside&&opt.自动避让&&((Control.MouseButtons&MouseButtons.Left)!=0||(Control.ModifierKeys&Keys.Control)!=0)){
            CloseFly();dodging=true;panel.Opacity=.15;panel.Pass(true);return;
        }
        // This preview never activates. A click away should also dismiss a
        // five-second alert, even while the pointer is crossing the small gap.
        if(fly.Visible&&!inside&&!overFly&&Control.MouseButtons!=MouseButtons.None){
            CancelPointer();return;
        }
        if(inside||overFly||Crossing(pos)){
            if(!dismissed&&fly.Visible&&previewFade.Goal==0)previewFade.To(1,90);
            lastInside=Now;
            if(!pointing){
                pointing=true;Freeze(true);hoverStarted=Now;stillPoint=pos;
            }
            if(Math.Abs(stillPoint.X-pos.X)+Math.Abs(stillPoint.Y-pos.Y)>U(5)){hoverStarted=Now;stillPoint=pos;}
            if(inside&&!dismissed&&!fly.Visible&&opt.悬停展开&&Now-hoverStarted>=.5&&Now>idleUntil)ShowFly();
        }else if(Now-lastInside>.16&&Now-alertStart>5)FlyAway();
    }

    void Capsule(Graphics g){
        using(var shape=PathRound(.45f,.45f,W-.9f,H-.9f,H/2f))
        using(var b=new LinearGradientBrush(new RectangleF(0,0,W,H),raised,surface,40f))
        using(var p=new Pen(frame,.85f)){
            g.FillPath(b,shape);g.DrawPath(p,shape);
        }
        double ram=valid?Percent(current):-1;
        Color tone=lowMemory||pagePressure?danger:MeterColor(ram);
        using(var pen=new Pen(border,2.5f))g.DrawEllipse(pen,9,8,14,14);
        if(ram>0)using(var p=new Pen(tone,2.5f){StartCap=LineCap.Round,EndCap=LineCap.Round})
            g.DrawArc(p,9,8,14,14,-90,(float)ram*3.6f);
        T(g,P(ram<0?-1:Math.Floor(ram)),27,14.7f,40,14.5f,fg,true,0,true);
        Line(g,border,65,8,65,22);
        Feedback(g,panelTouch[5],3,3,60,24,12);
        Feedback(g,panelTouch[3],67,3,W-70,24,12);
        Group app=FocusGroup();
        string who=app==null?(IsPinned?L("未运行"):L("读取中")):TitleOf(app);
        string amount=app==null?"":ShortSize(app.bytes);
        string badge=FocusTag(app);
        double phase=rotation.Active?rotation.Value:1;
        if(phase<.5){who=priorName;amount=priorSize;badge=priorBadge;}
        if(Redact)who=L("应用");
        int alpha=phase<1?60+(int)(195*Math.Abs(phase*2-1)):255;
        if(badge.Length>0)T(g,badge,68,15,23,badge.Length>2?9:10.7f,Color.FromArgb(alpha,accent),true,2);
        int nameX=badge.Length==0?73:93;
        T(g,who,nameX,14.9f,144-nameX,11.5f,Color.FromArgb(alpha,fg),true,0,true);
        T(g,amount,147,14.9f,38,11.3f,Color.FromArgb(alpha,sub),false,1,true);
    }
    int FlyHit(Point pt){
        if(pt.X<U(5)||pt.X>=U(flyW-5))return -1;
        if(pt.Y>=U(footerTop)&&pt.Y<U(flyH-3)){
            if(Redact)return 3;
            if(pt.X<U(5+actionW))return 3;
            return pt.X<U(5+2*actionW)?4:5;
        }
        if(!Redact&&pt.X>=U(8)&&pt.X<U(flyW-8)){
            for(int i=0;i<Math.Min(3,ranks.Count);i++)
                if(pt.Y>=U(listTop+i*rowHeight)&&pt.Y<U(listTop+(i+1)*rowHeight))return i;
        }
        return -1;
    }
    // Use the same grouped working set as the size column, relative to physical RAM.
    static string RamShare(long bytes,ulong total){
        if(total==0||bytes<0)return "—";
        double share=100.0*bytes/total;
        if(share>0&&share<.1)return "<"+.1.ToString("0.0")+"%";
        return share.ToString("0.0")+"%";
    }
    // Resolve local typefaces once. Keep the normal UI font as a fallback on other PCs.
    static string LocalFace(string family){
        using(var face=new Font(family,12,FontStyle.Regular,GraphicsUnit.Pixel))
            return String.Equals(face.Name,family,StringComparison.OrdinalIgnoreCase)?family:null;
    }
    // Font construction must run after EnableDpi, otherwise GDI assumes 96 DPI.
    static class CardFonts {
        public static readonly string Text,Medium,Numbers;
        static CardFonts(){
            Text=LocalFace("Noto Sans SC");
            Medium=LocalFace("Noto Sans SC Medium");
            Numbers=LocalFace("Bahnschrift");
        }
    }
    void CardText(Graphics g,string text,float x,float y,float w,float size,Color ink,bool medium=false,int align=0,bool numeric=false){
        T(g,text,x,y,w,size,ink,medium,align,numeric,numeric?CardFonts.Numbers:medium?CardFonts.Medium:CardFonts.Text);
    }
    double growthHoverAt;
    bool growthPreview;
    void FlyHover(int target){
        if(flyTouch.Hot==target)return;
        growthPreview=false;
        if(target==4)growthHoverAt=Now;
        flyTouch.Move(target);
        fly.Cursor=target<0?Cursors.Default:Cursors.Hand;
        fly.Invalidate();
    }
    void FlySummary(Graphics g){
        // Show changes on demand, without resizing the popup or shifting the rows.
        if(!Redact&&growthPreview&&flyTouch.Hot==4){
            bool ready=valid&&freeTrend.Count>1&&freeTrend.Last().Item1-freeTrend.Peek().Item1>=60;
            CardText(g,L("近 1 分钟内存变化"),15,20,151,12.5f,fg,true);
            CardText(g,ready?Diff(systemShift):L("采样中"),168,20,103,14,ready?fg:sub,true,1,ready);
            var up=changes.FirstOrDefault(r=>r.Delta>=1048576);
            if(up==null){
                CardText(g,changes.Count==0?L("正在采样"):L("近 ")+SpanText()+L(" 无明显增长"),15,41,256,11.5f,sub);
            }else{
                CardText(g,SpanText()+L(" 增长最多"),15,41,91,11.2f,sub);
                CardText(g,TitleOf(up.App),107,41,99,11.5f,fg,true,1);
                CardText(g,Diff(up.Delta),209,41,62,11.5f,sub,true,1,true);
            }
            return;
        }
        Color status=!valid?sub:lowMemory||pagePressure?danger:Percent(current)>=opt.内存百分比?amber:accent;
        string label=!valid?L("暂无数据"):lowMemory?L("内存紧张"):pagePressure?L("换页频繁"):Percent(current)>=opt.内存百分比?L("占用偏高"):L("平稳");
        CardText(g,L("可用内存"),15,20,55,12.2f,sub);
        CardText(g,valid?Size(current.available):"—",72,20,107,17.8f,fg,true,0,true);
        CardText(g,label,185,20,86,11.5f,status,true,1);
        Box(g,status,259-label.Length*(English?6f:11.5f),17,6,6,3);
        var t=CurrentHeat();
        CardText(g,"CPU  "+P(cpu),15,41,77,11.5f,sub,true,0,true);
        if(t.Source==null){
            CardText(g,L("暂无温度读数"),96,41,175,11.4f,sub,false,1);
            return;
        }
        string sensor=t.Source.Label=="CPU 核心峰值"?L("CPU 核心"):L(t.Source.Label);
        string temp=sensor+" "+t.Source.Degrees;
        string delta=!t.Delta.HasValue?"":t.Delta==0?L("持平"):t.Delta.Value.ToString("+0.#;-0.#")+"°C";
        string trend=delta==""?"":L("    近 1 分钟 ")+delta;
        CardText(g,temp+trend,77,41,194,11.4f,sub,false,1);
    }
    void FlyActionIcon(Graphics g,int i,float x,float y,Color ink){
        if(i==0){
            if(IsPinned){
                Line(g,ink,x-4,y-4,x+4,y-4,1.3f);
                Line(g,ink,x-3,y-4,x-3,y+1,1.3f);Line(g,ink,x+3,y-4,x+3,y+1,1.3f);
                Line(g,ink,x-5,y+1,x+5,y+1,1.3f);Line(g,ink,x,y+1,x,y+5,1.3f);
            }else if(opt.暂停){
                using(var brush=new SolidBrush(ink))g.FillPolygon(brush,new[]{new PointF(x-3,y-5),new PointF(x+5,y),new PointF(x-3,y+5)});
            }else{
                Line(g,ink,x-2.5f,y-4,x-2.5f,y+4,2);Line(g,ink,x+2.5f,y-4,x+2.5f,y+4,2);
            }
        }else if(i==1){
            Line(g,ink,x-6,y+4,x-2,y,1.4f);Line(g,ink,x-2,y,x+1,y+2,1.4f);
            Line(g,ink,x+1,y+2,x+6,y-4,1.4f);Line(g,ink,x+2,y-4,x+6,y-4,1.4f);Line(g,ink,x+6,y-4,x+6,y,1.4f);
        }else{
            for(int j=-1;j<=1;j++){
                Box(g,ink,x-6,y+4*j-1,2,2,1);
                Line(g,ink,x-1,y+4*j,x+6,y+4*j,1.3f);
            }
        }
    }
    void RenderFly(Graphics g){
        Prepare(g,scale);
        using(var path=PathRound(.5f,.5f,flyW-1,flyH-1,flyRadius))
        using(var fill=new SolidBrush(surface))
        using(var outline=new Pen(border,1)){
            g.FillPath(fill,path);g.DrawPath(outline,path);
        }
        FlySummary(g);
        Line(g,border,15,54,flyW-15,54,.8f);
        for(int j=0;j<Math.Min(ranks.Count,3);j++){
            Group a=ranks[j];int y=listTop+rowHeight*j+rowHeight/2;
            bool selected=!Redact&&a.name==(previewApp??opt.固定应用);
            if(selected)Box(g,lift,8,y-14,flyW-16,28,7);
            Feedback(g,flyTouch[j],8,y-14,flyW-16,28,7);
            if(!Redact)AppIcon(g,a,15,y-9,18);
            int left=Redact?15:41;
            CardText(g,Redact?L("应用 ")+(j+1):a.name,left,y,143-left,12.5f,fg,true);
            CardText(g,MB(a.bytes),144,y,75,12.2f,fg,true,1,true);
            CardText(g,RamShare(a.bytes,valid?current.total:0),223,y,48,11.9f,sub,false,1,true);
        }
        if(ranks.Count==0)CardText(g,L("正在读取应用占用…"),15,105,256,12,sub,false,2);
        Line(g,border,15,155,flyW-15,155,.8f);
        string pause=IsPinned?L("解除固定"):opt.暂停?L("继续轮播"):L("暂停轮播");
        for(int i=0;i<(Redact?1:3);i++){
            int x=5+i*actionW,w=Redact?flyW-10:actionW;
            int center=x+w/2;
            Color ink=Mix(sub,accent,Math.Min(1,flyTouch[i+3]*2.4f));
            Feedback(g,flyTouch[i+3],x+2,footerTop+2,w-4,30,7);
            FlyActionIcon(g,i,center-25,174,ink);
            CardText(g,i==0?pause:i==1?L("增长排行"):L("全部进程"),center-16,174,50,11.6f,ink,true,2);
        }
    }
    async Task OpenRises(){
        if(Redact||!BeginPage("growth"))return;
        using(var f=Sheet(L("内存变化"),L("同名进程合并，按内存增量排序。对比区间最长 10 分钟。"),484,464)){
            var rows=Rows(f,122,440,320,40);
            f.Paint+=(s,e)=>{
                T(e.Graphics,trendSpan<10?L("正在采样"):L("近 ")+SpanText(),35,100,155,12,accent,true);
                T(e.Graphics,L("当前占用"),215,100,98,12,sub,false,1);
                T(e.Graphics,L("增量"),330,100,89,12,sub,false,1);
                DrawMark(e.Graphics,Mark.Down,422,93,14,sub);
                Line(e.Graphics,border,24,119,460,119,.8f);
            };
            rows.DrawItem+=(s,e)=>{
                if(e.Index<0||e.Index>=rows.Items.Count)return;
                var g=e.Graphics;var state=g.Save();g.TranslateTransform(0,e.Bounds.Y);Prepare(g,scale);
                var item=rows.Items[e.Index] as Rise;
                if(item==null)T(g,L("采样满 10 秒后显示可对比的应用"),17,20,390,13,sub);
                else{
                    AppIcon(g,item.App,13,10,20);
                    T(g,item.App.name,41,20,159,13,fg,true,0,true);
                    T(g,MB(item.App.bytes),205,20,86,13,fg,true,1,true);
                    T(g,Diff(item.Delta),304,20,110,13,item.Delta>0?amber:item.Delta<0?green:sub,false,1,true);
                }
                g.Restore(state);
            };
            Action update=()=>{
                int top=Math.Max(0,rows.TopIndex);
                rows.BeginUpdate();
                try{
                    rows.Items.Clear();
                    if(changes.Count==0)rows.Items.Add("waiting");else rows.Items.AddRange(changes.ToArray());
                    rows.ScrollTo(top);
                }finally{rows.EndUpdate();}
                f.Invalidate(new Rectangle(0,U(86),f.Width,U(33)));
            };
            using(var t=new Timer{Interval=3000}){t.Tick+=(s,e)=>update();update();t.Start();await OpenSheet(f,"growth");}
        }
    }
    void AddActions(){
        var group=new ToolStripMenuItem("轮播与交互");
        var pause=new ToolStripMenuItem("暂停轮播");
        pause.Click+=(s,e)=>Pause();group.DropDownItems.Add(pause);
        var pin=new ToolStripMenuItem("固定当前应用");
        pin.Click+=(s,e)=>SetPin(IsPinned?"":FocusName());group.DropDownItems.Add(pin);
        var hoverItem=new ToolStripMenuItem("停留半秒展开");
        hoverItem.Click+=(s,e)=>{opt.悬停展开=!opt.悬停展开;Save();};
        group.DropDownItems.Add(hoverItem);
        var dodge=new ToolStripMenuItem("拖动或按 Ctrl 时避让");
        dodge.Click+=(s,e)=>{opt.自动避让=!opt.自动避让;Save();};group.DropDownItems.Add(dodge);
        var alert=new ToolStripMenuItem("异常时短暂展开");
        alert.Click+=(s,e)=>{opt.异常展开=!opt.异常展开;Save();};
        group.DropDownItems.Add(alert);
        var privacy=new ToolStripMenuItem("隐去应用名称");
        privacy.Click+=(s,e)=>{opt.隐私=!opt.隐私;if(Redact)ClosePages();rotation.Snap(1);Save();Redraw();};
        group.DropDownItems.Add(privacy);
        var system=new ToolStripMenuItem("跟随系统主题");
        system.Click+=(s,e)=>{opt.跟随系统=!opt.跟随系统;Theme();Save();Redraw();};
        group.DropDownItems.Add(system);
        AddMotionMenu(group);
        menu.Items.Add(group);
        var growthItem=new ToolStripMenuItem("增长排行");
        growthItem.Click+=async (s,e)=>await OpenRises();menu.Items.Add(growthItem);
        menu.Opening+=(s,e)=>{
            CloseFly();
            pause.Text=opt.暂停?L("继续轮播"):L("暂停轮播");pause.Enabled=!IsPinned;
            pin.Text=IsPinned?L("解除固定"):L("固定当前应用");pin.Enabled=IsPinned||FocusGroup()!=null;
            hoverItem.Checked=opt.悬停展开;dodge.Checked=opt.自动避让;alert.Checked=opt.异常展开;
            privacy.Checked=Redact;system.Checked=opt.跟随系统;
            foreach(ToolStripItem item in menu.Items)
                if(item.Text==L("内存排行")||item.Text==L("历史记录与异常")||item==growthItem)item.Enabled=!Redact;
        };
        menu.Closed+=(s,e)=>{idleUntil=Now+.55;Freeze(false);};
    }
    // Preview a row without changing the saved rotation or pin preference.
    string previewApp;
    void PreviewRow(int index){
        previewApp=ranks[index].name;
        if(!IsPinned&&!opt.暂停){place=index;held=previewApp;}
        rotation.Snap(1);Redraw();
    }
    void WireCapsule(){
        fly.VisibleChanged+=(s,e)=>{
            if(fly.Visible||previewApp==null||ending)return;
            previewApp=null;RestartRotation();Redraw();
        };
        fly.FormBorderStyle=FormBorderStyle.None;fly.ShowInTaskbar=false;
        fly.StartPosition=FormStartPosition.Manual;fly.Text=L("内存概览");
        fly.Paint+=(s,e)=>RenderFly(e.Graphics);
        fly.MouseEnter+=(s,e)=>{if(!dismissed&&fly.Visible&&previewFade.Goal==0)previewFade.To(1,90);};
        fly.MouseMove+=(s,e)=>FlyHover(FlyHit(e.Location));
        fly.MouseLeave+=(s,e)=>FlyHover(-1);
        string clickedName=null;
        fly.MouseDown+=(s,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            int i=FlyHit(e.Location);flyTouch.Press(i);
            clickedName=i>=0&&i<3?ranks[i].name:null;
        };
        fly.MouseCaptureChanged+=(s,e)=>{if(!fly.Capture)flyTouch.Release();};
        fly.MouseUp+=async (s,e)=>{
            if(e.Button!=MouseButtons.Left)return;
            int x=FlyHit(e.Location),down=flyTouch.Down;
            flyTouch.Release();
            if(x<0||x!=down)return;
            if(x<3&&!Redact&&ranks[x].name==clickedName){PreviewRow(x);return;}
            if(x==3){Pause();return;}
            if(Redact)return;
            if(x==4)await OpenRises();
            if(x==5)await Ranking();
        };
        panel.MouseEnter+=(s,e)=>{
            if(InPill&&!test&&!opt.鼠标穿透){pointerTimer.Start();Track();}
        };
        panel.VisibleChanged+=(s,e)=>{if(!panel.Visible&&!ending){FinishResize();panelTouch.Clear();CancelPointer();}};
        pointerTimer.Tick+=(s,e)=>Track();
        rotate.Tick+=(s,e)=>MoveNext();

        AddActions();
    }
    void Pulse(){
        Visibility();
        if(Now>=checkThemeAt)Theme();
        if(!drag&&InPill&&panel.Visible&&opt.自动避让&&!pointerTimer.Enabled&&(Control.MouseButtons&MouseButtons.Left)!=0&&panel.Bounds.Contains(Cursor.Position)){
            pointerTimer.Start();Track();
        }
        if(Now+.075<nextSample)return;
        Sample();Monitor();RefreshVisible();
        if(fly.Visible)fly.Invalidate();
        nextSample=Now+Cadence()/1000.0;
    }
    void ReportAlert(string key,string msg){
        if(test||!opt.弹出提醒||Full())return;
        if(Redact)msg=L("资源占用异常");
        if(opt.异常展开&&InPill&&panel.Visible&&!folded&&!opt.鼠标穿透&&!dodging&&(key=="ram"||key=="pressure")){
            ShowFly();if(fly.Visible){alertStart=Now;return;}
        }
        tray.ShowBalloonTip(5000,"MemoryTray",msg+"\n"+Snapshot(),ToolTipIcon.Warning);
    }
    void CheckFeatures(){
        if(!InPill||!lastArea.Contains(FlyArea(panel.Bounds,lastArea)))throw new Exception("panel clipping");
        var screen=new Rectangle(0,0,1366,768);
        foreach(int x in new[]{0,screen.Width-panel.Width})
            foreach(int y in new[]{0,screen.Height-panel.Height}){
                var anchor=new Rectangle(x,y,panel.Width,panel.Height);
                var card=FlyArea(anchor,screen);
                var gap=new Point(anchor.Left+20,y==0?anchor.Bottom+1:anchor.Top-1);
                if(!screen.Contains(card)||card.IntersectsWith(anchor)||!Between(gap,anchor,card))throw new Exception("hover bridge");
            }
        Trace("Four edges and pointer transfer zone checked");
        foreach(int pct in new[]{100,120,150}){
            float original=scale;
            scale=baseScale*pct/100f;
            for(int i=0;i<3;i++){
                if(FlyHit(new Point(U(51+i*actionW),U(174)))!=3+i)throw new Exception("Fly action target");
                if(ranks.Count>i&&FlyHit(new Point(U(60),U(listTop+i*rowHeight+16)))!=i)throw new Exception("Fly app target");
            }
            if(FlyHit(new Point(U(16),U(155)))!=-1||FlyHit(new Point(U(18),U(41)))!=-1)
                throw new Exception("Fly divider target");
            scale=original;
        }
        Trace("Fly rows and footer targets verified at 100, 120 and 150 percent");
        const ulong ram=16UL*1073741824;
        if(RamShare(1879048192L,ram)!=(10.9375).ToString("0.0")+"%"||
           RamShare(1,0)!="—"||RamShare(0,ram)!=0.0.ToString("0.0")+"%"||
           !RamShare(1048576,ram).StartsWith("<")||RamShare((long)ram,ram)!=100.0.ToString("0.0")+"%")
            throw new Exception("Physical memory share");
        Trace("RAM share, zero, missing sample, tiny share and full RAM verified");
        var real=ranks;var save=json.Serialize(opt);
        var aa=new Group{name="Sample A",bytes=2*1048576L};
        var bb=new Group{name="Sample B",bytes=1048576L};
        ranks=new List<Group>{aa,bb};
        place=0;
        SetPin(aa.name);MoveNext();if(FocusGroup()!=aa)throw new Exception("pin");
        if(FocusTag(aa)!=""||!FocusText().StartsWith(aa.name+" "))throw new Exception("pin label");
        SetPin("");if(FocusTag(aa)!="#1")throw new Exception("rank label");
        Pause();MoveNext();if(FocusGroup()!=aa)throw new Exception("pause");
        Pause();MoveNext();if(FocusGroup()!=bb)throw new Exception("resume");
        Freeze(true);MoveNext();if(FocusGroup()!=bb)throw new Exception("hover");Freeze(false);
        snapshots.Clear();TakeHistory(0);bb.bytes+=3145728L;TakeHistory(12);
        if(changes.First().App!=bb||changes.First().Delta!=3145728L)throw new Exception("growth");
        for(int i=20;i<=620;i+=20)TakeHistory(i);
        if(trendSpan!=600||changes.Any(c=>c.Delta!=0))throw new Exception("window");
        opt.隐私=true;if(FocusText().Contains("Sample")||Snapshot().Contains("Sample"))throw new Exception("redaction");
        opt=json.Deserialize<Options>(save);ranks=real;place=0;lastSeries=0;
        snapshots.Clear();freeTrend.Clear();changes.Clear();TakeHistory(Now);
        Trace("Pin, pause, hover, privacy and rolling growth verified");
        RestartRotation();
    }
    void SaveFly(string file="hover"){
        using(var img=new Bitmap(U(flyW),U(flyH)))using(var g=Graphics.FromImage(img)){
            RenderFly(g);img.Save(Path.Combine(Application.StartupPath,file+".png"));
        }
        if(file!="hover"||ranks.Count==0)return;
        var saved=json.Serialize(opt);
        try{
            flyTouch.Move(4);growthPreview=true;SaveFly("hover-growth");flyTouch.Clear();growthPreview=false;
            int initial=opt.界面缩放;
            foreach(int zoom in new[]{100,150}){
                opt.界面缩放=zoom;UpdateScale();SaveFly("hover-"+zoom);
            }
            opt.界面缩放=initial;UpdateScale();
            opt.固定应用=ranks[0].name;opt.浅色=true;
            SaveFly("hover-pinned");
            opt.隐私=true;
            SaveFly("hover-private");
        }finally{opt=json.Deserialize<Options>(saved);UpdateScale();}
    }
}
