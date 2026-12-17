using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Microsoft.Win32.SafeHandles;

partial class MemoryTray {
    // IOCTL_STORAGE_QUERY_PROPERTY, device protocol-specific NVMe SMART log (read only).
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,byte[] input,int inputLen,
        [Out]byte[] output,int outputLen,out int length,IntPtr overlapped);
    static double DiskDegrees(){
        try{
            using(var h=CreateFile(@"\\.\PhysicalDrive0",0,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                if(h.IsInvalid)return 0;
                // STORAGE_PROPERTY_QUERY followed by STORAGE_PROTOCOL_SPECIFIC_DATA.
                byte[] request=new byte[560],reply=new byte[560];
                int[] fields={50,0,3,2,2,0,40,512};
                Buffer.BlockCopy(fields,0,request,0,fields.Length*4);
                int bytes;
                if(!DeviceIoControl(h,0x2d1400,request,request.Length,reply,reply.Length,out bytes,IntPtr.Zero)
                   ||bytes<51||BitConverter.ToInt32(reply,8)!=3||BitConverter.ToInt32(reply,12)!=2)return 0;
                int offset=BitConverter.ToInt32(reply,24);
                if(offset<40||offset>bytes-11||BitConverter.ToInt32(reply,28)<3)return 0;
                int kelvin=BitConverter.ToUInt16(reply,8+offset+1);
                return kelvin>=274&&kelvin<=398?kelvin-273:0;
            }
        }catch{return 0;}
    }
    sealed class Reading {
        public string Key,Label;
        public double Value;
        public Reading(string id,string name,double c){Key=id;Label=name;Value=Math.Round(c,1);}
        public string Degrees {get{return Value.ToString("0.#")+"°C";}}
    }
    sealed class Trend {
        public Reading Source;
        public double When,Coverage;
        public double? Delta;
        public string Change{
            get{
                if(Source==null)return L("暂无读数");
                if(!Delta.HasValue)return L("采样中");
                if(Delta==0)return L("持平");
                return (Delta>0?L("升高 "):L("下降 "))+Math.Abs(Delta.Value).ToString("0.#")+"°C";
            }
        }
        public string Summary {get{return Source==null?L("温度暂无读数"):L(Source.Label)+" "+Source.Degrees+L("  近1分钟 ")+Change;}}
    }
    sealed class ThermalWindow {
        readonly Queue<Trend> last=new Queue<Trend>();
        Trend previous;
        public Trend Add(Reading reading,double now){
            if(previous!=null&&(reading==null||previous.Source==null||reading.Key!=previous.Source.Key||
                now-previous.When>15||now<=previous.When))last.Clear();
            var result=new Trend{Source=reading,When=now};
            previous=result;
            if(reading==null)return result;
            last.Enqueue(result);
            while(last.Count>1&&last.ElementAt(1).When<=now-60)last.Dequeue();
            // Keep the nearest of the two observations bracketing t-60.
            result.Coverage=now-last.Peek().When;
            if(result.Coverage>=60){
                Trend baseline=last.OrderBy(item=>Math.Abs(now-60-item.When)).First();
                result.Delta=Math.Round(reading.Value-baseline.Source.Value,1);
            }
            return result;
        }
    }
    readonly ThermalWindow temperatures=new ThermalWindow();
    volatile Trend latest=new Trend();
    Trend CurrentHeat(){
        var value=latest;
        return clock.Elapsed.TotalSeconds-value.When<=16?value:new Trend();
    }
    Reading Probe(Extra extra){
        Reading cpuHeat=null,gpuHeat=null,zone=null;
        foreach(var source in new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}){
            Query(source,"SELECT * FROM Sensor WHERE SensorType='Temperature'",m=>{
                double degrees=Num(m,"Value");
                if(!(degrees>0&&degrees<130))return;
                string id=Convert.ToString(m["Identifier"]).ToLowerInvariant();
                string name=Convert.ToString(m["Name"]).ToLowerInvariant();
                if(id.Contains("cpu")&&(name.Contains("package")||name.Contains("core")||name.Contains("tctl")||name.Contains("tdie"))){
                    bool pkg=name.Contains("package")||name.Contains("tctl")||name.Contains("tdie");
                    if(cpuHeat==null||(pkg&&cpuHeat.Label!="CPU")||(!pkg&&cpuHeat.Label!="CPU"&&degrees>cpuHeat.Value))
                        cpuHeat=new Reading(source+(pkg?id:":core-max"),pkg?"CPU":"CPU 核心峰值",degrees);
                }
                if(id.Contains("gpu")&&(gpuHeat==null||name.Contains("gpu core")))
                    gpuHeat=new Reading(source+id,"GPU",degrees);
            });
            if(cpuHeat!=null&&gpuHeat!=null)break;
        }
        extra.temp=(cpuHeat==null?"—":cpuHeat.Degrees)+" / "+(gpuHeat==null?"—":gpuHeat.Degrees);
        if(cpuHeat!=null)return cpuHeat;
        if(gpuHeat!=null)return gpuHeat;
        Query(@"root\wmi","SELECT * FROM MSAcpi_ThermalZoneTemperature",m=>{
            double c=Num(m,"CurrentTemperature")/10-273.15;
            if(c>0&&c<125&&(zone==null||c>zone.Value))
                zone=new Reading("zone:"+Convert.ToString(m["InstanceName"]),"系统热区",c);
        });
        if(zone!=null)return zone;
        double disk=DiskDegrees();
        return disk>0?new Reading("nvme:0","硬盘",disk):null;
    }
    static void CheckHeat(){
        var series=new ThermalWindow();
        var baseline=new Reading("cpu","CPU",42);
        for(int s=0;s<60;s+=5)if(series.Add(baseline,s).Delta.HasValue)throw new Exception("warmup");
        if(series.Add(new Reading("cpu","CPU",45),60).Delta!=3||
           series.Add(new Reading("cpu","CPU",40),65).Delta!=-2||
           series.Add(baseline,70).Delta!=0||
           series.Add(new Reading("disk","硬盘",49),75).Delta.HasValue||
           series.Add(baseline,140).Delta.HasValue||
           series.Add(null,145).Source!=null)throw new Exception("temperature change");
        Trace("Temperature tests passed");
    }
}
