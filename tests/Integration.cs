using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Threading;
namespace FPSMonitor {
    sealed partial class Program {
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Game.Rect r);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int WindowBits(IntPtr h,int index);
        [STAThread]public static int Integration(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Frames.exe");
            new Settings{Enabled=false,Key=0,Auto=false,Games={path}}.Write();
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var renderer=Process.Start(new ProcessStartInfo(path,"7000 offscreen"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
                var h=new IntPtr(long.Parse(renderer.StandardOutput.ReadLine()));
                var p=new Program(true,false,signal);
                p.tick.Stop();
                if(p.panel.Win.IsVisible)throw new Exception("startup not silent");
                Console.WriteLine("PASS silent startup");
                p.s.Enabled=true;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                int time=0;
                bool ok=false;
                timer.Tick+=(o,e)=>{
                    time++;
                    try{p.UpdateForWindow(h);}
                    catch(Exception ex){
                        Console.WriteLine(ex.GetType().Name);
                        Console.WriteLine(ex.Message);
                        Console.WriteLine(ex.StackTrace);
                        timer.Stop();p.Quit();return;
                    }
                    Console.WriteLine("{0} {1} {2}",time,h,p.panel.Find<TextBlock>("Status").Text);
                    if(p.hud.IsVisible&&time>7){
                        var overlay=new WindowInteropHelper(p.hud).Handle;
                        Game.Rect r;GetWindowRect(overlay,out r);
                        double gap=p.game.Area.R-r.R;
                        Console.WriteLine("bounds = {0}x{1}, right gap={2} style={3:x}",r.R-r.L,r.B-r.T,gap,WindowBits(overlay,-20));
                        ok=gap>=10&&gap<80&&r.R-r.L>80&&r.B-r.T>10&&(WindowBits(overlay,-20)&0x80800a0)==0x80800a0;
                        p.UpdateForWindow(IntPtr.Zero);
                        ok=ok&&!p.hud.IsVisible;
                        p.s.Enabled=false;p.UpdateForWindow(h);
                        ok=ok&&p.capture==null;
                        timer.Stop();p.Quit();
                    }
                    if(time>=21){timer.Stop();p.Quit();}
                };
                timer.Start();app.Run();renderer.WaitForExit(8000);
                Console.WriteLine(ok?"PASS real ETW, offscreen overlay, focus loss and stop":"FAIL");
                return ok?0:1;
            }
        }
    }
    class IntegrationTest {
        [STAThread]static int Main(){return Program.Integration();}
    }
}
