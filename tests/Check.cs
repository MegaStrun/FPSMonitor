using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using FPSMonitor;
class Check{
 static void Test(bool result,string msg){if(!result)throw new Exception("FAILED "+msg);Console.WriteLine("PASS "+msg);}
 static void CheckRecovery(){
    var watch=new CaptureWatch(100);
    Test(!watch.ProbeExpired(9099,false)&&watch.ProbeExpired(9100,false)&&!watch.ProbeExpired(9100,true),"initial detection timeout only for automatic targets");
    Test(!watch.ShouldRestart(1100,true,false)&&watch.Confirmed,"confirm on first valid reading");
    Test(!watch.ProbeExpired(30000,false)&&!watch.ShouldRestart(30000,false,false),"confirmed game survives missing frames");
    Test(!watch.ShouldRestart(34000,true,false)&&!watch.ShouldRestart(60000,false,false),"each gap starts a fresh timer");
    Test(!watch.ShouldRestart(74999,false,false)&&watch.ShouldRestart(75000,false,false),"restart after continuous gap");
    Test(!watch.ShouldRestart(120000,false,false)&&!watch.ShouldRestart(120100,false,true),"bound recovery during a single outage");
    watch.ShouldRestart(121000,true,false);
    Test(watch.ShouldRestart(122000,false,true),"recover immediately from collector exit after valid frames");
    Test(new CaptureWatch(122000).ProbeExpired(131000,false),"next target starts unconfirmed");
    using(var hw=new Hardware{Cpu=42}){
        var s=new Settings();s.Items.Add(2);s.Items.Add(6);
        Test(s.Text(new Reading(),hw)=="FPS  —   │   — ms   │   1% Low —   │   CPU 42%","gap keeps hardware visible without stale frame values");
    }
 }
 static void Render(PanelUI p,int i){
    p.Find<TabControl>("Tabs").SelectedIndex=i;
    var el=(FrameworkElement)p.Win.Content;
    el.Measure(new Size(708,645));el.Arrange(new Rect(0,0,708,645));el.UpdateLayout();
    var bmp=new RenderTargetBitmap(708,645,96,96,PixelFormats.Pbgra32);
    var visual=new DrawingVisual();
    using(var dc=visual.RenderOpen()){
        dc.DrawRectangle(p.Win.Background,null,new Rect(0,0,708,645));
        dc.DrawRectangle(new VisualBrush(el),null,new Rect(22,16,664,617));
    }
    bmp.Render(visual);
    var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
    using(var f=File.Create("out/panel"+i+".png"))enc.Save(f);
 }
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetStyle(IntPtr h,int index);
 [STAThread]static int Main(){
    try{
        CheckRecovery();
        var frames=new Frames(42);
        frames.Line("Application,ProcessID,SwapChainAddress,TimeInSeconds,msBetweenPresents");
        for(int i=0;i<200;i++){
            var t=(i/100.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
            frames.Line("a,game,42,b,"+t+",10");
            frames.Line("game,43,c,"+t+",1");
            if(i%2==0)frames.Line("game,42,d,"+t+",20");
        }
        var reading=frames.Get(true);
        Test(reading.Fps==100&&reading.Ms==10&&reading.Low==100,"CSV, PID, main swap chain, FPS");
        frames.Line("game,42,b,2.02,30");
        Test(Math.Abs(frames.Get(true).Low-60)<.001,"slowest 1 percent");
        var app=new Application();
        var s=new Settings();
        var p=new PanelUI(s);p.Status("等待游戏进入前台");
        Test(p.Find<TextBlock>("Preview").Text.Split('│')[0].TrimEnd()=="FPS  160","preview FPS prefix and spacing");
        using(var hw=new Hardware())
            Test(s.Text(reading,hw).Split('│')[0].TrimEnd()=="FPS  100","live FPS prefix and spacing");
        new WindowInteropHelper(p.Win).EnsureHandle();
        for(int i=0;i<3;i++)Render(p,i);
        p.Find<Slider>("Alpha").Value=60;
        Test(s.Alpha==60&&p.Find<TextBlock>("Preview").Opacity==.60,"live opacity");
        var row=(DockPanel)p.Find<StackPanel>("Items").Children[0];
        ((Button)row.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(s.Items.SequenceEqual(new[]{1,0}),"reorder");
        var check=(CheckBox)((DockPanel)p.Find<StackPanel>("Items").Children[2]).Children[2];
        check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Test(s.Items.SequenceEqual(new[]{1,0,2}),"add counter");
        p.Save();string message;var loaded=Settings.Read(out message);
        Test(loaded.Items.SequenceEqual(s.Items)&&loaded.Alpha==60&&message=="","portable settings");
        var hud=new Hud();
        var h=new WindowInteropHelper(hud).Handle;
        Test((GetStyle(h,-20)&0x80800a0)==0x80800a0,"layered, click through, no activation");
        using(var hw=new Hardware()){
            var all=Enumerable.Range(0,8).ToList();
            hw.Update(all,Game.Own);
            System.Threading.Thread.Sleep(300);hw.Update(all,Game.Own);
            Console.WriteLine(s.Text(reading,hw)+" CPU "+hw.Cpu+" RAM "+hw.Ram+" VRAM "+hw.Vram+" Temp "+hw.Temp);
            Test(hw.Ram>0&&hw.Cpu>=0,"RAM and CPU");
        }
        app.Shutdown();
        return 0;
    }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
