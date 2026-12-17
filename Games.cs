using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

partial class MemoryTray {
    // IDs are persistent. The initial estimate is a local planning heuristic;
    // it is replaced with observed working sets from this PC.
    sealed class Game {
        public readonly string Id,Title,Category,Aliases;
        public readonly int InitialGiB;
        public readonly string[] Processes;
        public Game(string id,string title,string category,int size,string aliases,params string[] names){
            Id=id;Title=title;Category=category;Aliases=aliases;Processes=names;InitialGiB=size;
        }
        public string DisplayTitle{get{return L(Title);}}
        public string DisplayCategory{get{return L(Category);}}
        public bool Matches(string query){
            string key=SearchKey(query);
            return key.Length==0||SearchKey(Title+" "+Id+" "+Aliases+" "+Category+" "+Translate(Title)+" "+Translate(Category)).Contains(key);
        }
        static string SearchKey(string text){
            return Regex.Replace(text.ToLowerInvariant(),@"[\s:：_·\-]+","");
        }
        public override string ToString(){return DisplayTitle;}
    }
    static readonly Game[] games={
        new Game("delta","三角洲行动","射击",8,"三角洲 Delta Force DF SJZ","DeltaForceClient-Win64-Shipping","DeltaForceClient","DeltaForce-Win64-Shipping","DeltaForce"),
        new Game("valorant","无畏契约","射击",4,"瓦罗兰特 瓦 瓦洛兰特 WWQY","VALORANT-Win64-Shipping","VALORANT"),
        new Game("lol","英雄联盟","竞技",3,"League of Legends YXLM","League of Legends"),
        new Game("cs2","反恐精英 2","射击",5,"CSGO Counter Strike 2","cs2"),
        new Game("pubg","绝地求生","射击",8,"吃鸡 PlayerUnknown JDQS","TslGame"),
        new Game("apex","Apex 英雄","射击",6,"Apex Legends","r5apex","r5apex_dx12"),
        new Game("cf","穿越火线","射击",3,"CrossFire CYHX","CrossFire"),
        new Game("overwatch","守望先锋","射击",5,"OW OW2 守望先锋2","Overwatch"),
        new Game("naraka","永劫无间","竞技",8,"Naraka Bladepoint YJWJ","NarakaBladepoint"),
        new Game("dota2","Dota 2","竞技",4,"刀塔 刀塔2","dota2"),
        new Game("dnf","地下城与勇士","网游",4,"地下城 Dungeon Fighter","DNF"),
        new Game("wow","魔兽世界","网游",6,"World of Warcraft 怀旧服 MS SJ","Wow","WowClassic","WowClassicT"),
        new Game("genshin","原神","角色扮演",5,"Genshin Impact YS YuanShen","YuanShen","GenshinImpact"),
        new Game("hsr","崩坏：星穹铁道","角色扮演",5,"崩铁 Honkai Star Rail 星铁","StarRail"),
        new Game("zzz","绝区零","角色扮演",6,"Zenless Zone Zero JQL","ZenlessZoneZero"),
        new Game("wuwa","鸣潮","角色扮演",7,"Wuthering Waves MINGCHAO","Client-Win64-Shipping"),
        new Game("fortnite","堡垒之夜","射击",6,"FN BLZY","FortniteClient-Win64-Shipping"),
        new Game("r6","彩虹六号：围攻","射击",6,"Rainbow Six Siege R6S","RainbowSix","RainbowSix_DX11","RainbowSix_Vulkan"),
        new Game("gta5","GTA 5","开放世界",7,"GTA V 侠盗猎车手5 给他爱","GTA5","GTA5_Enhanced"),
        new Game("rdr2","荒野大镖客 2","开放世界",8,"Red Dead Redemption 2 大表哥2","RDR2"),
        new Game("cyberpunk","赛博朋克 2077","开放世界",9,"Cyberpunk 2077","Cyberpunk2077"),
        new Game("wukong","黑神话：悟空","动作",9,"Black Myth Wukong 黑猴","b1-Win64-Shipping"),
        new Game("eldenring","艾尔登法环","动作",6,"Elden Ring 老头环","eldenring"),
        new Game("wilds","怪物猎人：荒野","动作",10,"Monster Hunter Wilds MHWilds","MonsterHunterWilds"),
        new Game("fh5","极限竞速：地平线 5","竞速",7,"Forza Horizon 5 地平线5","ForzaHorizon5")
    };
    static readonly HashSet<string> knownGameProcesses=new HashSet<string>(
        games.SelectMany(g=>g.Processes),StringComparer.OrdinalIgnoreCase);
    static readonly Regex gameSupport=new Regex(
        @"^(?:riotclient|leagueclient|vgc$|vgm$|vgtray|vanguard|tftclient|battle\.net|blizzard|battlenet|agent$|rockstar|socialclub|ubisoft|upc$|uplay|eadesktop|eabackground|eaanticheat|eac$|easyanticheat|beservice|battleye|tslgame|tslxete|execpubg|fortnite|rainbowsix|hoyoplay|mihoyo|hoyoverse|kuro|netease|epicwebhelper|eosoverlay|start_protected_game)|\\(?:riot games|riot vanguard|league of legends|valorant|battle\.net|blizzard entertainment|world of warcraft|overwatch|rockstar games|ubisoft|ea games|epic games|easyanticheat|battleye|mihoyo|hoyoplay|hoyoverse|genshin impact|star rail|wuthering waves|鸣潮|英雄联盟|无畏契约|穿越火线|永劫无间|原神|绝区零|地下城与勇士)",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static bool IsGameComponent(string name,string file){
        return knownGameProcesses.Contains(name)||gameSupport.IsMatch(name)||
            (file!=null&&(gameSupport.IsMatch(file)||knownGameProcesses.Contains(Path.GetFileNameWithoutExtension(file))));
    }

    public sealed class GameLibrary {
        public bool Auto=true;
        public string Last="delta";
        public Dictionary<string,GameProfile> Profiles=new Dictionary<string,GameProfile>();
    }
    sealed class Session {
        public long Bytes,Peak;
        public double First,Last;
    }
    readonly Dictionary<string,Session> sessions=games.ToDictionary(game=>game.Id,game=>new Session());
    GameLibrary library=new GameLibrary();
    Game selectedGame=games[0];
    Session gameSession {get{return sessions[selectedGame.Id];}}
    long gameMemory {get{return gameSession.Bytes;}}
    GameProfile gameProfile {
        get {
            GameProfile result;
            if(!library.Profiles.TryGetValue(selectedGame.Id,out result)||result==null)
                library.Profiles[selectedGame.Id]=result=new GameProfile();
            return result;
        }
        set{library.Profiles[selectedGame.Id]=value;}
    }
    static string profileFile {get{return Path.Combine(folder,"games-clean.json");}}
    void RestoreLibrary(string data,string legacy){
        library=data==null?new GameLibrary():json.Deserialize<GameLibrary>(data)??new GameLibrary();
        if(library.Profiles==null)library.Profiles=new Dictionary<string,GameProfile>();
        if(!library.Profiles.ContainsKey("delta")&&legacy!=null)
            library.Profiles["delta"]=json.Deserialize<GameProfile>(legacy)??new GameProfile();
        if(!games.Any(g=>g.Id==library.Last))library.Last=games[0].Id;
        ResolveGame();
    }
    void LoadGameProfile(){
        string legacy=Path.Combine(folder,"delta-clean.json");
        try{
            bool exists=File.Exists(profileFile);
            RestoreLibrary(exists?File.ReadAllText(profileFile):null,!exists&&File.Exists(legacy)?File.ReadAllText(legacy):null);
        }catch(Exception){library=new GameLibrary();ResolveGame();}
    }
    bool StoreGameProfile(){
        if(test)return true;
        try{
            string temp=profileFile+".tmp";
            File.WriteAllText(temp,json.Serialize(library));
            if(File.Exists(profileFile))File.Replace(temp,profileFile,null);
            else File.Move(temp,profileFile);
            return true;
        }catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    Game RunningGame(){
        Game best=null;
        foreach(var game in games)if(sessions[game.Id].Bytes>0&&
            (best==null||sessions[game.Id].Bytes>sessions[best.Id].Bytes))best=game;
        return best;
    }
    void ResolveGame(){
        selectedGame=(library.Auto?RunningGame():null)??games.FirstOrDefault(g=>g.Id==library.Last)??games[0];
    }
    bool ChooseGame(Game game){
        library.Auto=game==null;
        if(game!=null)library.Last=game.Id;
        ResolveGame();
        return StoreGameProfile();
    }
    bool RecordPeak(Game game){
        var session=sessions[game.Id];
        bool remember=session.Peak>=512*MiB&&session.Last-session.First>=30;
        if(remember){
            GameProfile profile;
            if(!library.Profiles.TryGetValue(game.Id,out profile)||profile==null)
                library.Profiles[game.Id]=profile=new GameProfile();
            profile.Peaks=new[]{session.Peak}.Concat(profile.Peaks??new long[0]).Take(3).ToArray();
        }
        session.Peak=0;
        return remember;
    }
    void SaveGamePeak(){
        bool changed=false;
        foreach(var game in games)changed|=RecordPeak(game);
        if(changed)StoreGameProfile();
    }
    // Several Unreal titles use the generic Client-Win64-Shipping filename.
    // Only count it as Wuthering Waves when its actual directory agrees.
    static long WutheringBytes(Group group){
        long result=0;
        foreach(int id in group.ids)using(var handle=OpenProcess(QueryLimited,false,id)){
            int length=1024;var file=new StringBuilder(length);
            if(handle.IsInvalid||!QueryFullProcessImageName(handle,0,file,ref length)||
                !Regex.IsMatch(file.ToString(),@"wuthering[ _-]?waves|鸣潮",RegexOptions.IgnoreCase))continue;
            try{using(var proc=System.Diagnostics.Process.GetProcessById(id))result+=proc.WorkingSet64;}
            catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        }
        return result;
    }
    void ObserveGames(Dictionary<string,Group> map,double now){
        // All games share the rank sample. An open cleanup sheet stays on its
        // chosen game until the player explicitly changes or refreshes it.
        bool changed=false;
        foreach(var game in games){
            var session=sessions[game.Id];
            long bytes=0;
            foreach(string name in game.Processes){
                Group app;
                if(map.TryGetValue(name,out app))bytes+=game.Id=="wuwa"?WutheringBytes(app):app.bytes;
            }
            session.Bytes=bytes;
            if(bytes>0){
                if(session.Peak==0)session.First=now;
                session.Peak=Math.Max(session.Peak,bytes);
                session.Last=now;
            }else if(session.Peak>0&&now-session.Last>=12)changed|=RecordPeak(game);
        }
        if(changed)StoreGameProfile();
    }
}
