using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FPSMonitor {
    public sealed class Settings {
        public bool Enabled=true, Silent=true, Auto=true, Shadow=true, HideBackground=true, CloseToTray=true;
        public int Size=14, Alpha=75, Corner=0, Margin=16, Key=2;
        public List<int> Items=new List<int>{0,1};
        public List<string> Games=new List<string>(),Ignored=new List<string>();
        public static readonly string[] Names={"实时帧率","帧时间","1% Low","游戏 GPU 占用","GPU 温度","专用显存","CPU 占用","系统内存"};
        static string FormatFps(double fps){return "FPS  "+fps.ToString("0");}
        public static readonly string[] Example={FormatFps(160),"6.25 ms","1% Low 112","GPU 87%","65°C","VRAM 5.8 GB","CPU 32%","RAM 12.3 GB"};
        static string FileName {get{return Path.Combine(Application.StartupPath,"settings.json");}}
        public static Settings Read(out string warning){
            warning="";
            try{
                if(!File.Exists(FileName))return new Settings();
                var s=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FileName));
                s.Items=s.Items.Where(x=>x>=0&&x<Names.Length).Distinct().ToList();
                s.Games=s.Games.Where(x=>!String.IsNullOrWhiteSpace(x)).ToList();
                s.Ignored=s.Ignored.Where(x=>!String.IsNullOrWhiteSpace(x)).ToList();
                s.Corner=Math.Max(0,Math.Min(3,s.Corner));s.Key=Math.Max(0,Math.Min(4,s.Key));
                s.Size=Math.Max(11,Math.Min(24,s.Size));s.Alpha=Math.Max(20,Math.Min(100,s.Alpha));s.Margin=Math.Max(0,Math.Min(120,s.Margin));
                return s;
            }catch(Exception){warning="配置损坏，已使用默认值";return new Settings();}
        }
        public void Write(){
            string tmp=FileName+".tmp";
            File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(this));
            if(File.Exists(FileName)){
                try{File.Replace(tmp,FileName,null);}
                catch(IOException){File.Copy(tmp,FileName,true);File.Delete(tmp);}
            }else File.Move(tmp,FileName);
        }
        const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name="FPSMonitor.Portable";
        public static string Entry {get{return "\""+Application.ExecutablePath+"\" --startup";}}
        public static string Startup {
            get{using(var k=Registry.CurrentUser.OpenSubKey(Run))return k==null?"":(k.GetValue(Name) as string??"");}
        }
        public static void SetStartup(bool on){
            using(var k=Registry.CurrentUser.CreateSubKey(Run)){
                if(on)k.SetValue(Name,Entry,RegistryValueKind.String);
                else k.DeleteValue(Name,false);
            }
        }
        internal string Text(Reading f,Hardware h){
            var m=new string[8];
            m[0]=f.HasFrames?FormatFps(f.Fps):"FPS  —";
            m[1]=f.HasFrames?f.Ms.ToString("0.00")+" ms":"— ms";
            m[2]="1% Low "+(f.HasFrames&&f.Low>0?f.Low.ToString("0"):"—");
            m[3]="GPU "+Fmt(h.Load,"0","%");m[4]=Fmt(h.Temp,"0","°C");
            m[5]="VRAM "+Fmt(h.Vram,"0.0"," GB");m[6]="CPU "+Fmt(h.Cpu,"0","%");m[7]="RAM "+Fmt(h.Ram,"0.0"," GB");
            return String.Join("   │   ",Items.Select(i=>m[i]));
        }
        static string Fmt(double val,string fmt,string unit){return val<0?"—":val.ToString(fmt)+unit;}
    }
}
