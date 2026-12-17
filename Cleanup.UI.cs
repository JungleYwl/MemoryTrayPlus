using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class MemoryTray {
    static string CountLabel(int count,string zh,string noun){
        return count+(English?" "+noun+(count==1?"":"s"):zh);
    }
    void DrawBudget(Graphics g,GameBudget budget){
        string game=gameMemory>0?L("游戏占用 ")+MB(gameMemory):L("游戏未启动");
        string peak=budget.Estimated?L("首次估算 ")+MB(budget.Peak):L("近期峰值 ")+MB(budget.Peak);
        T(g,game,24,64,151,12.5f,gameMemory>0?accent:sub);
        T(g,budget.Valid?peak:"",180,64,202,12.5f,sub);
        T(g,gameProfile.Defaults==null?L("按需推荐"):L("已存默认清单"),380,64,162,12,sub,false,1);
        if(!budget.Valid){
            T(g,L("暂时无法读取可用内存，仍可手动勾选。"),24,105,512,13,sub);return;
        }
        T(g,L("可用"),24,98,38,13,sub);
        T(g,MB(budget.Free),62,98,124,18,fg,true,0,true);
        T(g,L("目标预留  ")+MB(budget.Target),193,98,169,13,sub);
        T(g,budget.Need>0?L("还差 ")+MB(budget.Need):L("内存充足"),363,98,180,13,budget.Need>0?amber:accent,true,1);
        Box(g,border,24,117,518,4,2);
        Box(g,accent,24,117,518*Math.Min(1,(float)budget.Free/budget.Target),4,2);
    }
    static string CleanAction(CleanItem item){
        return !item.Online?L("未运行"):item.Plan.Background?L("强制结束"):L("正常关闭");
    }
    void DrawCleanItem(DrawItemEventArgs e,CleanItem item,bool recommended){
        var g=e.Graphics;var state=g.Save();
        g.TranslateTransform(0,e.Bounds.Y);Prepare(g,scale);
        if(item.Checked)Box(g,lift,0,2,509,40,8);
        Box(g,item.Checked?accent:sub,14,14,16,16,4);
        if(item.Checked){
            Line(g,surface,17.6f,22,21,25,1.7f);Line(g,surface,21,25,26,19,1.7f);
        }else Box(g,surface,15.4f,15.4f,13.2f,13.2f,3);
        if(item.Online)AppIcon(g,item.Plan.App,44,12,20);
        T(g,item.Name,75,22,150,13.5f,item.Online?fg:sub,false);
        if(recommended)T(g,L("推荐"),225,22,46,11.5f,accent,false,2);
        if(item.Online)T(g,CountLabel(item.Plan.App.ids.Count," 个进程","task"),272,22,66,11.5f,sub,false,2);
        T(g,CleanAction(item),342,22,66,12,item.Online&&item.Plan.Background?amber:sub,false,2);
        T(g,item.Online?MB(item.Bytes):"—",410,22,84,13,fg,true,1,true);
        g.Restore(state);
    }
    async Task OpenCleanup(Form owner=null){
        if(owner==null&&!BeginPage("cleanup"))return;
        ResolveGame();
        using(var f=Sheet(L("一键清理"),"",566,530))
        using(var tips=new ToolTip{AutoPopDelay=12000})
        using(var pulse=new Timer{Interval=2500}){
            var rows=Rows(f,185,522,220,44);
            rows.HighlightSelection=false;
            rows.AccessibleName=L("清理清单，按空格切换勾选");
            var items=new List<CleanItem>();
            var suggested=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string feedback="";
            var scan=System.Diagnostics.Stopwatch.StartNew();
            bool adaptive=gameProfile.Defaults==null;
            var drafts=new Dictionary<string,string[]>();
            SoftButton save=null,run=null,picker=null;
            Action redraw=()=>{
                int count=items.Count(i=>i.Online&&i.Checked);
                run.Enabled=count>0;
                run.BackColor=count==0?raised:accent;
                run.ForeColor=count==0?sub:primaryInk;
                save.Text=adaptive&&gameProfile.Defaults!=null?L("默认用推荐"):L("保存为默认");
                rows.Invalidate();f.Invalidate();
            };
            Action<string[]> select=files=>{
                adaptive=files==null;
                ApplyDefaults(items,files,CurrentBudget().Need);
                feedback=adaptive?L("已按当前缺口推荐，优先影音，其次浏览器。"):L("已载入自定义清单。未运行的应用不会启动。");
                redraw();
            };
            Action<bool> load=resolve=>{
                if(items.Count>0)drafts[selectedGame.Id]=adaptive?null:CheckedFiles(items);
                items=ScanCleanup(resolve);
                picker.Text=GameButtonText();
                string[] keep;
                if(!drafts.TryGetValue(selectedGame.Id,out keep))keep=gameProfile.Defaults;
                adaptive=keep==null;
                long need=CurrentBudget().Need;
                Suggest(items,need);
                suggested=new HashSet<string>(CheckedFiles(items),StringComparer.OrdinalIgnoreCase);
                ApplyDefaults(items,keep,need);
                items=items.OrderByDescending(i=>i.Checked).ThenByDescending(i=>suggested.Contains(i.File)).ThenByDescending(i=>i.Bytes).ToList();
                rows.BeginUpdate();rows.Items.Clear();rows.Items.AddRange(items.ToArray());
                if(items.Count==0)rows.Items.Add(L("暂无可清理的应用"));
                rows.EndUpdate();
                feedback="";redraw();
            };
            Action refresh=()=>load(false);
            Action<int> toggle=index=>{
                if(index<0||index>=items.Count)return;
                var item=items[index];
                item.Checked=!item.Checked;adaptive=false;feedback="";
                redraw();
            };
            rows.DrawItem+=(s,e)=>{
                if(e.Index<0||e.Index>=rows.Items.Count)return;
                if(e.Index>=items.Count){Prepare(e.Graphics,scale);T(e.Graphics,L("暂无可清理的应用"),0,22,522,13,sub,false,2);return;}
                DrawCleanItem(e,items[e.Index],suggested.Contains(items[e.Index].File));
            };
            rows.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)toggle(rows.IndexFromPoint(e.Location));};
            rows.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Space){toggle(rows.SelectedIndex);e.SuppressKeyPress=true;}};
            int hovered=-1;
            rows.MouseMove+=(s,e)=>{
                int idx=rows.IndexFromPoint(e.Location);
                if(idx==hovered)return;
                hovered=idx;
                tips.SetToolTip(rows,idx<0||idx>=items.Count?"":items[idx].File);
            };
            tips.SetToolTip(f,L("目标预留 = 游戏预计还会增加的内存 + 1 至 2 GiB 余量。\n未采到游戏时先估算，之后参考最近三次游戏和本次的峰值。"));
            f.Paint+=(s,e)=>{
                var g=e.Graphics;
                DrawBudget(g,CurrentBudget());
                T(g,L("清理清单"),24,157,115,14,fg,true);
                string line=feedback!=""?feedback:L("已排除游戏、反作弊和常用语音工具。勾选后可批量关闭。");
                T(g,line,24,427,518,12,sub);
                var chosen=items.Where(i=>i.Online&&i.Checked).ToArray();
                T(g,L("已选 ")+CountLabel(chosen.Length," 项","app"),24,475,222,14,fg,true);
                T(g,L("占用 ")+MB(chosen.Sum(i=>i.Bytes)),24,496,226,12.5f,sub);
                Line(g,border,24,449,542,449,.9f);
            };
            picker=ActionButton(f,GameButtonText(),154,16,244,async ()=>{
                pulse.Stop();
                try{
                    await PickGame(f,choice=>{
                        drafts[selectedGame.Id]=adaptive?null:CheckedFiles(items);
                        items=new List<CleanItem>();
                        bool stored=ChooseGame(choice);
                        load(true);
                        if(!stored)feedback=L("游戏已切换，但无法保存选择。");
                    });
                }finally{if(!f.IsDisposed)pulse.Start();}
            });
            picker.Symbol=Mark.Chevron;
            picker.AccessibleName=L("选择游戏");
            tips.SetToolTip(picker,L("切换游戏或自动识别。多款游戏同时运行时优先选择内存占用最高的游戏。"));
            QuietButton(f,L("刷新"),414,16,84,()=>load(true),Mark.Refresh).AccessibleName=L("刷新列表");
            QuietButton(f,L("按需推荐"),242,139,96,()=>{
                Suggest(items,CurrentBudget().Need);
                suggested=new HashSet<string>(CheckedFiles(items),StringComparer.OrdinalIgnoreCase);
                select(null);
            });
            QuietButton(f,L("我的默认"),344,139,96,()=>select(gameProfile.Defaults));
            QuietButton(f,L("清空勾选"),446,139,98,()=>{select(new string[0]);feedback="";});
            save=ActionButton(f,L("保存为默认"),270,466,129,()=>{
                string[] old=gameProfile.Defaults;
                gameProfile.Defaults=adaptive&&old!=null?null:CheckedFiles(items);
                if(StoreGameProfile()){
                    adaptive=gameProfile.Defaults==null;
                    refresh();
                    feedback=adaptive?L("已设为按需推荐，下次打开将重新计算。"):L("已保存 ")+gameProfile.Defaults.Length+L(" 项，下次打开时自动勾选。");
                }else{gameProfile.Defaults=old;feedback=L("清单未保存，请检查配置目录的写入权限。");}
                redraw();
            });
            run=ActionButton(f,L("一键清理"),409,466,135,async ()=>{
                var batch=items.Where(i=>i.Online&&i.Checked).ToList();
                if(batch.Count==0)return;
                pulse.Stop();
                try{
                    if(await ReviewCleanup(f,batch)&&!f.IsDisposed){
                        refresh();
                        feedback=L("清理请求已处理。应用可能需要你确认保存或退出。");
                        redraw();
                    }
                }finally{if(!f.IsDisposed)pulse.Start();}
            },true);
            pulse.Tick+=(s,e)=>{
                var budget=CurrentBudget();
                if(adaptive){
                    Suggest(items,budget.Need);
                    suggested=new HashSet<string>(CheckedFiles(items),StringComparer.OrdinalIgnoreCase);
                    redraw();
                }else f.Invalidate(new Rectangle(0,U(48),U(566),U(84)));
            };
            load(true);pulse.Start();
            Trace("Cleanup: "+items.Count+" apps in "+scan.ElapsedMilliseconds+" ms");
            await OpenSheet(f,"cleanup",owner);
            if(test){await PreviewCleanup(items);await PickGame(f,null);}
        }
    }

    async Task<bool> ReviewCleanup(Form owner,List<CleanItem> batch){
        int force=batch.Where(i=>i.Plan.Background).Sum(i=>i.Plan.Targets.Count);
        int height=188+Math.Min(6,batch.Count)*40;
        string heading=L("确认清理");
        using(var f=Sheet(heading,"",458,height,()=>heading))
        using(var tooltip=new ToolTip{AutoPopDelay=15000})
        using(var wait=new Timer{Interval=2000}){
            f.StartPosition=FormStartPosition.CenterParent;
            var list=Rows(f,86,414,height-188,40);
            int hover=-1;
            list.MouseMove+=(s,e)=>{
                int index=list.IndexFromPoint(e.Location);
                if(index==hover)return;
                hover=index;
                tooltip.SetToolTip(list,index<0||index>=batch.Count?"":batch[index].File+"\nPID  "+
                    String.Join(", ",batch[index].Plan.Targets.Select(t=>t.Id)));
            };
            string[] status=batch.Select(i=>CleanAction(i)).ToArray();
            bool done=false;
            string note=selectedGame.DisplayTitle+(English?"    "+CountLabel(batch.Count,"","app")+" • Save your work first.":"    将处理 "+batch.Count+" 个应用，请先保存工作。");
            string warning=force>0?ForceWarning(force):L("只请求正常关闭，不强行结束未响应的窗口。");
            f.Paint+=(s,e)=>{
                var g=e.Graphics;
                T(g,note,24,62,410,12.5f,sub);
                T(g,warning,24,height-82,410,12,force>0&&!done?amber:sub);
            };
            list.DrawItem+=(s,e)=>{
                if(e.Index<0||e.Index>=batch.Count)return;
                var i=batch[e.Index];var g=e.Graphics;var st=g.Save();
                g.TranslateTransform(0,e.Bounds.Y);Prepare(g,scale);
                AppIcon(g,i.Plan.App,12,10,20);
                T(g,i.Name,42,20,147,13,fg,false);
                T(g,CountLabel(i.Plan.Targets.Count,i.Plan.Background?" 个进程":" 个窗口",i.Plan.Background?"task":"window"),190,20,85,12,sub,false,1);
                T(g,status[e.Index],278,20,108,12.5f,i.Plan.Background&&!done?amber:sub,true,1);
                g.Restore(st);
            };
            list.Items.AddRange(batch.ToArray());
            var cancel=QuietButton(f,L("取消"),214,height-58,92,()=>f.Close());
            f.ActiveControl=cancel;f.CancelButton=cancel;
            Button submit=null;
            submit=ActionButton(f,force>0?L("确认并结束"):L("确认关闭"),316,height-58,120,()=>{
                if(done||test)return;
                done=true;submit.Visible=false;
                cancel.Text=L("完成");cancel.Left=U(344);
                long before=0;
                try{before=(long)Read().available;}catch(InvalidOperationException){}
                int sent=SendBatch(batch,status);
                heading=L("清理结果");
                f.Text=L("清理结果    ·    MemoryTray");
                note=L("已发送 ")+sent+L(" 个请求，正在核对退出情况…");
                warning=L("已变化或无法验证的进程会自动跳过。");
                list.Invalidate();f.Invalidate();
                wait.Tick+=(s,e)=>{
                    wait.Stop();
                    int exited=0;
                    for(int k=0;k<batch.Count;k++){
                        if(status[k]==L("已跳过"))continue;
                        bool gone=batch[k].Plan.Targets.All(t=>!StillRunning(t));
                        if(gone)exited++;
                        status[k]=gone?L("已退出"):L("仍在运行");
                    }
                    note=L("已退出 ")+exited+L(" 项，仍在运行或跳过 ")+(batch.Count-exited)+L(" 项。");
                    try{
                        long available=(long)Read().available;
                        warning=L("可用内存 ")+MB(available)+(before>0?L("    系统净变化 ")+Diff(available-before):"");
                    }catch(InvalidOperationException){warning=L("暂时无法读取可用内存。");}
                    list.Invalidate();f.Invalidate();
                };
                wait.Start();
            });
            submit.ForeColor=force>0?danger:accent;
            await OpenSheet(f,"cleanup-confirm",owner);
            return done;
        }
    }
    static int SendBatch(List<CleanItem> batch,string[] status){
        int sent=0;
        for(int k=0;k<batch.Count;k++){
            int count=0;
            TaskPlan plan=batch[k].Plan;
            // Never rebuild targets by name after review, or upgrade a normal close to a forced end.
            if(batch[k].Checked&&IsCleanable(plan)&&batch[k].File==plan.FileName)
                ApplyPlan(plan,out count);
            sent+=count;
            status[k]=count==0?L("已跳过"):count<plan.Targets.Count?L("部分已发送"):L("已发送请求");
        }
        return sent;
    }
    static bool StillRunning(TaskTarget target){
        using(var h=OpenProcess(QueryLimited|0x00100000,false,target.Id)){
            if(h.IsInvalid)return System.Runtime.InteropServices.Marshal.GetLastWin32Error()!=87;
            long created,exit,kernel,user;
            return !GetProcessTimes(h,out created,out exit,out kernel,out user)||created==target.Start&&WaitForSingleObject(h,0)!=0;
        }
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(Microsoft.Win32.SafeHandles.SafeProcessHandle handle,uint milliseconds);
    async Task PreviewCleanup(List<CleanItem> items){
        var sample=items.Where(i=>i.Online).Take(4).ToList();
        if(sample.Count>0)await ReviewCleanup(null,sample);
    }
}
