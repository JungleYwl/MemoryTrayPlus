using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

partial class MemoryTray {
    const long MiB=1048576,GiB=1073741824;
    public sealed class GameProfile {
        // null means adaptive mode; an empty saved selection really means none.
        public string[] Defaults;
        public long[] Peaks;
    }

    sealed class GameBudget {
        public long Target,Need,Peak,Free;
        public bool Estimated,Valid;
    }
    GameBudget Budget(long total,long free){
        if(total<=0||free<0||free>total)return new GameBudget();
        long recent=(gameProfile.Peaks??new long[0]).Where(v=>v>=512*MiB&&v<=total).DefaultIfEmpty().Max();
        long peak=Math.Max(gameSession.Peak,recent);
        // Before the first substantial sample, use a local estimate, not a
        // hardware requirement. Only reserve the game's remaining growth.
        long provisional=Math.Min(selectedGame.InitialGiB*GiB,total*(selectedGame.InitialGiB>=9?6:selectedGame.InitialGiB>=7?4:3)/10);
        bool estimate=peak<512*MiB||(recent==0&&gameSession.Last-gameSession.First<30&&peak<provisional);
        if(estimate)peak=provisional;
        long spare=Math.Max(GiB,Math.Min(2*GiB,total/10));
        long target=Math.Min(total,Math.Max(0,peak-gameMemory)+spare);
        return new GameBudget{Target=target,Need=Math.Max(0,target-free),Free=free,Peak=peak,Estimated=estimate,Valid=true};
    }
    GameBudget CurrentBudget(){return valid?Budget((long)current.total,(long)current.available):new GameBudget();}

