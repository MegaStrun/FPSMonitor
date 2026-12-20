using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Screen=System.Windows.Forms.Screen;

namespace FPSMonitor {
    sealed class Game {
        [StructLayout(LayoutKind.Sequential)]public struct Rect {public int L,T,R,B;}
        [DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
        [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out Rect r);
        [DllImport("user32.dll")]static extern int MapWindowPoints(IntPtr h,IntPtr d,ref Rect r,int n);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
        [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(uint rights,bool inherit,int id);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr p,int flags,StringBuilder b,ref int size);
        public readonly int Pid;
        public readonly IntPtr Window;
        public readonly string File,Name;
        public Rect Area;
        public bool Explicit;
        public static readonly int Own=Process.GetCurrentProcess().Id;
        public Game(IntPtr h){
            Window=h;GetWindowThreadProcessId(h,out Pid);
            File=Name="";
            if(Pid<=0||Pid==Own)return;
            IntPtr p=OpenProcess(0x1000,false,Pid);
            if(p==IntPtr.Zero)return;
            try{
                int len=32768;
                var b=new StringBuilder(len);
                if(QueryFullProcessImageName(p,0,b,ref len)){File=b.ToString();Name=Path.GetFileNameWithoutExtension(File);}
            }finally{CloseHandle(p);}
        }
        public bool Valid(){
            int id;
            if(File==""||GetWindowThreadProcessId(Window,out id)==0||id!=Pid||IsIconic(Window)||!IsWindowVisible(Window)||!GetClientRect(Window,out Area))return false;
            MapWindowPoints(Window,IntPtr.Zero,ref Area,2);
            return Area.R-Area.L>100&&Area.B-Area.T>60;
        }
        static readonly string[] Skip=("explorer dwm searchhost startmenuexperiencehost applicationframehost taskmgr shellexperiencehost " +
            "steam steamwebhelper epicgameslauncher epicwebhelper riotclientux battle.net chrome firefox msedge brave opera vivaldi " +
            "msedgewebview2 qq weixin wechat discord vlc potplayermini64 mpv obs64 code devenv windowsTerminal powershell pwsh " +
            "notepad cmd codex winword excel powerpnt wps photos systemsettings").ToLowerInvariant().Split(' ');
        public bool Matches(Settings s) {
            if(!Valid()||s.Ignored.Contains(File,StringComparer.OrdinalIgnoreCase))return false;
            Explicit=s.Games.Contains(File,StringComparer.OrdinalIgnoreCase);
            if(Explicit)return true;
            if(!s.Auto||Skip.Contains(Name.ToLowerInvariant()))return false;
            var bounds=Screen.FromHandle(Window).Bounds;
            string path=File.ToLowerInvariant();
            bool installed=path.Contains(@"\steamapps\common\")||path.Contains(@"\epic games\")||path.Contains(@"\gog galaxy\games\")||
                path.Contains(@"\xboxgames\")||path.Contains(@"\games\")||path.Contains(@"\binaries\win64\")||path.Contains(@"\riot games\");
            bool full=Area.R-Area.L>=bounds.Width*.98&&Area.B-Area.T>=bounds.Height*.98;
            return (installed&&Area.R-Area.L>=480)||full;
        }
    }

    sealed class Hud:Window {
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetStyle(IntPtr h,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")]static extern int SetStyle(IntPtr h,int index,int value);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        readonly TextBlock label=new TextBlock{Foreground=Brushes.White,FontFamily=new FontFamily("Segoe UI"),FontWeight=FontWeights.SemiBold,Padding=new Thickness(4)};
        readonly IntPtr hwnd;
        public static readonly DropShadowEffect Shade=new DropShadowEffect{BlurRadius=3,ShadowDepth=1,Direction=270,Opacity=.92,Color=Colors.Black};
        public Hud(){
            WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
            ShowActivated=false;Topmost=true;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;Focusable=false;
            Left=-16000;Top=-16000;Width=1;Height=1;
            Content=label;System.Windows.Documents.Typography.SetNumeralAlignment(label,FontNumeralAlignment.Tabular);
            hwnd=new WindowInteropHelper(this).EnsureHandle();
            SetStyle(hwnd,-20,GetStyle(hwnd,-20)|0x20|0x80|0x80000|0x08000000);
        }
        public void Draw(string text,Game.Rect rect,Settings s){
            if(String.IsNullOrEmpty(text)){Hide();return;}
            label.Text=text;label.FontSize=s.Size;label.Opacity=s.Alpha/100.0;label.Effect=s.Shadow?Shade:null;
            label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            var scale=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11;
            int gap=(int)Math.Round(s.Margin*scale);
            int w=(int)Math.Ceiling(label.DesiredSize.Width*scale)+2,h=(int)Math.Ceiling(label.DesiredSize.Height*scale)+2;
            int x=s.Corner%2==0?rect.R-gap-w:rect.L+gap;
            int y=s.Corner<2?rect.T+gap:rect.B-gap-h;
            if(!IsVisible)Show();
            SetWindowPos(hwnd,new IntPtr(-1),Math.Max(rect.L,x),Math.Max(rect.T,y),Math.Min(w,rect.R-rect.L),h,0x10);
        }
    }
}
