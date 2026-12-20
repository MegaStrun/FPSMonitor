using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace FPSMonitor {
    sealed class Reading {
        public double Fps, Ms, Low;
        public int Samples;
        public bool HasFrames {get{return Samples>=2;}}
    }

    // One watch per target, retained across a restart of its collector.
    sealed class CaptureWatch {
        const long ProbeMs=9000, RecoveryMs=15000;
        readonly long started;
        long? gapSince;
        bool confirmed, restarted;

        public CaptureWatch(long now){started=now;}
        public bool Confirmed {get{return confirmed;}}

        public bool ProbeExpired(long now,bool manual){
            return !manual&&!confirmed&&now-started>=ProbeMs;
        }

        public bool ShouldRestart(long now,bool hasFrames,bool exited){
            if(hasFrames){
                confirmed=true;
                gapSince=null;
                restarted=false;
                return false;
            }
            if(!confirmed||restarted)return false;
            if(!gapSince.HasValue)gapSince=now;
            if(!exited&&now-gapSince.Value<RecoveryMs)return false;
            // At most one retry per outage. A loading screen may legitimately last minutes.
            restarted=true;
            return true;
        }
    }

    // Input is PresentMon v1 stdout, measured in seconds and milliseconds, independent of pipe timing.
    sealed class Frames {
        struct Sample { public double T, Ms; }
        sealed class Chain {
            public Queue<Sample> Long = new Queue<Sample>(), Short = new Queue<Sample>();
            public double Sum,Last;
            public long Seen;
        }
        readonly Dictionary<string,Chain> chains = new Dictionary<string,Chain>();
        readonly int pid;
        int columns, id, swap, seconds, interval;
        public Frames(int target) { pid=target; }
        public void Line(string line) {
            if(String.IsNullOrEmpty(line))return;
            var a=line.Split(',');
            if(a[0]=="Application") {
                id=Array.IndexOf(a,"ProcessID");
                swap=Array.IndexOf(a,"SwapChainAddress");
                seconds=Array.IndexOf(a,"TimeInSeconds");
                interval=Array.FindIndex(a,x=>x.Equals("msBetweenPresents",StringComparison.OrdinalIgnoreCase));
                columns=Math.Min(Math.Min(id,swap),Math.Min(seconds,interval))>0?a.Length:0;
                return;
            }
            // Permit commas in the application name by counting columns from the right.
            int k=a.Length-columns,p;
            double t,ms;
            if(columns==0||k<0||!Int32.TryParse(a[k+id],out p)||p!=pid||
                !Double.TryParse(a[k+seconds],NumberStyles.Float,CultureInfo.InvariantCulture,out t)||
                !Double.TryParse(a[k+interval],NumberStyles.Float,CultureInfo.InvariantCulture,out ms)||
                !(ms>0 && ms<60000 && t>=0 && t<double.MaxValue))return;
            string key=a[k+swap];
            lock(chains) {
                Chain c;
                if(!chains.TryGetValue(key,out c)) {
                    if(chains.Count>=32)chains.Remove(chains.OrderBy(x=>x.Value.Seen).First().Key);
                    chains.Add(key,c=new Chain());
                }
                if(c.Last>t)return;
                c.Seen=Stopwatch.GetTimestamp();c.Last=t;
                var s=new Sample{T=t,Ms=ms};
                c.Long.Enqueue(s); c.Short.Enqueue(s); c.Sum+=ms;
                while(c.Long.Count>65536||t-c.Long.Peek().T>=30)c.Long.Dequeue();
                while(c.Short.Count>8192||t-c.Short.Peek().T>=1)c.Sum-=c.Short.Dequeue().Ms;
            }
        }
        public Reading Get(bool low) {
            double[] data=null;
            var r=new Reading();
            lock(chains){
                long now=Stopwatch.GetTimestamp();
                var best=chains.Values.Where(x=>now-x.Seen<Stopwatch.Frequency*2)
                    .OrderByDescending(x=>x.Short.Count).ThenByDescending(x=>x.Seen).FirstOrDefault();
                if(best==null||best.Short.Count<2||best.Sum<=0)return r;
                r.Samples=best.Short.Count;r.Ms=best.Sum/r.Samples;r.Fps=1000/r.Ms;
                if(low&&best.Long.Count>=100)data=best.Long.Select(x=>x.Ms).ToArray();
            }
            if(data!=null){
                Array.Sort(data);
                r.Low=1000/data.Skip(data.Length-(data.Length+99)/100).Average();
            }
            return r;
        }
    }

    sealed class Capture : IDisposable {
        public const string Hash="809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
        public readonly Frames Frames;
        public readonly int Pid;
        readonly string session="FPSMonitor-"+Guid.NewGuid().ToString("N");
        readonly Process child=new Process();
        volatile string error="";
        readonly System.Threading.Timer flush;
        public bool AccessDenied {
            get {return child.HasExited&&(child.ExitCode==6||error.IndexOf("access denied",StringComparison.OrdinalIgnoreCase)>=0);}
        }
        public string Error {
            get {
                if(!child.HasExited)return "";
                return AccessDenied ?
                    "采集权限不足，请查看「运行设置」" : "采集已结束 · 代码 "+child.ExitCode+" "+error;
            }
        }
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]
        static extern uint ControlTraceW(ulong handle,string name,IntPtr properties,uint code);
        // Operate only on this instance's random session. No other monitor is stopped or reconfigured.
        void Control(uint code) {
            const int n=4216;
            var b=new byte[n];Buffer.BlockCopy(BitConverter.GetBytes(n),0,b,0,4);
            var mem=Marshal.AllocHGlobal(n);
            try{Marshal.Copy(b,0,mem,n);ControlTraceW(0,session,mem,code);}
            finally{Marshal.FreeHGlobal(mem);}
        }
        public Capture(int pid) {
            Frames=new Frames(pid);Pid=pid;
            string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"engine\PresentMon.exe");
            using(var stream=File.OpenRead(file))
            using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=Hash)
                    throw new InvalidDataException("采集组件校验失败，请重新解压完整便携包");
                child.StartInfo=new ProcessStartInfo(file,"--session_name "+session+" --process_id "+pid+
                    " --output_stdout --no_console_stats --v1_metrics --no_track_display --no_track_input --no_track_gpu --terminate_on_proc_exit"){
                    CreateNoWindow=true, UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,
                    WorkingDirectory=Path.GetDirectoryName(file)};
                child.OutputDataReceived+=(s,e)=>Frames.Line(e.Data);
                child.ErrorDataReceived+=(s,e)=>{if(e.Data!=null&&e.Data.StartsWith("error:",StringComparison.OrdinalIgnoreCase))error=e.Data;};
                child.Start();
            }
            child.BeginOutputReadLine();child.BeginErrorReadLine();
            flush=new System.Threading.Timer(o=>Control(3),null,300,250);
        }
        public void Dispose() {
            flush.Dispose();
            try{
                if(!child.HasExited){
                    Control(1);
                    if(!child.WaitForExit(650)){child.Kill();child.WaitForExit(600);}
                }
            }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            finally {Control(1);child.Dispose();}
        }
    }
}
