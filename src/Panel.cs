using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Button=System.Windows.Controls.Button;
using Forms=System.Windows.Forms;

namespace FPSMonitor {
    sealed class PanelUI {
        public readonly Window Win;
        readonly Settings s;
        readonly DispatcherTimer writer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(320)};
        public event Action Changed;
        public T Find<T>(string name) where T:class {return Win.FindName(name) as T;}
        public Button Btn(string name){return Find<Button>(name);}
        public void Status(string message){
            var st=Find<TextBlock>("Status");
            st.Text=message;st.ToolTip=message;
        }
        public void Notice(string message,bool bad){
            var t=Find<TextBlock>("Saved");t.Text=message;t.ToolTip=message;
            t.Foreground=bad?Brushes.Firebrick:Brushes.SlateGray;
        }
        public void Save(){
            if(!writer.IsEnabled)return;
            writer.Stop();
            try{s.Write();Notice("已保存到程序目录",false);}
            catch(Exception e){Notice("保存失败，请解压到可写目录",true);Find<TextBlock>("Saved").ToolTip=e.Message;}
        }
        void Change(){
            Preview();writer.Stop();writer.Start();
            if(Changed!=null)Changed();
        }
        void Preview(){
            var p=Find<TextBlock>("Preview");
            p.Text=s.Items.Count==0?"":String.Join("   │   ",s.Items.Select(i=>Settings.Example[i]));
            p.FontSize=s.Size;p.Opacity=s.Alpha/100.0;p.Effect=s.Shadow?Hud.Shade:null;
            p.HorizontalAlignment=s.Corner%2==0?HorizontalAlignment.Right:HorizontalAlignment.Left;
            p.VerticalAlignment=s.Corner<2?VerticalAlignment.Top:VerticalAlignment.Bottom;
            p.Margin=new Thickness(s.Margin,Math.Min(40,s.Margin),s.Margin,Math.Min(40,s.Margin));
            Find<TextBlock>("Demo").VerticalAlignment=s.Corner<2?VerticalAlignment.Bottom:VerticalAlignment.Top;
            Find<TextBlock>("AlphaLabel").Text=s.Alpha+"%";
            Find<TextBlock>("SizeLabel").Text=s.Size+" px";
            Find<TextBlock>("MarginLabel").Text=s.Margin+" px";
        }
        void Toggle(string name,bool initial,Action<bool> set){
            var c=Find<CheckBox>(name);c.IsChecked=initial;
            c.Click+=(o,e)=>{set(c.IsChecked==true);Change();};
        }
        void Slide(string name,int initial,Action<int> set){
            var c=Find<Slider>(name);c.Value=initial;c.ValueChanged+=(o,e)=>{set((int)c.Value);Change();};
        }
        void Select(string name,int initial,Action<int> set){
            var c=Find<ComboBox>(name);c.SelectedIndex=initial;c.SelectionChanged+=(o,e)=>{set(c.SelectedIndex);Change();};
        }
        void BuildItems(){
            var parent=Find<StackPanel>("Items");parent.Children.Clear();
            var tips=new[]{"最近 1 秒的提交帧率","最近 1 秒的平均帧间隔","最近 30 秒最慢 1% 帧，至少需要 100 帧","游戏进程最忙的 GPU 引擎","需显卡驱动支持","显卡专用内存总用量","全系统 CPU 使用率","系统已用物理内存"};
            foreach(int n in s.Items.Concat(Enumerable.Range(0,Settings.Names.Length).Except(s.Items)).ToArray()){
                int i=n,pos=s.Items.IndexOf(i);
                var row=new DockPanel{Height=30};
                foreach(int direction in new[]{1,-1}){
                    int delta=direction;
                    var arrow=new Button{Content=delta==1?"↓":"↑",Width=29,Height=25,Padding=new Thickness(0),Margin=new Thickness(3,0,0,0),
                        ToolTip=delta==1?"下移":"上移",Visibility=pos<0?Visibility.Hidden:Visibility.Visible,IsEnabled=pos>=0&&pos+delta>=0&&pos+delta<s.Items.Count};
                    arrow.Click+=(o,e)=>{s.Items.RemoveAt(pos);s.Items.Insert(pos+delta,i);BuildItems();Change();};
                    DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
                }
                var cb=new CheckBox{IsChecked=pos>=0,Content=Settings.Names[i],VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0),ToolTip=tips[i]};
                cb.Click+=(o,e)=>{if(cb.IsChecked==true)s.Items.Add(i);else s.Items.Remove(i);BuildItems();Change();};
                row.Children.Add(cb);parent.Children.Add(row);
            }
        }
        void Files(string name,List<string> paths){
            var box=Find<ListBox>(name);box.Items.Clear();
            foreach(var path in paths)box.Items.Add(new ListBoxItem{Content=Path.GetFileName(path),ToolTip=path,Padding=new Thickness(6,4,6,4)});
        }
        void FileActions(string name,string add,string del,List<string> paths){
            Files(name,paths);
            Btn(add).Click+=(o,e)=>{
                var picker=new OpenFileDialog{Filter="应用程序 (*.exe)|*.exe",Multiselect=true,CheckFileExists=true};
                if(picker.ShowDialog(Win)!=true)return;
                foreach(var f in picker.FileNames){
                    s.Games.RemoveAll(x=>x.Equals(f,StringComparison.OrdinalIgnoreCase));
                    s.Ignored.RemoveAll(x=>x.Equals(f,StringComparison.OrdinalIgnoreCase));
                    paths.Add(f);
                }
                Files("Games",s.Games);Files("Ignored",s.Ignored);Change();
            };
            Btn(del).Click+=(o,e)=>{
                int i=Find<ListBox>(name).SelectedIndex;if(i<0)return;paths.RemoveAt(i);Files(name,paths);Change();
            };
        }
        public PanelUI(Settings settings){
            s=settings;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml"))Win=(Window)XamlReader.Load(stream);
            Win.MaxHeight=SystemParameters.WorkArea.Height; Win.MaxWidth=SystemParameters.WorkArea.Width;
            Win.Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(Program.Icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            writer.Tick+=(o,e)=>Save();
            Toggle("Enabled",s.Enabled,v=>s.Enabled=v);
            Toggle("Silent",s.Silent,v=>s.Silent=v);Toggle("CloseToTray",s.CloseToTray,v=>s.CloseToTray=v);
            Toggle("Auto",s.Auto,v=>s.Auto=v);Toggle("HideBackground",s.HideBackground,v=>s.HideBackground=v);
            Toggle("Shadow",s.Shadow,v=>s.Shadow=v);
            Slide("Alpha",s.Alpha,v=>s.Alpha=v);Slide("Size",s.Size,v=>s.Size=v);Slide("Margin",s.Margin,v=>s.Margin=v);
            Select("Corner",s.Corner,v=>s.Corner=v);Select("Key",s.Key,v=>s.Key=v);
            var startup=Find<CheckBox>("Startup");
            try {
                string old=Settings.Startup;
                startup.IsChecked=old.Equals(Settings.Entry,StringComparison.OrdinalIgnoreCase);
                if(old!=""&&startup.IsChecked!=true){
                    startup.IsChecked=null;startup.Content="更新自启动路径（原路径已变更）";
                }
            }catch(Exception){startup.IsEnabled=false;Notice("无法读取自启动项",true);}
            startup.Click+=(o,e)=>{
                bool enabled=startup.IsChecked==true;
                try {
                    Settings.SetStartup(enabled);startup.Content="登录 Windows 时自动启动";
                    Notice(enabled?"已启用当前用户登录自启":"已关闭登录自启",false);
                }catch(Exception ex){startup.IsChecked=!enabled;Notice("自启动设置失败",true);startup.ToolTip=ex.Message;}
            };
            var user=new WindowsPrincipal(WindowsIdentity.GetCurrent());
            bool access=user.IsInRole(WindowsBuiltInRole.Administrator)||user.IsInRole(new SecurityIdentifier("S-1-5-32-559"));
            Find<TextBlock>("Access").Text=access?"当前账户具备采集所需的用户组权限。":"当前账户可能缺少采集权限。";
            BuildItems();FileActions("Games","Add","Del",s.Games);FileActions("Ignored","Ignore","Allow",s.Ignored);
            Preview();
        }
    }
}
