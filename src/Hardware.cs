using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace FPSMonitor {
    sealed class Hardware : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct Memory {public uint Size,Load; public ulong Total,Available,Page,FreePage,Virtual,FreeVirtual,Extra;}
        [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Memory mem);
        [DllImport("kernel32.dll")]static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhOpenQueryW(string file,IntPtr data,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr data,out IntPtr counter);
        [DllImport("pdh.dll")]static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")]static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)]static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint bytes,ref uint count,IntPtr items);
        [StructLayout(LayoutKind.Sequential)]struct Item {public IntPtr Name; public uint Status; public double Value;}
        [StructLayout(LayoutKind.Sequential)]struct Adapter {public ulong Luid;public uint Handle;}
        [StructLayout(LayoutKind.Sequential)]struct Info {public uint Handle,Type;public IntPtr Data; public uint Length;}
        [DllImport("gdi32.dll")]static extern int D3DKMTOpenAdapterFromLuid(ref Adapter a);
        [DllImport("gdi32.dll")]static extern int D3DKMTQueryAdapterInfo(ref Info i);
        [DllImport("gdi32.dll")]static extern int D3DKMTCloseAdapter(ref uint handle);
        IntPtr query,engines,vram;
        ulong prevTotal,prevIdle;
        public double Cpu=-1,Ram=-1,Load=-1,Vram=-1,Temp=-1;
        int mask;
        public void Dispose(){
            if(query!=IntPtr.Zero)PdhCloseQuery(query);
            query=engines=vram=IntPtr.Zero;
            mask=0;
        }
        static IEnumerable<KeyValuePair<string,double>> Read(IntPtr counter){
            if(counter==IntPtr.Zero)yield break;
            uint size=0,count=0;
            const uint format=0x200|0x8000;
            PdhGetFormattedCounterArrayW(counter,format,ref size,ref count,IntPtr.Zero);
            if(size==0||size>16777216)yield break;
            var p=Marshal.AllocHGlobal((int)size);
            try {
                if(PdhGetFormattedCounterArrayW(counter,format,ref size,ref count,p)!=0)yield break;
                int stride=Marshal.SizeOf(typeof(Item));
                for(int j=0;j<count;j++){
                    Item v=(Item)Marshal.PtrToStructure(IntPtr.Add(p,j*stride),typeof(Item));
                    if(v.Status<=1&&v.Name!=IntPtr.Zero)yield return new KeyValuePair<string,double>(Marshal.PtrToStringUni(v.Name),v.Value);
                }
            }finally{Marshal.FreeHGlobal(p);}
        }
        static double Temperature(string key){
            var match=Regex.Match(key,@"luid_0x([a-f0-9]{8})_0x([a-f0-9]{8})",RegexOptions.IgnoreCase);
            if(!match.Success)return -1;
            var a=new Adapter{Luid=Convert.ToUInt64(match.Groups[1].Value+match.Groups[2].Value,16)};
            if(D3DKMTOpenAdapterFromLuid(ref a)!=0)return -1;
            // WDK D3DKMT_ADAPTER_PERFDATA on x64, physical adapter 0, temperature in tenths of a degree.
            var i=new Info{Handle=a.Handle,Type=62,Length=64,Data=Marshal.AllocHGlobal(64)};
            try {
                Marshal.Copy(new byte[64],0,i.Data,64);
                if(D3DKMTQueryAdapterInfo(ref i)!=0)return -1;
                int t=Marshal.ReadInt32(i.Data,56);
                return t>0&&t<1500?t/10.0:-1;
            }finally{Marshal.FreeHGlobal(i.Data);D3DKMTCloseAdapter(ref a.Handle);}
        }
        public void Update(List<int> enabled,int pid){
            ulong idle,k,u;
            if(enabled.Contains(6)&&GetSystemTimes(out idle,out k,out u)){
                ulong total=k+u;
                if(prevTotal>0&&total>prevTotal)Cpu=Math.Max(0,100-100.0*(idle-prevIdle)/(total-prevTotal));
                prevTotal=total;prevIdle=idle;
            }else {prevTotal=0;Cpu=-1;}
            if(enabled.Contains(7)){
                var m=new Memory{Size=(uint)Marshal.SizeOf(typeof(Memory))};
                Ram=GlobalMemoryStatusEx(ref m)?(m.Total-m.Available)/1073741824.0:-1;
            }
            int need=(enabled.Contains(3)||enabled.Contains(4)?1:0)|(enabled.Contains(5)||enabled.Contains(4)?2:0);
            if(need!=mask){
                Dispose();mask=need;
                if(need>0&&PdhOpenQueryW(null,IntPtr.Zero,out query)==0){
                    if((need&1)!=0)PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",IntPtr.Zero,out engines);
                    if((need&2)!=0)PdhAddEnglishCounterW(query,@"\GPU Adapter Memory(*)\Dedicated Usage",IntPtr.Zero,out vram);
                }
            }
            Load=Vram=Temp=-1;
            if(query==IntPtr.Zero||PdhCollectQueryData(query)!=0)return;
            var target="pid_"+pid+"_";
            var peak=Read(engines).Where(x=>x.Key.StartsWith(target,StringComparison.OrdinalIgnoreCase))
                                  .OrderByDescending(x=>x.Value).FirstOrDefault();
            if(peak.Key!=null)Load=Math.Max(0,Math.Min(100,peak.Value));
            var memory=Read(vram).OrderByDescending(x=>peak.Key!=null&&peak.Key.Contains(x.Key)).ThenByDescending(x=>x.Value).FirstOrDefault();
            if(memory.Key!=null)Vram=memory.Value/1073741824.0;
            if(enabled.Contains(4))Temp=Temperature(peak.Key??memory.Key??"");
        }
    }
}
