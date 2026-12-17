using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Security.Principal;

class TaskControlTests {
    [STAThread] static void Main(){
        try{MemoryTray.RunTaskTests();}
        catch(Exception e){Console.WriteLine(e.ToString());Environment.ExitCode=1;}
    }
}

partial class MemoryTray {
    static void Expect(bool pass,string msg){
        if(!pass)throw new InvalidOperationException("Failed: "+msg);
        Console.WriteLine("OK "+msg);
    }
    static Group TestGroup(params Process[] processes){
        var g=new Group{name=processes[0].ProcessName};
        foreach(var p in processes){
            double seconds;g.ids.Add(p.Id);
            if(!ReadRankTimes(g,p.Id,out seconds))throw new Exception("ReadRankTimes: "+p.Id);
        }
        return g;
    }
    public static void RunTaskTests(){
        test=true;
        EnableDpi();Application.EnableVisualStyles();
        using(var identity=WindowsIdentity.GetCurrent())administrator=new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        Console.WriteLine("Administrator="+administrator+" CanElevate="+HasAdminTokenAvailable());
        using(var app=new MemoryTray())
        using(var self=Process.GetCurrentProcess()){
            Expect(PlanTasks(TestGroup(self)).Error!=null,"self refused");
            var fixture=Path.Combine(Application.StartupPath,"SampleApp.exe");
            app.TestLibrary();
            app.TestDelta(fixture);
            using(var owned=Process.Start(new ProcessStartInfo(fixture,"owned"){UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden})){
                owned.WaitForInputIdle(4000);
                System.Threading.Thread.Sleep(250);
                var ownedPlan=PlanTasks(TestGroup(owned));
                Expect(owned.MainWindowHandle==IntPtr.Zero&&ownedPlan.Error==null&&!ownedPlan.Background,"visible tool window without a taskbar entry");
                ApplyPlan(ownedPlan);
                Expect(owned.WaitForExit(2000)&&owned.ExitCode==0,"normal close of tool window");
            }
            using(var bg=Process.Start(new ProcessStartInfo(fixture){UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden}))
            using(var fg=Process.Start(new ProcessStartInfo(fixture,"window"){UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden})){
                fg.WaitForInputIdle(4000);
                for(int i=0;i<50&&fg.MainWindowHandle==IntPtr.Zero;i++){System.Threading.Thread.Sleep(40);fg.Refresh();}
                Expect(fg.MainWindowHandle!=IntPtr.Zero,"fixture has a main window");
                var both=TestGroup(fg,bg);
                var group=PlanTasks(both);
                Expect(group.Error==null&&!group.Background&&group.Targets.Count==1&&group.Targets[0].Id==fg.Id,"only windowed member selected: "+group.Error);
                var background=TestGroup(bg);
                var plan=PlanTasks(background);
                Expect(plan.Error==null&&plan.Background,"no main window: "+plan.Error);
                Expect(!app.ConfirmTasks(null,plan).GetAwaiter().GetResult()&&!bg.HasExited,"cancel leaves background process alive");
                Expect(!app.ConfirmTasks(null,group).GetAwaiter().GetResult()&&!fg.HasExited,"cancel leaves window open");
                background.started[bg.Id]++;
                Expect(ApplyPlan(plan)==changedTask&&!bg.HasExited,"changed start time refused after confirmation");
                background.started[bg.Id]--;
                plan.Targets[0].Path+=".other";
                Expect(ApplyPlan(plan)==changedTask&&!bg.HasExited,"changed executable refused");
                plan=PlanTasks(background);
                plan.Targets[0].Window=new IntPtr(42);
                Expect(ApplyPlan(plan)==changedTask&&!bg.HasExited,"changed window refused");
                string msg=ApplyPlan(group);
                Expect(fg.WaitForExit(2000)&&fg.ExitCode==0&&!bg.HasExited,"WM_CLOSE leaves helpers untouched: "+msg);
                Expect(PlanTasks(both).Error!=null,"stale groups refused");
                plan=PlanTasks(background);
                Expect(plan.Error==null&&plan.Background&&plan.Targets.Count==1&&plan.Targets[0].Id==bg.Id,"validated fixture only");
                msg=ApplyPlan(plan);
                Expect(bg.WaitForExit(2000)&&bg.ExitCode==1,"confirmed background end: "+msg);
                Expect(PlanTasks(background).Error!=null,"exited process no longer actionable");
            }
        }
    }

