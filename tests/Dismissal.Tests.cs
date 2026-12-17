using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Collections.Generic;

class DismissalTests {
    [STAThread] static void Main(){
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try{MemoryTray.TestDismissal();}
        catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
    }
}
partial class MemoryTray {
    static MemoryTray(){
        folder=Path.Combine(Application.StartupPath,"interaction-fixture");
        Directory.CreateDirectory(folder);
        config=Path.Combine(folder,"settings.json");
        history=Path.Combine(folder,"history.txt");
        eventsFile=Path.Combine(folder,"events.txt");
    }
    static void Require(bool ok,string name){
        if(!ok)throw new Exception("FAILED "+name);
        Console.WriteLine("OK "+name);
    }
    static void LeavePlugin(){
        foreach(var s in Application.OpenForms.OfType<SheetForm>().ToArray())
            ListTestInput(s.Handle,0x001c,IntPtr.Zero,new IntPtr(1));
    }
    void NoPages(){
        Require(page==null&&!Application.OpenForms.OfType<SheetForm>().Any(w=>w.Visible)&&!rankingOpen,"no open pages or ranking timer");
    }
    void CheckPage(string name){
        if(page!=null)page.Opacity=0;
        Require(page!=null&&page.Name==name&&page.Visible&&!page.Modal&&!page.TopMost&&!page.ShowInTaskbar&&IsWindowEnabled(page.Handle)
                &&panel.Visible&&panel.Enabled&&IsWindowEnabled(panel.Handle),name+" visible with widget enabled");
    }
    static void MouseAt(Form window,uint id,Point pt){
        ListTestInput(window.Handle,id,new IntPtr(id==0x201||id==0x200?1:0),new IntPtr((pt.Y<<16)|(pt.X&65535)));
    }
    void WidgetClick(int x,int y){
        var pt=new Point(U(x),U(y));
        panel.Location=new Point(Cursor.Position.X-pt.X,Cursor.Position.Y-pt.Y);
        MouseAt(panel,0x201,pt);
        Require(drag&&panel.Capture,"widget got first press");
        MouseAt(panel,0x202,pt);
        if(fly.Visible)fly.Opacity=0;
        Require(!drag&&!panel.Capture,"release capture");
    }
    void FlyClick(int x,int y){
        var pt=new Point(U(x),U(y));
        MouseAt(fly,0x201,pt);MouseAt(fly,0x202,pt);
    }
    void Press(string name){
        name=L(name);
        var b=page.Controls.OfType<Button>().Single(x=>x.Text==name||x.AccessibleName==name);
        if(!b.Enabled)throw new Exception("Disabled "+name);
        b.PerformClick();
        if(page!=null)page.Opacity=0;
    }
    static async Task Completed(Task action){
        if(await Task.WhenAny(action,Task.Delay(1300))!=action)throw new Exception("Page still open");
        await action;
    }
    public static void TestDismissal(){
        test=true;EnableDpi();Application.EnableVisualStyles();
        using(var app=new MemoryTray()){
            app.timer.Stop();
            // WidgetClick positions the fixture under the real pointer. Moving that
            // fixture across monitors must not persist a DPI-driven position change.
            app.panel.DpiChangedBySystem=null;
            app.opt=new Options{交互动效=MotionChoice.关闭,常驻位置=Corner.自由放置};
            app.UpdateScale();app.LayoutPanel();
            app.panel.Opacity=0;app.panel.Show();app.menu.Opacity=0;
            app.panel.BeginInvoke((Action)(async ()=>{
                try{test=false;await app.TestWidget();}
                catch(Exception ex){Console.WriteLine(ex.ToString());Environment.ExitCode=1;}
                finally{app.ExitThread();}
            }));
            Application.Run(app);
        }
    }
    sealed class PaintProbe:NativeWindow {
        public int paints,erases;
        public void Reset(){paints=0;erases=0;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x000F)paints++;
            if(m.Msg==0x0014)erases++;
            base.WndProc(ref m);
        }
    }
    void TestScrolling(){
        using(var f=Sheet("滚动测试","",420,368)){
            f.Opacity=0;f.ShowInTaskbar=false;
            var rows=Rows(f,90,370,240,40);
            var seen=new List<int>();var probe=new PaintProbe();
            int outOfBand=0,scrolls=0,paints=0,erases=0;
            bool scrolling=false;
            rows.DrawItem+=(o,e)=>{
                if(scrolling)outOfBand++;
                seen.Add(e.Index);
                using(var b=new SolidBrush(Color.FromArgb(255,20+e.Index%150,100,100)))
                    e.Graphics.FillRectangle(b,3,e.Bounds.Y+4,20,20);
            };
            for(int i=0;i<1500;i++)rows.Items.Add(i.ToString());
            f.Show();rows.Update();probe.AssignHandle(rows.Handle);
            try{
                rows.SelectedIndex=2;rows.Update();
                Require(rows.IndexFromPoint(new Point(7,rows.ItemHeight*2+10))==2,"native hit test agrees with visible rows");
                for(int i=0;i<100;i++){
                    int start=rows.TopIndex;seen.Clear();probe.Reset();
                    scrolling=true;
                    int delta=i<65?-120:120;
                    ListTestInput((i%2==0?rows.Handle:rows.Thumb.Handle),0x020A,new IntPtr(delta<<16),IntPtr.Zero);
                    scrolling=false;rows.Update();
                    if(rows.TopIndex==start)continue;
                    scrolls++;paints+=probe.paints;erases+=probe.erases;
                    if(seen.Count==0)throw new Exception("No visible repaint for "+i);
                    if(seen.Count>6||seen.Any(idx=>idx<rows.TopIndex||idx>=rows.TopIndex+6))
                        throw new Exception("Painted an intermediate row at "+i+" count="+seen.Count);
                }
                Console.WriteLine("Scrolls="+scrolls+" WM_PAINT="+paints+" WM_ERASEBKGND="+erases+" direct rows="+outOfBand);
                Require(scrolls>0&&paints==scrolls&&outOfBand==0,"single buffered paint per wheel step without intermediate rows");
                int top=rows.TopIndex;
                using(var image=new Bitmap(rows.Width,rows.Height)){
                    rows.DrawToBitmap(image,rows.ClientRectangle);
                    for(int i=0;i<6;i++)if(image.GetPixel(9,i*rows.ItemHeight+10).R!=20+(top+i)%150)throw new Exception("stale row pixels "+i);
                }
                Require(true,"all six rows have current pixels after rapid scrolling");
                rows.SelectedIndex=top+2;rows.Update();
                rows.BeginUpdate();
                try{rows.Items.Clear();for(int i=0;i<14;i++)rows.Items.Add(i.ToString());rows.ScrollTo(top);}
                finally{rows.EndUpdate();}
                rows.Update();
                Require(rows.TopIndex==8,"shorter refreshed list clamps to last full page");
                rows.ScrollTo(0);rows.Update();seen.Clear();probe.Reset();
                rows.ScrollTo(-3);rows.Update();
                Require(probe.paints==0&&seen.Count==0,"no redundant redraw at top boundary");
            }finally{probe.ReleaseHandle();}
        }
    }
    async Task TestWidget(){
        Require(!UseEnglish("auto",new System.Globalization.CultureInfo("zh-CN"))&&
            UseEnglish("auto",new System.Globalization.CultureInfo("fr-FR")),"system language fallback");
        foreach(string code in new[]{"en","zh-CN","auto","en"}){
            var choice=languages.DropDownItems.Cast<ToolStripMenuItem>().Single(x=>(string)x.Tag==code);
            choice.PerformClick();
            Require(choice.Checked&&json.Deserialize<Options>(File.ReadAllText(config)).Language==code,"persist language "+code);
            string expected=code=="en"?"Memory ranking":code=="zh-CN"?"内存排行":L("内存排行");
            Require(menu.Items.Cast<ToolStripItem>().Any(x=>x.Text==expected),"menu language "+code);
            Require(games.All(x=>x.Matches(x.Title)&&x.Matches(Translate(x.Title))),"bilingual game search "+code);
        }
        TestScrolling();
        await TestOtherThread();await Task.Delay(75);
        string state=json.Serialize(opt);
        foreach(var item in new Dictionary<string,Func<Task>>{
            {"ranking",()=>Ranking()},{"settings",Settings},{"history",History},{"growth",OpenRises},{"cleanup",()=>OpenCleanup()}
        }){
            var pending=item.Value();
            if(pending.IsFaulted)await pending;
            CheckPage(item.Key);
            var current=page;
            ListTestInput(current.Handle,0x001c,new IntPtr(1),IntPtr.Zero);
            Require(page==current&&!pending.IsCompleted,"internal activation keeps page");
            WidgetClick(29,15);
            Require(fly.Visible&&IsWindowEnabled(fly.Handle)&&page==current,"first percent click opens overview");
            WidgetClick(29,15);
            Require(!fly.Visible&&page==current,"repeat percent click closes overview");
            LeavePlugin();await Completed(pending);NoPages();
        }
        Require(json.Serialize(opt)==state,"no settings or widget change on dismissal");
        WidgetClick(22,15);FlyClick(62,listTop+rowHeight+16);
        Require(FocusGroup()==ranks[1]&&!IsPinned&&opt.暂停==false&&json.Serialize(opt)==state,"single click previews without changing settings");
        WidgetClick(22,15);CancelPointer();MoveNext();
        Require(rotate.Enabled&&FocusGroup()==ranks[2]&&FocusTag(ranks[2])=="#3","preview releases and next top-three item rotates");
        var sample=new Group{name="Code",bytes=(long)(2.13*1073741824.0)};
        var previousRanks=ranks;
        ranks=new List<Group>{sample};
        SetPin("Code");
        Require(FocusText().StartsWith("Code ")&&FocusTag(sample)=="","no pinned label for explicit Code pin");
        foreach(View mode in Enum.GetValues(typeof(View))){
            ChangeMode(mode);panel.Opacity=0;
            using(var bmp=new Bitmap(panel.Width,panel.Height))using(var g=Graphics.FromImage(bmp)){
                PaintWidget(g,scale);bmp.Save(Path.Combine(Application.StartupPath,"pin-"+mode+".png"));
            }
        }
        BarPreview("test-v",new Size(56,138),true,1.25f);
        BarPreview("test-h",new Size(240,42),false,1.25f);
        ChangeMode(View.胶囊);panel.Opacity=0;
        ranks=previousRanks;place=0;SetPin("");
        WidgetClick(110,17);CheckPage("ranking");
        var ranking=page;
        WidgetClick(110,17);NoPages();
        Require(ranking.IsDisposed,"repeat app click dismisses existing ranking");
        WidgetClick(110,17);CheckPage("ranking");ranking=page;
        Press("进程详情");CheckPage("details");
        Require(!IsWindowEnabled(ranking.Handle)&&page.Controls.OfType<TextBox>().Single().ReadOnly,"only owner disabled under details");
        page.Close();CheckPage("ranking");
        Require(ranking==page&&IsWindowEnabled(ranking.Handle),"closing details restores original ranking");
        Press("一键清理");CheckPage("cleanup");var cleanup=page;
        Press("选择游戏");CheckPage("games");
        Require(!IsWindowEnabled(ranking.Handle)&&!IsWindowEnabled(cleanup.Handle),"only ancestors disabled");
        WidgetClick(25,16);
        Require(fly.Visible&&page.Name=="games","overview works two levels deep");
        WidgetClick(110,17);CheckPage("ranking");
        Require(ranking==page&&cleanup.IsDisposed&&rankingOpen,"click ranking returns to existing parent");
        Press("一键清理");CheckPage("cleanup");
        Press("选择游戏");CheckPage("games");
        page.Close();CheckPage("cleanup");
        Press("选择游戏");CheckPage("games");
        LeavePlugin();await Task.Delay(45);NoPages();
        var pendingSettings=Settings();CheckPage("settings");
        WidgetClick(20,15);FlyClick(51,174);
        Require(opt.暂停,"pause from preview");
        var point=new Point(U(15),U(14));
        panel.Location=new Point(Cursor.Position.X-point.X,Cursor.Position.Y-point.Y);
        MouseAt(panel,0x201,point);
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        var target=new Point(area.Left+80,area.Top+80);
        start=new Point(start.X+origin.X-target.X,start.Y+origin.Y-target.Y);
        MouseAt(panel,0x200,point);MouseAt(panel,0x202,point);
        Require(!drag&&panel.Location==target&&opt.X==target.X&&opt.Y==target.Y,"drag while settings open");
        Press("保存设置");panel.Opacity=0;
        await Completed(pendingSettings);NoPages();
        Require(opt.暂停&&opt.X==target.X&&opt.Y==target.Y,"settings save keeps new position and pause");
        var hist=History();CheckPage("history");
        var pos=panel.PointToScreen(new Point(U(25),U(14)));
        ListTestInput(panel.Handle,0x7b,panel.Handle,new IntPtr((pos.Y<<16)|(pos.X&65535)));
        Require(menu.Visible&&IsWindowEnabled(menu.Handle),"widget native context menu");
        var itemToClick=menu.Items.Cast<ToolStripItem>().Single(x=>x.Text==L("内存排行"));
        itemToClick.PerformClick();menu.Close();await Completed(hist);CheckPage("ranking");
        WidgetClick(23,15);FlyClick(143,174);CheckPage("growth");
        WidgetClick(90,15);CheckPage("ranking");
        var plan=new TaskPlan{App=new Group{name="TestOnly"}};
        plan.Targets.Add(new TaskTarget{Id=-1,Path=Path.Combine(folder,"TestOnly.exe")});
        var ask=ConfirmTasks(page,plan);CheckPage("end-background");
        LeavePlugin();await Completed(ask);await Task.Yield();NoPages();
        Require(!await ask,"external click never authorizes a task");
        hist=History();CheckPage("history");
        ask=ConfirmTasks(page,plan);CheckPage("end-background");
        Press("取消");await Completed(ask);
        Require(!await ask,"explicit cancel works");CheckPage("history");
        ask=ConfirmTasks(page,plan);CheckPage("end-background");
        Press("强制结束");await Completed(ask);
        Require(await ask,"only explicit confirm returns Yes (fake plan, never executed)");
        CheckPage("history");page.Close();await Completed(hist);NoPages();
        var root=OpenCleanup();CheckPage("cleanup");
        var batch=new List<CleanItem>{new CleanItem{Name="TestOnly",File=plan.FileName,Plan=plan,Checked=true}};
        var review=ReviewCleanup(page,batch);CheckPage("cleanup-confirm");
        LeavePlugin();await Completed(review);await Completed(root);
        Require(!await review,"batch confirmation dismissed without executing");NoPages();
        await Task.Delay(90);
        var historyPage=History();CheckPage("history");
        foreach(View mode in Enum.GetValues(typeof(View))){
            ChangeMode(mode);panel.Opacity=0;
            Require(page!=null&&panel.Visible&&IsWindowEnabled(panel.Handle),"mode while page open "+mode);
        }
        ChangeMode(View.日常);panel.Opacity=0;
        WidgetClick(W-35,14);panel.Opacity=0;
        Require(opt.模式==View.详细,"expand widget");
        WidgetClick(45,72);
        Require(extraPage,"turn page");
        WidgetClick(W-35,14);panel.Opacity=0;
        Require(opt.模式==View.日常,"collapse widget");
        ChangeMode(View.胶囊);panel.Opacity=0;
        page.Close();await Completed(historyPage);NoPages();
        opt.交互动效=MotionChoice.轻柔;
        for(int i=0;i<4;i++){WidgetClick(107,15);CheckPage("ranking");WidgetClick(107,15);NoPages();}
        await Task.Delay(280);
        Require(running.Count==0&&!frames.Enabled,"rapid toggles leave no animations running");
    }
    async Task TestOtherThread(){
        var ready=new ManualResetEvent(false);
        Form other=null;
        var thread=new Thread(()=>{
            using(var w=new Form{StartPosition=FormStartPosition.Manual,Location=new Point(10,10),ShowInTaskbar=false,Opacity=0}){
                other=w;
                var handle=w.Handle;ready.Set();
                Application.Run();
            }
        });
        thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();ready.WaitOne(2000);
        try{
            IntPtr target=other.Handle;
            var pending=History();CheckPage("history");
            ShowDetails(page,"测试详情","hidden");CheckPage("details");
            CheckOutsidePress(panel.Handle);CheckPage("details");
            CheckOutsidePress(page.Controls[0].Handle);CheckPage("details");
            await Task.Delay(60);
            if(page!=null&&GetForegroundWindow()==page.Handle){
                other.BeginInvoke((Action)(()=>{other.Show();other.Activate();}));
                await Completed(pending);
                NoPages();
                Require(GetForegroundWindow()==target,"external activation dismisses both pages without stealing focus");
            }else{
                Require(page!=null&&!InPlugin(GetForegroundWindow()),"Windows kept foreground external");
                var active=GetForegroundWindow();
                CheckOutsidePress(target);
                await Completed(pending);NoPages();
                Require(GetForegroundWindow()==active,"press on other thread dismisses both pages without stealing focus");
            }
        }finally{
            other.BeginInvoke((Action)(()=>{other.Close();Application.ExitThread();}));
            thread.Join(1500);ready.Dispose();
        }
    }
}