    // Restrictive for bulk operations even if a saved item has since moved.
    static readonly Regex gameTools=new Regex(
        @"delta[ _-]?force|三角洲|^df[_-]?launcher|anti[ _-]?cheat|^ace(?:[-_]|$)|^s[fg]uard|^tensafe|^tbs_browser|wegame|^tgp|^steam|^gamebar|^xbox|^garena|^epicgames|^levelinfinite|^intlservice|^tencentdl|^crosshair|^overwolf|^obs|^rtss|^msiafterburner|^discord|^kook|^kaiheila|^teamspeak|^ts3client|^heybox|^xiaoheihe|黑盒语音|开黑啦|腾讯会议|^tcls|^tencentmeeting|^wemeet|^yy(?:voice|service|$)|^qq(?!music|live|browser)|^tim$|^wechat|^weixin|^uu(?:booster|speed|accelerator|game|tray|render|$)|加速器|网易uu|奇游|迅游|雷神|^qiyou|^leigod|^xunyou|^golink|^razer|^lghub|^logi|^steelseries|^icue|^nvidia|^nvcontainer|^nvdisplay|^radeon|^amd|^audio|^realtek|^nahimic|^dolby|^igcc",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex infrastructure=new Regex(
        @"^memorytray|^taskmgr$|^explorer$|^system$|^registry$|^msmpeng|^securityhealth|^smartscreen|^avp$|^360|^huorong|^h(?:ips|rsword)|^defender|^antivirus|^sophos|^mbam|^msedgewebview|^webview|^wetype|^ctfmon|^sogou(?!explorer)|^todesk|^anydesk|^teamviewer|^sunlogin|^tailscale|^openvpn|^wireguard|^clash|^v2ray|^codex|^node(?:$|_)|^python|^pwsh$|^powershell|^cmd$|^conhost|^openconsole|^windowsterminal|^javaw?$|^dotnet$|^wsl|^docker|^vmware|^vmmem|^virtualbox|^crash|^uninstall|^install|^(?:setup|update)$|(?:service|helper|renderer|updater|driver|broker|daemon|crashpad|_sync|_server|_host|launcher|vpn)\d*$",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex protectedLocations=new Regex(
        @"\\(?:windows\\|windows defender|windows security|windowsapps\\microsoft\.(?:windows|xbox|gaming|security|start|widget|edge)|steamapps|steam|wegame|tgp|anti[ _-]?cheat|ace\\|tencent games|腾讯游戏|nvidia|amd\\|realtek|logitech|razer|discord|lghub|obs-studio|tencent\\(?:qq\\|wechat|weixin)|weixin|wechat|net[e]?ase\\uu|huorong|360safe|kaspersky|eset|avast|bitdefender|crowdstrike|todesk|tailscale|memorytrayplus\\)|delta[ _-]?force|三角洲|加速器",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static bool KeepForGame(string name,string file){
        return String.IsNullOrWhiteSpace(name)||IsGameComponent(name,file)||gameTools.IsMatch(name)||infrastructure.IsMatch(name)||
            (file!=null&&(protectedLocations.IsMatch(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)));
    }
    static readonly HashSet<string> leisure=new HashSet<string>(
        new[]{"cloudmusic","QQMusic","KuGou","KuwoMusic","Spotify","iTunes","vlc","PotPlayerMini64","PotPlayerMini","mpv","BiliBili","QyClient","Youku","TencentVideo","QQLive"},StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> browsers=new HashSet<string>(
        new[]{"firefox","msedge","chrome","brave","opera","vivaldi","QQBrowser","sogouexplorer"},StringComparer.OrdinalIgnoreCase);

    sealed class CleanItem {
        public string File,Name;
        public TaskPlan Plan;
        public bool Checked;
        public bool Online {get{return Plan!=null;}}
        public long Bytes {get{return Online?Plan.App.bytes:0;}}
        public int Tier {
            get {
                if(!Online||Plan.Background||Bytes<96*MiB)return 0;
                return leisure.Contains(Name)?1:browsers.Contains(Name)?2:0;
            }
        }
        public override string ToString(){return Name+(Checked?L(" 已勾选"):"")+(Online?(Plan.Background?L(" 结束后台"):L(" 请求关闭")):L(" 未运行"));}
    }
    static bool IsCleanable(TaskPlan plan){
        return plan!=null&&plan.Error==null&&plan.Targets.Count>0&&
            !KeepForGame(plan.App.name,plan.FileName)&&
            plan.Targets.All(t=>String.Equals(t.Path,plan.FileName,StringComparison.OrdinalIgnoreCase));
    }
    static void Suggest(List<CleanItem> items,long needed){
        foreach(var row in items)row.Checked=false;
        foreach(var row in items.Where(i=>i.Tier>0).OrderBy(i=>i.Tier).ThenByDescending(i=>i.Bytes)){
            if(needed<=0)break;
            row.Checked=true;
            needed-=row.Bytes;
        }
    }
    static string[] CheckedFiles(IEnumerable<CleanItem> items){
        return items.Where(i=>i.Checked).Select(i=>i.File).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    static void ApplyDefaults(List<CleanItem> items,string[] defaults,long need){
        if(defaults==null){Suggest(items,need);return;}
        var selected=new HashSet<string>(defaults,StringComparer.OrdinalIgnoreCase);
        foreach(var row in items)row.Checked=selected.Contains(row.File);
    }
    List<CleanItem> ScanCleanup(bool resolve=false){
        // Build stable click targets only on entry/explicit refresh. Preserve
        // ranking CPU sampling if this sheet was opened from the ranking.
        bool saved=rankingOpen;
        try{rankingOpen=true;ReadRanks(Now);rankDue=Now+3;}
        finally{rankingOpen=saved;if(!saved)times.Clear();}
        if(resolve)ResolveGame();
        if(place>=ranks.Count)place=0;
        var items=new List<CleanItem>();
        foreach(Group app in ranks){
            if(app.started==null||app.started.Count!=app.ids.Count||KeepForGame(app.name,null))continue;
            using(var h=OpenProcess(QueryLimited,false,app.ids[0])){
                var path=new StringBuilder(1024);int size=path.Capacity;
                if(h.IsInvalid||!QueryFullProcessImageName(h,0,path,ref size)||KeepForGame(app.name,path.ToString()))continue;
            }
            TaskPlan plan=PlanTasks(app);
            if(IsCleanable(plan))items.Add(new CleanItem{File=plan.FileName,Name=app.name,Plan=plan});
        }
        foreach(string file in gameProfile.Defaults??new string[0]){
            if(String.IsNullOrWhiteSpace(file)||file.IndexOfAny(Path.GetInvalidPathChars())>=0||!Path.IsPathRooted(file))continue;
            string name=Path.GetFileNameWithoutExtension(file);
            if(!KeepForGame(name,file)&&!items.Any(i=>String.Equals(i.File,file,StringComparison.OrdinalIgnoreCase)))
                items.Add(new CleanItem{File=file,Name=name});
        }
        return items;
    }
}