    void TestLibrary(){
        var original=library;
        var fake=new Dictionary<string,Group>(StringComparer.OrdinalIgnoreCase);
        RestoreLibrary(null,json.Serialize(new GameProfile{Defaults=new[]{@"D:\app.exe"},Peaks=new[]{7*GiB}}));
        Expect(library.Auto&&selectedGame.Id=="delta"&&gameProfile.Defaults.Length==1&&gameProfile.Peaks[0]==7*GiB,"import legacy Delta list and peaks");
        Expect(games.Length==25&&games.Select(g=>g.Id).Distinct().Count()==games.Length&&games.All(g=>g.Matches(g.Title)),"25 searchable unique games");
        Expect(games.Single(g=>g.Matches("LoL")).Id=="lol"&&games.Single(g=>g.Matches("CS 2")).Id=="cs2"&&games.Single(g=>g.Matches("瓦罗兰特")).Id=="valorant","aliases and case insensitive searches");
        Expect(games.All(g=>g.Processes.All(p=>KeepForGame(p.ToLowerInvariant(),null)))&&
            new[]{"RiotClientServices","vgc","EasyAntiCheat_EOS","BEService","LeagueClientUx","Battle.net","HoYoPlay"}.All(n=>KeepForGame(n,null)),"all game processes and shared components protected");
        var lol=games.First(g=>g.Id=="lol");
        ChooseGame(lol);gameProfile.Defaults=new string[0];
        Expect(Budget(16*GiB,0).Peak==3*GiB,"independent initial estimate");
        fake.Add("cs2",new Group{name="cs2",bytes=6*GiB});
        fake.Add("League of Legends",new Group{name="League of Legends",bytes=4*GiB});
        ObserveGames(fake,5);ObserveGames(fake,50);ResolveGame();
        Expect(selectedGame.Id=="lol"&&gameMemory==4*GiB,"manual selection over auto");
        ChooseGame(null);
        Expect(selectedGame.Id=="cs2"&&gameMemory==6*GiB&&gameProfile.Defaults==null,"automatic picks largest running game");
        fake.Clear();ObserveGames(fake,90);
        Expect(selectedGame.Id=="cs2"&&gameProfile.Peaks.Single()==6*GiB,"no switch mid review");
        ResolveGame();Expect(selectedGame.Id=="lol"&&gameProfile.Peaks.Single()==4*GiB,"fallback and independent session history");
        var saved=json.Serialize(library);
        RestoreLibrary(saved,null);
        Expect(library.Auto&&gameProfile.Defaults.Length==0&&library.Profiles["delta"].Defaults.Length==1,"independent saved defaults");
        ChooseGame(games.First(g=>g.Id=="pubg"));
        RestoreLibrary(json.Serialize(library),null);
        Expect(selectedGame.Id=="pubg"&&!library.Auto,"manual game persists across restarts");
        library=original;ResolveGame();
    }
    void TestDelta(string fixture){
        var previous=gameProfile;
        gameProfile=new GameProfile();
        var fake=new Dictionary<string,Group>(StringComparer.OrdinalIgnoreCase);
        Expect(Budget(16*GiB,3*GiB).Estimated&&Math.Abs(Budget(16*GiB,3*GiB).Need-5*GiB)<=1,"estimated pre-game reserve");
        var game=new Group{name="DeltaForceClient-Win64-Shipping",bytes=7*GiB};
        fake.Add(game.name,game);ObserveGames(fake,5);
        Expect(!Budget(16*GiB,3*GiB).Estimated&&Budget(16*GiB,3*GiB).Need==0,"no double counting during game");
        game.bytes=9*GiB;ObserveGames(fake,60);
        game.bytes=6*GiB;ObserveGames(fake,80);
        Expect(Budget(16*GiB,GiB).Need==3*GiB+16*GiB/10-GiB,"in-match headroom based on peak");
        fake.Clear();ObserveGames(fake,100);
        Expect(gameProfile.Peaks.Single()==9*GiB&&Budget(16*GiB,0).Peak==9*GiB,"learn peak after play");
        foreach(string name in new[]{"df_launcher","DeltaForceClient-Win64-Shipping","ACE-Service64","SGuard64","AntiCheatExpert","steamwebhelper","WeGame","Discord","QQ","Weixin","KOOK","UUBooster","obs64","Todesk","nvidia","lghub","MemoryTrayPlus","MsMpEng"})
            if(!KeepForGame(name,null))throw new Exception("unprotected "+name);
        Expect(KeepForGame("any",@"D:\Delta Force\Game\any.exe")&&KeepForGame("any",@"C:\Windows\system32\any.exe")&&KeepForGame("any",@"D:\SteamLibrary\steamapps\common\X\any.exe"),"protected folders and 18 game/system tools");
        Func<string,long,bool,CleanItem> pick=(name,amount,background)=>{
            var plan=new TaskPlan{App=new Group{name=name,bytes=amount}};
            var file=@"D:\Test\"+name+".exe";
            plan.Targets.Add(new TaskTarget{Path=file,Window=background?IntPtr.Zero:new IntPtr(1)});
            return new CleanItem{Plan=plan,File=file,Name=name};
        };
        var choices=new List<CleanItem>{pick("chrome",2*GiB,false),pick("vlc",GiB,false),pick("Spotify",3*GiB,true),pick("work",4*GiB,false)};
        Suggest(choices,512*MiB);
        Expect(choices.Count(i=>i.Checked)==1&&choices[1].Checked,"stop at target and prefer media");
        Suggest(choices,9*GiB);
        Expect(choices.Count(i=>i.Checked)==2&&!choices[2].Checked&&!choices[3].Checked,"no automatic forced ends or work apps");
        Suggest(choices,0);Expect(!choices.Any(i=>i.Checked),"no suggestions when enough free");
        choices[3].Checked=choices[2].Checked=true;
        gameProfile.Defaults=CheckedFiles(choices);
        var restored=json.Deserialize<GameProfile>(json.Serialize(gameProfile));
        choices[3].File=@"D:\Other\work.exe";
        ApplyDefaults(choices,restored.Defaults,0);
        Expect(choices[2].Checked&&!choices[3].Checked&&restored.Peaks.Single()==9*GiB,"persist choices by full path and session history");
        ApplyDefaults(choices,new string[0],5*GiB);
        Expect(!choices.Any(i=>i.Checked),"explicitly empty defaults preserved");
        gameProfile=new GameProfile();
        var sw=Stopwatch.StartNew();
        var snapshot=ScanCleanup();
        Console.WriteLine("Scanned "+snapshot.Count+" candidates in "+sw.ElapsedMilliseconds+" ms");
        var second=Path.Combine(Application.StartupPath,"SecondSample.exe");
        using(var first=Process.Start(new ProcessStartInfo(fixture,"window"){UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden}))
        using(var other=Process.Start(new ProcessStartInfo(second){UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden})){
            first.WaitForInputIdle(4000);System.Threading.Thread.Sleep(200);
            var a=PlanTasks(TestGroup(first));var b=PlanTasks(TestGroup(other));
            Expect(IsCleanable(a)&&IsCleanable(b)&&!a.Background&&b.Background,"approved two isolated fixtures");
            var batch=new List<CleanItem>{new CleanItem{Name=a.App.name,File=a.FileName,Plan=a,Checked=true},new CleanItem{Name=b.App.name,File=b.FileName,Plan=b,Checked=true}};
            var status=new string[2];
            Expect(!ReviewCleanup(null,batch).GetAwaiter().GetResult()&&!first.HasExited&&!other.HasExited,"batch cancel does nothing");
            batch[1].Checked=false;batch[0].File="stale";
            Expect(SendBatch(batch,status)==0&&!first.HasExited&&!other.HasExited,"unchecked and stale skipped");
            batch[1].Checked=true;batch[0].File=a.FileName;
            Expect(SendBatch(batch,status)==2&&first.WaitForExit(3000)&&other.WaitForExit(3000)&&first.ExitCode==0&&other.ExitCode==1,"single batch normal and background end");
            Expect(!StillRunning(a.Targets[0])&&!StillRunning(b.Targets[0]),"confirm fixtures exited");
        }
        gameProfile=previous;
    }
}
