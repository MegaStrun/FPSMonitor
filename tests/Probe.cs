using System;
using System.Threading;
using System.Diagnostics;
using FPSMonitor;
class Probe {
 static int Main(string[] args) {
    using(var f=Process.Start(new ProcessStartInfo(args[0],"5800"){UseShellExecute=false,CreateNoWindow=true}))
    using(var c=new Capture(f.Id)){
        int count=0;
        for(int i=0;i<18;i++){
            Thread.Sleep(250);
            var r=c.Frames.Get(true);
            Console.WriteLine("{0} ms: {1:F1} FPS  {2:F2} ms  low {3:F1}  {4}",250*(i+1),r.Fps,r.Ms,r.Low,c.Error);
            if(r.Fps>5&&r.Fps<120)count++;
        }
        return count>=8?0:1;
    }
 }
}
