using System.Linq;
using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using System.Web.Script.Serialization;
using System.ComponentModel;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Collections.Generic;
using System.IO;

partial class MemoryTray : ApplicationContext {
    [StructLayout(LayoutKind.Sequential)]
    struct Info {
        public uint length, load;
        public ulong total, available, page, freePage, virtualSize, freeVirtual, extended;
    }
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GlobalMemoryStatusEx(ref Info data);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);
    static Info Read(){
        Info data=new Info();
        data.length=(uint)Marshal.SizeOf(typeof(Info));
        if(!GlobalMemoryStatusEx(ref data) || data.total==0 || data.available>data.total)
            throw new InvalidOperationException(L("暂时无法读取内存"));
        return data;
    }
    static double Percent(Info data){return 100.0*(data.total-data.available)/data.total;}
    static string Size(ulong bytes){return (bytes/1073741824.0).ToString("0.00")+" GiB";}
    readonly NotifyIcon tray=new NotifyIcon();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly Widget panel=new Widget();
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly Queue<Tuple<DateTime,double>> samples=new Queue<Tuple<DateTime,double>>();
    readonly Color ink=Color.FromArgb(23,38,56);
    readonly Color muted=Color.FromArgb(80,103,126);
    int previous=-1;
    Info current;
    bool valid;
    static Color Tone(double p){
        return p>=90?Color.FromArgb(193,48,54):p>=80?Color.FromArgb(159,89,0):Color.FromArgb(0,116,107);
    }
    static Icon Badge(int value){
        using(Bitmap bmp=new Bitmap(64,64))
        using(Graphics g=Graphics.FromImage(bmp))
        using(Font font=new Font("Segoe UI",value==100?33:43,FontStyle.Bold,GraphicsUnit.Pixel))
        using(StringFormat fmt=new StringFormat()){
            g.Clear(value<0?Color.DimGray:Tone(value));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            fmt.Alignment=fmt.LineAlignment=StringAlignment.Center;
            g.DrawString(value<0?"?":value.ToString(),font,Brushes.White,new RectangleF(-4,-2,72,66),fmt);
            IntPtr h=bmp.GetHicon();
            try{using(Icon tmp=Icon.FromHandle(h)) return (Icon)tmp.Clone();}
            finally{DestroyIcon(h);}
        }
    }
    class Widget:Form {
        public Widget(){DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;}
        public Action<int> DpiChangedBySystem;
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
            base.WndProc(ref m);
            if(m.Msg==0x02E0&&DpiChangedBySystem!=null&&IsHandleCreated){
                int dpi=(int)(m.WParam.ToInt64()&65535);
                BeginInvoke((Action)(()=>DpiChangedBySystem(dpi)));
            }
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        public bool pass;
        protected override CreateParams CreateParams{
            get{var c=base.CreateParams;c.ExStyle|=0x80000|0x80|0x08000000;if(pass)c.ExStyle|=32;return c;}
        }
        public void Pass(bool p){pass=p;UpdateStyles();}
    }
    public enum View {极简,日常,详细,迷你,胶囊}
    public enum Corner {自由放置,左上角,右上角,左下角,右下角}
    public class Options{
        public string Language{get;set;}
        public View 模式{get;set;}
        public MotionChoice 交互动效{get;set;}
        public Corner 常驻位置{get;set;}
        public bool 锁定位置{get;set;}
        public bool 鼠标穿透{get;set;}
        public bool 任务栏显示{get;set;}
        public bool 仅托盘{get;set;}
        public bool 悬停展开{get;set;}
        public bool 自动避让{get;set;}
        public bool 异常展开{get;set;}
        public bool 暂停{get;set;}
        public bool 隐私{get;set;}
        public bool 跟随系统{get;set;}
        public string 固定应用{get;set;}
        public string 停留应用{get;set;}
        public int 布局版本{get;set;}
        public int 界面缩放{get;set;}
        public int 轮播秒数{get;set;}
        public int 不透明度百分比{get;set;}
        public bool 置顶{get;set;}
        public bool 浅色{get;set;}
        public bool 全屏时隐藏{get;set;}
        public bool 靠边收起{get;set;}
        public bool 开机启动{get;set;}
        public bool 弹出提醒{get;set;}
        public int 内存百分比{get;set;}
        public int 内存持续秒{get;set;}
        public int CPU百分比{get;set;}
        public int CPU持续秒{get;set;}
        public int 系统盘剩余GiB{get;set;}
        public int 半小时增长MiB{get;set;}
        public int 延迟毫秒{get;set;}
        [Description("留空时仅测试本机默认网关。也可指定主机名或 IP。")]
        public string 测速主机{get;set;}
        public int 冷却分钟{get;set;}
        [Browsable(false)]public int X{get;set;}
        [Browsable(false)]public int Y{get;set;}
        public Options(){Language="auto";悬停展开=true;自动避让=true;模式=View.胶囊;常驻位置=Corner.右下角;界面缩放=120;轮播秒数=3;不透明度百分比=95;置顶=true;全屏时隐藏=true;弹出提醒=false;
            内存百分比=90;内存持续秒=30;CPU百分比=95;CPU持续秒=60;系统盘剩余GiB=10;半小时增长MiB=2048;延迟毫秒=200;冷却分钟=10;X=int.MinValue;}
    }
    static readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MemoryTrayPlus");
    static readonly string config=Path.Combine(folder,"settings.json"),history=Path.Combine(folder,"history.txt"),eventsFile=Path.Combine(folder,"events.txt");
    JavaScriptSerializer json=new JavaScriptSerializer();
    Options opt=new Options();
    static bool test, minuteTest;
    static string report=Path.Combine(Path.GetTempPath(),"mtplus-test.txt");
    static void Trace(string line){if(test)File.AppendAllText(report,line+Environment.NewLine);}
    void Save(){if(!test)try{File.WriteAllText(config,json.Serialize(opt));}catch(Exception ex){MessageBox.Show(ex.Message);}}
    class Group{
        public string name;public long bytes;public double cpu;public List<int> ids=new List<int>();
        public Dictionary<int,long> started;
        public string Title{get{return name+(ids.Count>1?" ×"+ids.Count:"");}}
        public override string ToString(){return Title+"  "+MB(bytes);}
    }
    static string MB(double n){return n>=1073741824?(n/1073741824).ToString("0.00")+" GiB":(n/1048576).ToString("0.0")+" MiB";}
    static string Rate(double n){return n<1048576?(n/1024).ToString("0")+" K/s":(n/1048576).ToString("0.0")+" M/s";}
    static string P(double n){return n<0?"—":n.ToString("0")+"%";}
    [DllImport("kernel32.dll")]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    long oldIdle,oldTotal;
    double cpu=-1,down,up,lastNetwork,networkDue,rankDue,lastRank;
    bool rankingOpen;
    bool Compact {get{return InPill||opt.模式==View.迷你||opt.模式==View.极简||hidden||!panel.Visible;}}
    Stopwatch clock=Stopwatch.StartNew();
    Dictionary<int,double> times=new Dictionary<int,double>();
    Dictionary<string,long[]> traffic=new Dictionary<string,long[]>();
    List<Group> ranks=new List<Group>();
    int place;
    string gateway;
    bool online;
    void Sample(){
        double now=clock.Elapsed.TotalSeconds;

        long i,k,u;
        if(GetSystemTimes(out i,out k,out u)){
            long total=k+u;
            if(oldTotal>0 && total>oldTotal)cpu=Math.Max(0,Math.Min(100,100.0*(1-(double)(i-oldIdle)/(total-oldTotal))));
            oldTotal=total;oldIdle=i;
        }
        // Physical RAM and system CPU stay live. Group costs are paid when the list changes.
        if(now>=rankDue){
            ReadRanks(now);
            rankDue=now+(rankingOpen?3:!test&&(hidden||folded||!panel.Visible)?15:Math.Min(6,Math.Max(2,opt.轮播秒数)));
        }
        int count=Math.Min(3,ranks.Count);
        if(place>=count)place=0;
        if(now>=networkDue){
            ReadNetwork(now);
            networkDue=now+(Compact?10:0);
        }
        valid=false;
        try{current=Read();valid=true;}catch{}
        double ram=valid?Percent(current):-1;
        samples.Enqueue(Tuple.Create(DateTime.UtcNow,ram));
        while(samples.Count>1&&(DateTime.UtcNow-samples.Peek().Item1).TotalSeconds>60)samples.Dequeue();
        int n=valid?(int)ram:-2;
        if(n!=previous){Icon old=tray.Icon;tray.Icon=NumberIcon(n);if(old!=null)old.Dispose();previous=n;}
        ReadPressure();TakeHistory(now);SetTip();
    }
    void ReadRanks(double now){
        double dt=Math.Max(.01,now-lastRank);
        var map=new Dictionary<string,Group>(StringComparer.OrdinalIgnoreCase);
        var ticks=rankingOpen?new Dictionary<int,double>():times;
        foreach(var proc in Process.GetProcesses())using(proc)try{
            if(proc.Id==0)continue;
            string name=proc.ProcessName;
            long mem=proc.WorkingSet64;
            Group g;
            if(!map.TryGetValue(name,out g))map[name]=g=new Group{name=name};
            g.ids.Add(proc.Id);g.bytes+=mem;
            if(!rankingOpen)continue;
            double t,prev;
            if(!ReadRankTimes(g,proc.Id,out t))continue;
            ticks[proc.Id]=t;
            if(times.TryGetValue(proc.Id,out prev))g.cpu+=Math.Max(0,t-prev)*100/dt/Environment.ProcessorCount;
        }catch{}
        times=ticks;lastRank=now;
        ObserveGames(map,now);
        sensorProvider=map.ContainsKey("LibreHardwareMonitor")||map.ContainsKey("OpenHardwareMonitor");
        ranks=map.Values.OrderByDescending(g=>g.bytes).ThenBy(g=>g.name).ToList();
    }
    void ReadNetwork(double now){
        double dt=Math.Max(.01,now-lastNetwork);lastNetwork=now;
        up=down=0;gateway=null;online=false;
        var net=new Dictionary<string,long[]>();
        try{foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())try{
            if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback || nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;
            var gw=nic.GetIPProperties().GatewayAddresses.FirstOrDefault();
            if(gw!=null){online=true;if(gateway==null)gateway=gw.Address.ToString();}
            var s=nic.GetIPv4Statistics();
            long[] old;
            if(traffic.TryGetValue(nic.Id,out old)){
                down+=Math.Max(0,s.BytesReceived-old[0])/dt;up+=Math.Max(0,s.BytesSent-old[1])/dt;
            }
            net[nic.Id]=new long[]{s.BytesReceived,s.BytesSent};
        }catch{}}catch{}
        traffic=net;
    }
    string Carousel(){return FocusText();}
    class Extra {
        public string disk="—",vram="—",temp="—",battery="—",ping="—";
        public double gpu=-1,busy=-1,free=-1,delay=-1,read=-1,write=-1;
    }
    volatile Extra hw=new Extra();
    volatile bool scanning;
    static void Query(string scope,string query,Action<ManagementObject> read){
        try{using(var search=new ManagementObjectSearcher(scope,query))
            using(var list=search.Get())foreach(ManagementObject row in list)using(row)read(row);
        }catch{}
    }
    static double Num(ManagementObject m,string key){return Convert.ToDouble(m[key]);}
    void ExtraSample(){
        if(scanning)return;
        scanning=true;
        bool details=(test||opt.模式==View.详细&&panel.Visible&&!hidden&&!folded);
        bool useProbe=details||sensorProvider||latest.Source!=null&&latest.Source.Key!="nvme:0";
        string target=String.IsNullOrWhiteSpace(opt.测速主机)?gateway:opt.测速主机.Trim();
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            var h=new Extra();
            try{
                Reading reading=null;
                if(!useProbe){
                    double c=DiskDegrees();
                    if(c>0)reading=new Reading("nvme:0","硬盘",c);
                }
                if(reading==null)reading=Probe(h);
                latest=temperatures.Add(reading,clock.Elapsed.TotalSeconds);
                if(details){
                string root=@"root\cimv2";
                Query(root,"SELECT * FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk WHERE Name='_Total'",m=>{
                    h.busy=Math.Max(0,100-Num(m,"PercentIdleTime"));
                    h.read=Num(m,"DiskReadBytesPersec");h.write=Num(m,"DiskWriteBytesPersec");
                    h.disk=P(h.busy)+L("   读 ")+Rate(h.read)+L("   写 ")+Rate(h.write);});
                var engines=new Dictionary<string,double>();
                Query(root,"SELECT Name,UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine",m=>{
                    string key=m["Name"].ToString();int pos=key.IndexOf("luid_");if(pos>=0)key=key.Substring(pos);
                    double v;engines.TryGetValue(key,out v);engines[key]=v+Num(m,"UtilizationPercentage");});
                if(engines.Count>0)h.gpu=Math.Min(100,engines.Values.Max());
                double dedicated=0,shared=0;
                Query(root,"SELECT * FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory",m=>{
                    dedicated+=Num(m,"DedicatedUsage");shared+=Num(m,"SharedUsage");h.vram=MB(dedicated)+" / "+MB(shared);});

                double design=0,full=0;
                Query(@"root\wmi","SELECT DesignedCapacity FROM BatteryStaticData",m=>design+=Num(m,"DesignedCapacity"));
                Query(@"root\wmi","SELECT FullChargedCapacity FROM BatteryFullChargedCapacity",m=>full+=Num(m,"FullChargedCapacity"));
                if(design>0 && full>0)h.battery=P(full*100/design);
                }else{
                    h.busy=DiskActivity();
                    h.disk=P(h.busy);
                }
                h.free=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)).AvailableFreeSpace/1073741824.0;
                if(!String.IsNullOrEmpty(target))using(var ping=new Ping()){
                    var r=ping.Send(target,900);
                    if(r.Status==IPStatus.Success){h.delay=r.RoundtripTime;h.ping=h.delay+" ms";}else h.ping=L("无响应");
                }
            }catch{}finally{hw=h;scanning=false;}
        });
    }
    Dictionary<string,double> since=new Dictionary<string,double>(),cool=new Dictionary<string,double>();
    static void Log(string path,string message){
        if(test)return;
        try{
            if(File.Exists(path)&&new FileInfo(path).Length>2097152)File.WriteAllLines(path,File.ReadAllLines(path).Reverse().Take(3000).Reverse());
            File.AppendAllText(path,DateTime.Now.ToString("MM-dd HH:mm:ss")+"   "+message+Environment.NewLine);
        }catch{}
    }
    string Snapshot(){
        return L("内存 ")+P(valid?Percent(current):-1)+"   CPU "+P(cpu)+L("   磁盘 ")+P(hw.busy)+"   "+String.Join("  ·  ",ranks.Take(3).Select(g=>TitleOf(g)+" "+MB(g.bytes)));
    }
    void Check(string key,bool high,int duration,string message){
        double now=clock.Elapsed.TotalSeconds;
        if(!high){since.Remove(key);return;}
        if(!since.ContainsKey(key))since[key]=now;
        if(now-since[key]<duration || (cool.ContainsKey(key)&&now<cool[key]))return;
        cool[key]=now+60*opt.冷却分钟;
        Log(eventsFile,message+"    "+Snapshot());
        ReportAlert(key,message);
    }
    Queue<Tuple<double,Dictionary<string,long>>> growth=new Queue<Tuple<double,Dictionary<string,long>>>();
    double minute,extraAt;
    void Monitor(){
        Check("ram",valid&&Percent(current)>=opt.内存百分比,opt.内存持续秒,Pressure()+"  "+GrowthHint());
        Check("pressure",(lowMemory||pagePressure)&&valid&&Percent(current)<opt.内存百分比,20,Pressure()+"  "+GrowthHint());
        Check("cpu",cpu>=opt.CPU百分比,opt.CPU持续秒,L("CPU 持续偏高"));
        Check("disk",hw.busy>=95,15,L("磁盘持续繁忙"));
        Check("free",hw.free>=0&&hw.free<opt.系统盘剩余GiB,3,L("系统盘剩余 ")+hw.free.ToString("0.0")+" GiB");
        Check("net",!online,12,L("未检测到活动网关"));
        Check("ping",hw.delay>=opt.延迟毫秒,10,L("网络延迟偏高 ")+hw.ping);
        double t=clock.Elapsed.TotalSeconds;
        if(t>=extraAt&&!scanning){extraAt=t+(Compact?10:5);ExtraSample();}
        if(t<minute)return;
        minute=t+60;
        Log(history,Snapshot());
        growth.Enqueue(Tuple.Create(t,ranks.ToDictionary(g=>g.name,g=>g.bytes)));
        while(growth.Count>1&&growth.ElementAt(1).Item1<=t-1800)growth.Dequeue();
        if(t-growth.Peek().Item1>=1800)foreach(var g in ranks){
            long b;if(growth.Peek().Item2.TryGetValue(g.name,out b))
                Check("growth/"+g.name,g.bytes-b>=opt.半小时增长MiB*1048576L,0,TitleOf(g)+L(" 半小时增长 ")+MB(g.bytes-b));
        }
    }

    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT r);
    [StructLayout(LayoutKind.Sequential)]struct RECT{public int x,y,right,bottom;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder buf,int len);
    bool Full(){
        IntPtr h=GetForegroundWindow();RECT r;
        if(h==IntPtr.Zero||h==panel.Handle||!GetWindowRect(h,out r))return false;
        var buf=new System.Text.StringBuilder(128);GetClassName(h,buf,128);
        if(buf.ToString()=="Progman"||buf.ToString()=="WorkerW")return false;
        Rectangle b=Screen.FromControl(panel).Bounds;
        return r.x<=b.Left&&r.y<=b.Top&&r.right>=b.Right&&r.bottom>=b.Bottom;
    }
    bool hidden,drag,folded;
    Point start,origin;

    void Visibility(){
        if(drag||menu.Visible||test||resize.Active)return;
        if(Docked){SyncDock();return;}
        bool show=!hidden&&!(opt.全屏时隐藏&&Full());
        if(show!=panel.Visible)panel.Visible=show;
        if(!show)return;
        var b=Screen.FromPoint(new Point(opt.X,opt.Y)).WorkingArea;
        if(b!=lastArea){UpdateScale();LayoutPanel();}
        bool left=opt.X==b.Left;
        bool fold=!fly.Visible&&opt.靠边收起&&!panel.pass&&(left||opt.X+panel.Width==b.Right)&&!panel.Bounds.Contains(Cursor.Position);
        if(fold!=folded){folded=fold;panel.Left=fold?(left?b.Left-panel.Width+9:b.Right-9):opt.X;}
    }
    const string reg=@"Software\Microsoft\Windows\CurrentVersion\Run";

    static void Launch(string path,string args=""){
        try{
            // Allow only the fixed Windows tools and settings links used by the UI.
            if(!path.StartsWith("ms-settings:",StringComparison.OrdinalIgnoreCase))
                path=Path.Combine(path=="explorer.exe"?Environment.GetFolderPath(Environment.SpecialFolder.Windows):Environment.SystemDirectory,path);
            using(Process child=Process.Start(path,args)){}
        }catch(Exception ex){MessageBox.Show(ex.Message);}
    }

    void Setup(){
        panel.FormBorderStyle=FormBorderStyle.None;panel.ShowInTaskbar=false;panel.StartPosition=FormStartPosition.Manual;
        panel.Text="MemoryTray Plus";panel.Paint+=Draw;
        InitMotion();WireWidget();
        AddDesktopMenu();WireCapsule();AddDock();
        menu.Items.Add("内存排行",null,async (s,e)=>await Ranking());
        menu.Items.Add("一键清理",null,async (s,e)=>await OpenCleanup());
        menu.Items.Add("历史记录与异常",null,async (s,e)=>await History());
        menu.Items.Add("设置",null,async (s,e)=>await Settings());
        var tools=new ToolStripMenuItem("系统工具");menu.Items.Add(tools);
        string[] names={"任务管理器","资源监视器","系统信息","启动应用","电源设置","存储空间","网络设置"};
        string[] paths={"taskmgr.exe","resmon.exe","msinfo32.exe","ms-settings:startupapps","ms-settings:powersleep","ms-settings:storagesense","ms-settings:network-status"};
        for(int j=0;j<paths.Length;j++){string path=paths[j];tools.DropDownItems.Add(names[j],null,(s,e)=>Launch(path));}
        menu.Items.Add(new ToolStripSeparator());menu.Items.Add("退出",null,(s,e)=>ExitThread());
        tray.ContextMenuStrip=menu;panel.ContextMenuStrip=menu;
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)SetTrayOnly(!hidden);};
        panel.FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;SetTrayOnly(true);}};
        LayoutPanel();
    }
    MemoryTray(Options settings=null){
        if(!test){
            Directory.CreateDirectory(folder);
            LoadGameProfile();
            if(settings!=null)opt=settings;
            try{using(var key=Registry.CurrentUser.OpenSubKey(reg))opt.开机启动=key!=null&&key.GetValue("MemoryTrayPlus")!=null;}catch{}
        }
        bool migrate=opt.布局版本<2;
        if(migrate){
            opt.布局版本=2;opt.模式=View.胶囊;
        }
        hidden=opt.仅托盘;
        themeLight=opt.浅色;Setup();InitLanguages();Theme();Sample();Monitor();tray.Visible=!test;RestartRotation();
        if(migrate)Save();
        if(!test)Visibility();else {CheckDesktop();CheckFeatures();}
        nextSample=Now+Cadence()/1000.0;
        timer.Interval=1000;
        timer.Tick+=(s,e)=>{
            Pulse();
            if(test){
                bool ready=minuteTest&&clock.Elapsed.TotalSeconds>=73;
                if((!minuteTest&&Now>=13)||ready){try{Preview();}catch(Exception ex){Trace(ex.ToString());Environment.ExitCode=1;}ExitThread();return;}
                Trace(Carousel()+"  "+P(cpu)+"  "+hw.disk+"  GPU "+P(hw.gpu)+"  "+hw.vram+L("  温度 ")+CurrentHeat().Summary+L("  电池 ")+hw.battery+"  "+hw.ping);

            }
        };
        timer.Start();
    }
    protected override void ExitThreadCore(){
        SaveGamePeak();
        ending=true;ClosePages();frames.Dispose();running.Clear();ReleaseImages();pointerTimer.Dispose();rotate.Dispose();fly.Dispose();if(pagesQuery!=IntPtr.Zero)PdhCloseQuery(pagesQuery);
        timer.Dispose();if(!scanning&&diskQuery!=IntPtr.Zero)PdhCloseQuery(diskQuery);foreach(var item in logos.Values)if(item!=null)item.Dispose();tray.Visible=false;Icon icon=tray.Icon;tray.Dispose();if(icon!=null)icon.Dispose();menu.Dispose();panel.Dispose();base.ExitThreadCore();
    }
}
