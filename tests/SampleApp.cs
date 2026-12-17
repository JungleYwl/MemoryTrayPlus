using System;
using System.Threading;
using System.Windows.Forms;
class SampleApp {
    [STAThread] static void Main(string[] args){
        if(args.Length==0){Thread.Sleep(25000);return;}
        using(var form=new Form{ShowInTaskbar=args[0]=="window",Opacity=.01,Text="MemoryTray Test App",Width=110,Height=40})
        using(var stop=new System.Windows.Forms.Timer{Interval=20000}){
            stop.Tick+=(s,e)=>form.Close();stop.Start();Application.Run(form);
        }
    }
}
