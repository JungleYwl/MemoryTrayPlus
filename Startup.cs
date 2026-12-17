using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("MemoryTray Plus")]
[assembly: AssemblyProduct("MemoryTray Plus")]
[assembly: AssemblyDescription("Windows desktop and taskbar memory monitor")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: AssemblyInformationalVersion("1.1.0")]

partial class MemoryTray {
    static bool administrator;
    const string elevatedArg="--elevated";

    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool GetTokenInformation(IntPtr token,int info,out int value,int size,out int length);

    // Request the current user's highest available token. A standard account
    // should not silently switch to another user's profile or login settings.
    static bool HasAdminTokenAvailable(){
        using(var user=WindowsIdentity.GetCurrent()){
            int type,length;
            return GetTokenInformation(user.Token,18,out type,sizeof(int),out length)&&type==3;
        }
    }
    static bool AskAdministrator(IWin32Window owner){
        if(test||administrator)return false;
        try{
            using(var p=Process.Start(new ProcessStartInfo(Application.ExecutablePath,elevatedArg){
                Verb="runas",UseShellExecute=true,WorkingDirectory=Application.StartupPath
            }))return p!=null;
        }catch(Win32Exception e){
            if(e.NativeErrorCode!=1223)
                MessageBox.Show(owner,L("无法以管理员身份启动。监控将继续运行。\n")+e.Message,"MemoryTray Plus",MessageBoxButtons.OK,MessageBoxIcon.Information);
            return false;
        }
    }

    [STAThread]static void Main(string[] args){
        test=Array.IndexOf(args,"--test")>=0;
        minuteTest=Array.IndexOf(args,"--minute")>=0;
        bool handoff=args.Length==1&&args[0]==elevatedArg;
        using(var user=WindowsIdentity.GetCurrent())
            administrator=new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        if(handoff&&!administrator)return;
        // Matches Task Manager on this machine, including startup from a low-priority shell.
        using(var self=Process.GetCurrentProcess()){
            try{if(self.PriorityClass!=ProcessPriorityClass.Normal)self.PriorityClass=ProcessPriorityClass.Normal;}
            catch(Win32Exception){/* Keep the class assigned by Windows. */}
        }
        string name=@"Local\MemoryTrayPlus_41B59"+(test?"Test":"");
        Mutex guard;
        try{guard=new Mutex(false,name);}
        catch(UnauthorizedAccessException){return;} // Already running elevated.
        using(guard){
            // Only the approved replacement waits for the existing UI to exit.
            try{if(!guard.WaitOne(handoff?10000:0))return;}
            catch(AbandonedMutexException){/* A crashed instance released ownership. */}
            try{
                if(test){System.IO.File.WriteAllText(report,"");CheckHeat();}
                EnableDpi();Application.EnableVisualStyles();
                Options settings=null;
                if(!test){
                    try{
                        var reader=new System.Web.Script.Serialization.JavaScriptSerializer();
                        settings=reader.Deserialize<Options>(System.IO.File.ReadAllText(config));
                    }catch(Exception){ /* Missing or invalid settings use defaults. */ }
                    English=UseEnglish(settings==null?null:settings.Language,System.Globalization.CultureInfo.CurrentUICulture);
                    if(!administrator&&HasAdminTokenAvailable()&&AskAdministrator(null))return;
                }
                Application.Run(new MemoryTray(settings));
            }finally{guard.ReleaseMutex();}
        }
    }
}
