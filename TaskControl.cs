using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

partial class MemoryTray {
    const uint QueryLimited=0x1000, EndProcess=1, TokenQuery=8;
    const int ProtectionLevelInfo=7;
    const uint NoProtection=0xfffffffe;
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll")]
    static extern bool GetProcessTimes(SafeProcessHandle process,out long created,out long exit,out long kernel,out long user);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process,int flags,StringBuilder name,ref int length);
    [DllImport("kernel32.dll")]
    static extern bool IsProcessCritical(SafeProcessHandle process,out bool critical);
    [DllImport("kernel32.dll")]
    static extern bool GetProcessInformation(SafeProcessHandle process,int kind,out uint protection,int size);
    [DllImport("advapi32.dll")]
    static extern bool OpenProcessToken(SafeProcessHandle process,uint access,out SafeAccessTokenHandle token);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool TerminateProcess(SafeProcessHandle process,uint exitCode);
    [DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr window,out int id);
    [DllImport("user32.dll")]
    static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool PostMessage(IntPtr window,uint msg,IntPtr w,IntPtr l);

    delegate bool WindowVisitor(IntPtr window,IntPtr context);
    [DllImport("user32.dll")]
    static extern bool EnumWindows(WindowVisitor visitor,IntPtr context);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetWindowTextLength(IntPtr window);

    // WinForms may assign a hidden owner to a perfectly visible utility window.
    // MainWindowHandle excludes owned windows, so also look for titled ones.
    static IntPtr FindAppWindow(Process proc){
        IntPtr window=proc.MainWindowHandle;
        if(window!=IntPtr.Zero)return window;
        bool complete=EnumWindows(delegate(IntPtr candidate,IntPtr data){
            int pid;
            if(!IsWindowVisible(candidate)||GetWindowThreadProcessId(candidate,out pid)==0||
               pid!=proc.Id||GetWindowTextLength(candidate)==0)return true;
            window=candidate;
            return false;
        },IntPtr.Zero);
        if(!complete&&window==IntPtr.Zero)throw new Win32Exception();
        return window;
    }

    // Collect identity together with CPU time only while the ranking is visible.
    static bool ReadRankTimes(Group group,int id,out double seconds){
        seconds=0;
        using(var handle=OpenProcess(QueryLimited,false,id)){
            long stamp,exit,kernel,user;
            if(handle.IsInvalid||!GetProcessTimes(handle,out stamp,out exit,out kernel,out user))return false;
            if(group.started==null)group.started=new Dictionary<int,long>();
            group.started[id]=stamp;
            seconds=(kernel+user)/10000000.0;
            return true;
        }
    }

    sealed class TaskTarget {
        public int Id;
        public long Start;
        public string Path;
        public IntPtr Window;
    }
    sealed class TaskPlan {
        public Group App;
        public readonly List<TaskTarget> Targets=new List<TaskTarget>();
        public string Error;
        public bool Background {get{return Targets.Count>0&&Targets[0].Window==IntPtr.Zero;}}
        public string FileName {get{return Targets[0].Path;}}
    }

    static string changedTask {get{return L("进程已退出或发生变化，请重新选择。");}}
    static string protectedTask {get{return L("仅可关闭当前账户的普通应用。系统和受保护进程请在任务管理器中查看。");}}
    static string busyTask {get{return L("应用正在等待操作，请先处理它的对话框。");}}
    static string DeniedTask {
        get{return !administrator&&HasAdminTokenAvailable()?L("权限不足，可点右上角「以管理员运行」后重试。"):
                L("Windows 拒绝了操作，请在任务管理器中查看。");}
    }
    static bool SameUser(SafeProcessHandle handle){
        SafeAccessTokenHandle token;
        if(!OpenProcessToken(handle,TokenQuery,out token))return false;
        using(token)
        using(var other=new WindowsIdentity(token.DangerousGetHandle()))
        using(var currentUser=WindowsIdentity.GetCurrent())
            return currentUser.User!=null&&currentUser.User.Equals(other.User);
    }

    // Use the same handle to check the snapshot and perform a confirmed end.
    // No name-based termination, no process trees, no retry with wider rights.
    static string InspectTask(Group app,int id,SafeProcessHandle handle,out TaskTarget target){
        target=null;
        long expected,created,exit,kernel,user;
        if(id<=4)return protectedTask;
        if(handle.IsInvalid)return Marshal.GetLastWin32Error()==87?changedTask:DeniedTask;
        if(app.started==null||!app.started.TryGetValue(id,out expected))return DeniedTask;
        if(!GetProcessTimes(handle,out created,out exit,out kernel,out user)||expected!=created)return changedTask;
        try{
            using(var self=Process.GetCurrentProcess())
            using(var proc=Process.GetProcessById(id)){
                if(id==self.Id)return L("请从托盘菜单选择「退出」来关闭 MemoryTray。");
                if(proc.SessionId!=self.SessionId)return protectedTask;
                bool critical;uint protection;
                if(!IsProcessCritical(handle,out critical)||critical||
                   !GetProcessInformation(handle,ProtectionLevelInfo,out protection,sizeof(uint))||
                   protection!=NoProtection||!SameUser(handle))return protectedTask;
                var path=new StringBuilder(32768);
                int size=path.Capacity;
                if(!QueryFullProcessImageName(handle,0,path,ref size))return DeniedTask;
                string file=path.ToString();
                if(!String.Equals(proc.ProcessName,app.name,StringComparison.OrdinalIgnoreCase))return changedTask;
                string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows)+Path.DirectorySeparatorChar;
                if(file.StartsWith(windows,StringComparison.OrdinalIgnoreCase)||
                   file.StartsWith(@"\\",StringComparison.Ordinal)||!Path.IsPathRooted(file)||
                   String.Equals(file,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
                    return protectedTask;
                IntPtr main=FindAppWindow(proc);
                if(main!=IntPtr.Zero){
                    int owner;
                    if(GetWindowThreadProcessId(main,out owner)==0||owner!=id||!IsWindowVisible(main))return changedTask;
                    if(!IsWindowEnabled(main))return busyTask;
                }
                target=new TaskTarget{Id=id,Start=created,Path=file,Window=main};
                return null;
            }
        }catch(ArgumentException){return changedTask;}
        catch(InvalidOperationException){return changedTask;}
        catch(Win32Exception){return DeniedTask;}
        catch(EntryPointNotFoundException){return protectedTask;}
    }

    static TaskPlan PlanTasks(Group app){
        var plan=new TaskPlan{App=app};
        foreach(int id in app.ids){
            TaskTarget item;
            using(var handle=OpenProcess(QueryLimited,false,id))
                plan.Error=InspectTask(app,id,handle,out item);
            if(plan.Error!=null)return plan;
            if(plan.Targets.Count!=0&&!String.Equals(plan.FileName,item.Path,StringComparison.OrdinalIgnoreCase)){
                plan.Error=L("同名进程来自不同文件，请在任务管理器中按 PID 分别处理。");
                return plan;
            }
            plan.Targets.Add(item);
        }
        if(plan.Targets.Count==0)plan.Error=changedTask;
        // Never force-stop background helpers belonging to a windowed application.
        if(plan.Targets.Any(t=>t.Window!=IntPtr.Zero))plan.Targets.RemoveAll(t=>t.Window==IntPtr.Zero);
        return plan;
    }
    static string ApplyPlan(TaskPlan plan){
        int sent;
        return ApplyPlan(plan,out sent);
    }
    static string ApplyPlan(TaskPlan plan,out int sent){
        sent=0;
        if(plan.Error!=null)return plan.Error;
        string problem=null;
        foreach(var selected in plan.Targets){
            uint rights=QueryLimited|(plan.Background?EndProcess:0);
            using(var handle=OpenProcess(rights,false,selected.Id)){
                TaskTarget live;
                problem=InspectTask(plan.App,selected.Id,handle,out live);
                if(problem!=null)break;
                if(live.Start!=selected.Start||live.Path!=selected.Path||live.Window!=selected.Window){
                    problem=changedTask;break;
                }
                bool ok=plan.Background?TerminateProcess(handle,1):PostMessage(live.Window,0x0010,IntPtr.Zero,IntPtr.Zero);
                if(!ok){
                    problem=Marshal.GetLastWin32Error()==5?DeniedTask:changedTask;
                    break;
                }
                sent++;
            }
        }
        if(sent==0)return problem??changedTask;
        string result=plan.Background?L("已请求结束 ")+sent+L(" 个后台进程。"):L("已请求关闭 ")+sent+L(" 个窗口，请留意保存提示。");
        return problem==null?result:L("已发送 ")+sent+L(" 个请求，其余未处理。")+problem;
    }

    static string CompactFileName(string path){
        if(path.Length<=45)return path;
        return Path.GetPathRoot(path)+"…\\"+Path.GetFileName(path);
    }
    static string ForceWarning(int count){
        return English?"Force quit "+CountLabel(count,"","task")+". Unsaved work may be lost.":
            "将强制结束 "+count+" 个后台进程，未保存的数据可能丢失。";
    }
    async Task<bool> ConfirmTasks(Form owner,TaskPlan plan){
        bool force=plan.Background;
        int count=plan.Targets.Count;
        string title=force?L("结束后台任务？"):L("关闭应用？");
        string note=force?ForceWarning(count):
                           L("将请求应用正常关闭。请先保存工作，留意应用的保存提示。");
        using(var dialog=Sheet(title,note,458,234)){
            dialog.StartPosition=FormStartPosition.CenterParent;
            string ids=String.Join(", ",plan.Targets.Select(t=>t.Id));
            string action=force?L("强制结束"):L("请求关闭");
            var back=ActionButton(dialog,L("取消"),226,178,90,()=>dialog.Close());
            var confirm=ActionButton(dialog,action,326,178,110,()=>{dialog.DialogResult=DialogResult.Yes;dialog.Close();});
            confirm.ForeColor=force?danger:accent;
            dialog.CancelButton=back;
            dialog.ActiveControl=back;
            dialog.AccessibleDescription=plan.App.name+" "+note+" "+plan.FileName+" PID "+ids;
            dialog.Paint+=(s,e)=>{
                var g=e.Graphics;
                Box(g,raised,22,87,414,73,11);
                AppIcon(g,plan.App,36,108,30);
                T(g,plan.App.name,79,109,229,15,fg,true);
                T(g,CountLabel(count,force?" 个后台进程":" 个主窗口",force?"task":"window"),308,109,113,12,force?danger:sub,true,1);
                T(g,CompactFileName(plan.FileName),79,135,341,12,sub);
                T(g,"PID  "+ids,24,196,192,12,sub,false,0,true);
            };
            using(var details=new ToolTip{AutoPopDelay=15000}){
                details.SetToolTip(dialog,plan.FileName+"\nPID  "+ids);
                return await OpenSheet(dialog,force?"end-background":"close-window",owner)==DialogResult.Yes;
            }
        }
    }
}
