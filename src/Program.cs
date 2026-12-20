using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace FPSMonitor {
    sealed partial class Program {
        [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
        public static readonly Drawing.Icon Icon=Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
        readonly Settings s;
        readonly PanelUI panel;
        readonly Hud hud=new Hud();
        readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
        readonly Hardware hw=new Hardware();
        readonly Stopwatch clock=Stopwatch.StartNew();
        System.Threading.Tasks.Task cleanup;
        readonly DispatcherTimer tick=new DispatcherTimer();
        readonly IntPtr hwnd;
        int hotkey=-1;
        bool hidden,quitting;
        Capture capture;
        CaptureWatch watch;
        Game game;
        IntPtr last,failed;
        long nextHardware,retry,lastFront;
        string failure="";
        void Open(){
            panel.Win.Show();panel.Win.WindowState=WindowState.Normal;panel.Win.Activate();
        }
        void Quit(){if(!quitting){quitting=true;Application.Current.Shutdown();}}
        void Refresh(){
            if(hotkey!=s.Key){
                UnregisterHotKey(hwnd,1);hotkey=s.Key;
                var key=panel.Find<ComboBox>("Key");
                bool ok=hotkey==0||RegisterHotKey(hwnd,1,0x4003,(uint)(0x77+hotkey));
                key.ToolTip=ok?null:"快捷键已被占用";
                if(!ok)panel.Notice("快捷键已被占用，请重新选择",true);
            }
            hidden=false;failed=IntPtr.Zero;last=IntPtr.Zero;retry=0;
            if(capture!=null&&(!s.Enabled||s.Items.Count==0||!game.Matches(s)))Stop();
            Update();
        }
        IntPtr Hook(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
            if(msg==0x312&&w.ToInt32()==1){
                hidden=!hidden;
                if(hidden)hud.Hide();
                handled=true;
            }
            return IntPtr.Zero;
        }
        void Stop(){
            hud.Hide();hw.Dispose();
            watch=null;
            ReleaseCollector();
        }
        void ReleaseCollector(){
            var old=capture;capture=null;
            if(old!=null)cleanup=System.Threading.Tasks.Task.Run(()=>old.Dispose());
        }
        bool StartCollector(long now){
            try{capture=new Capture(game.Pid);nextHardware=0;return true;}
            catch(Exception e){Fail("采集失败 · "+e.Message,now);return false;}
        }
        void Fail(string message,long now){
            Stop();failed=game.Window;retry=now+30000;failure=message;panel.Status(message);
        }
        void Update(){UpdateForWindow(Game.GetForegroundWindow());}
        void UpdateForWindow(IntPtr fg){
            var now=clock.ElapsedMilliseconds;
            tick.Interval=TimeSpan.FromMilliseconds(capture==null?600:250);
            if(!s.Enabled||s.Items.Count==0){
                if(capture!=null)Stop();
                panel.Status(s.Enabled?"未选择显示项目":"监控已暂停");return;
            }
            if(capture!=null&&!game.Valid()){Stop();last=IntPtr.Zero;}
            if(fg!=last){last=fg;lastFront=now;failed=IntPtr.Zero;}
            if(capture==null||fg!=game.Window){
                if(s.HideBackground)hud.Hide();
                if(fg==IntPtr.Zero&&capture!=null&&s.HideBackground&&now-lastFront>=1200)Stop();
                if(fg!=IntPtr.Zero&&(failed!=fg||now>=retry)){
                    var candidate=new Game(fg);
                    if(candidate.Matches(s)){
                        if(capture==null||candidate.Pid!=capture.Pid){
                            Stop();game=candidate;
                            if(!StartCollector(now))return;
                            watch=new CaptureWatch(now);
                        }else game=candidate;
                    }else if(capture!=null&&s.HideBackground&&now-lastFront>=1200)Stop();
                }
            }
            if(capture==null){panel.Status(failed==fg&&failed!=IntPtr.Zero?failure:"等待游戏进入前台");return;}
            if(fg!=game.Window&&s.HideBackground)return;
            string error=capture.Error;
            bool exited=error.Length!=0;
            var data=exited?new Reading():capture.Frames.Get(s.Items.Contains(2));
            if(exited&&capture.AccessDenied){Fail(error,now);return;}
            if(watch.ShouldRestart(now,data.HasFrames,exited)){
                ReleaseCollector();
                if(!StartCollector(now))return;
            }else if(exited){Fail(error,now);return;}
            if(!watch.Confirmed){
                hud.Hide();panel.Status("等待帧数据 · "+game.Name);
                if(watch.ProbeExpired(now,game.Explicit))Fail("未检测到持续渲染 · "+game.Name,now);
                return;
            }
            if(now>=nextHardware){
                try{hw.Update(s.Items,game.Pid);}
                catch(Exception){hw.Dispose();}
                nextHardware=now+1000;
            }
            panel.Status((hidden?"信息条已隐藏 · ":data.HasFrames?"正在监控 · ":"等待帧数据 · ")+game.Name);
            if(!hidden)hud.Draw(s.Text(data,hw),game.Area,s);
        }
        Program(bool startup,bool silent,EventWaitHandle signal){
            string warning;s=Settings.Read(out warning);panel=new PanelUI(s);
            hwnd=new WindowInteropHelper(panel.Win).EnsureHandle();
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            panel.Changed+=Refresh;
            panel.Btn("Exit").Click+=(o,e)=>Quit();
            panel.Btn("HidePanel").Click+=(o,e)=>panel.Win.Hide();
            panel.Win.Closing+=(o,e)=>{
                if(quitting)return;
                if(s.CloseToTray){e.Cancel=true;panel.Win.Hide();}
                else {quitting=true;Application.Current.Dispatcher.BeginInvoke((Action)(()=>Application.Current.Shutdown()));}
            };
            tray.Icon=Icon;tray.Text="FPSMonitor  ·  双击打开控制面板";
            tray.DoubleClick+=(o,e)=>Open();
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("控制面板",null,(o,e)=>Open());
            var active=new Forms.ToolStripMenuItem("启用监控");
            menu.Opening+=(o,e)=>active.Checked=s.Enabled;
            active.Click+=(o,e)=>{
                var box=panel.Find<CheckBox>("Enabled");box.IsChecked=!s.Enabled;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            menu.Items.Add(active);
            menu.Items.Add(new Forms.ToolStripSeparator());menu.Items.Add("退出程序",null,(o,e)=>Quit());
            tray.ContextMenuStrip=menu;tray.Visible=true;
            var dispatcher=Application.Current.Dispatcher;
            Application.Current.DispatcherUnhandledException+=(o,e)=>{
                if(quitting)return;
                e.Handled=true;tick.Stop();
                if(capture!=null){capture.Dispose();capture=null;}
                if(hud.IsVisible)hud.Hide();
                panel.Status("监控暂停 · "+e.Exception.GetType().Name);
                panel.Notice("运行异常，请退出并重新打开程序",true);
            };
            var listener=ThreadPool.RegisterWaitForSingleObject(signal,(o,t)=>dispatcher.BeginInvoke((Action)Open),null,-1,false);
            Application.Current.SessionEnding+=(o,e)=>quitting=true;
            Application.Current.Exit+=(o,e)=>{
                quitting=true;listener.Unregister(null);tick.Stop();panel.Save();
                tray.Visible=false;tray.Dispose();menu.Dispose();UnregisterHotKey(hwnd,1);
                if(capture!=null)capture.Dispose();
                if(cleanup!=null)cleanup.Wait(1600);
                hw.Dispose();
            };
            tick.Tick+=(o,e)=>Update();
            if(!silent&&(!startup||!s.Silent))Open();
            Refresh();if(warning!="")panel.Notice(warning,true);tick.Start();
        }
        [STAThread]static void Main(string[] args){
            bool startup=args.Contains("--startup"),silent=args.Contains("--silent");
            try{
                bool first;
                using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\FPSMonitor.Panel.v1",out first)){
                    if(!first){if(!startup&&!silent)signal.Set();return;}
                    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    new Program(startup,silent,signal);app.Run();
                }
            }catch(Exception e){
                if(!startup&&!silent)MessageBox.Show(e.GetBaseException().Message,"FPSMonitor",MessageBoxButton.OK,MessageBoxImage.Error);
            }
        }
    }
}
