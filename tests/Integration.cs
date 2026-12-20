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
            bool gapTest=Array.IndexOf(Environment.GetCommandLineArgs(),"--gap")>=0;
            var root=AppDomain.CurrentDomain.BaseDirectory;
            var path=Path.Combine(root,"Frames.exe");
            var settings=new Settings{Enabled=false,Key=0,Auto=gapTest};
            if(gapTest){
                // Use a recognized installation directory, without explicitly listing this game.
                var games=Directory.CreateDirectory(Path.Combine(root,"Games"));
                var target=Path.Combine(games.FullName,"Frames.exe");
                File.Copy(path,target,true);
                path=target;
            }else settings.Games.Add(path);
            settings.Write();
            string args=gapTest?"20000 offscreen gap":"7000 offscreen";
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset))
            using(var renderer=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
                var h=new IntPtr(long.Parse(renderer.StandardOutput.ReadLine()));
                var p=new Program(true,false,signal);
                p.tick.Stop();
                if(p.panel.Win.IsVisible)throw new Exception("startup not silent");
                Console.WriteLine("PASS silent startup");
                p.s.Enabled=true;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                int time=0;
                bool ok=false;
                Capture original=null;
                bool gapSeen=false;
                var duration=Stopwatch.StartNew();
                timer.Tick+=(o,e)=>{
                    time++;
                    try{p.UpdateForWindow(h);}
                    catch(Exception ex){
                        Console.WriteLine(ex.GetType().Name);
                        Console.WriteLine(ex.Message);
                        Console.WriteLine(ex.StackTrace);
                        timer.Stop();p.Quit();return;
                    }
                    if(gapTest){
                        // Keep the same foreground handle throughout the gap and recovery.
                        if(p.hud.IsVisible&&original==null&&!p.game.Explicit)original=p.capture;
                        if(original!=null){
                            if(original!=p.capture||!p.hud.IsVisible){
                                Console.WriteLine("FAIL lost capture or HUD after {0} ms",duration.ElapsedMilliseconds);
                                timer.Stop();p.Quit();return;
                            }
                            var label=((TextBlock)p.hud.Content).Text;
                            if(!gapSeen&&label.StartsWith("FPS  —")){
                                Console.WriteLine("PASS expired values replaced after {0} ms",duration.ElapsedMilliseconds);
                                gapSeen=true;
                            }else if(gapSeen&&label.StartsWith("FPS  ")&&!label.StartsWith("FPS  —")&&original.Frames.Get(false).Samples>=2){
                                Console.WriteLine("PASS resumed without changing focus after {0} ms",duration.ElapsedMilliseconds);
                                ok=true;timer.Stop();p.Quit();return;
                            }
                        }
                        if(duration.ElapsedMilliseconds>19000){timer.Stop();p.Quit();}
                        return;
                    }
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
                Console.WriteLine(ok?(gapTest?"PASS auto-detected frame gap":"PASS real ETW, offscreen overlay, focus loss and stop"):"FAIL");
                return ok?0:1;
            }
        }
    }
    class IntegrationTest {
        [STAThread]static int Main(){return Program.Integration();}
    }
}
