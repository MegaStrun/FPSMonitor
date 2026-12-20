using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
class Frames {
    class TestWindow : Form {
        protected override bool ShowWithoutActivation {get{return true;}}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Desc {
        public uint w,h,num,den,format,scan,scale,samples,quality,usage,count;
        public IntPtr hwnd;
        public uint windowed,effect,flags;
    }
    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driver, IntPtr software, uint flags, IntPtr levels, int n, int ver, ref Desc d, out IntPtr swap, out IntPtr dev, out int level, out IntPtr ctx);
    delegate int Present(IntPtr swap,uint sync,uint flags);
    [STAThread] static void Main(string[] args) {
        using(var f=new TestWindow()){
            f.Text="FPSMonitor frame test";
            f.ClientSize=new System.Drawing.Size(640,360);
            f.ShowInTaskbar=false;
            if(args.Length>1){
                f.StartPosition=FormStartPosition.Manual;
                f.Location=new System.Drawing.Point(-10000,-10000);
                f.Show();
                Console.WriteLine(f.Handle.ToInt64());
                Console.Out.Flush();
            }
            var d=new Desc{w=640,h=360,format=28,samples=1,usage=32,count=2,hwnd=f.Handle,windowed=1,effect=4};
            IntPtr swap,dev,ctx;int level;
            Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(IntPtr.Zero,1,IntPtr.Zero,0,IntPtr.Zero,0,7,ref d,out swap,out dev,out level,out ctx));
            var present=(Present)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(swap),IntPtr.Size*8),typeof(Present));
            var timer=Stopwatch.StartNew();
            bool simulateGap=Array.IndexOf(args,"gap")>=0;
            int count=0;
            while(timer.ElapsedMilliseconds<int.Parse(args[0])){
                // Simulate a loading screen after the initial nine-second detection period.
                if(simulateGap&&timer.ElapsedMilliseconds>=11000&&timer.ElapsedMilliseconds<15000){
                    Application.DoEvents();
                    Thread.Sleep(16);
                    continue;
                }
                Marshal.ThrowExceptionForHR(present(swap,0,0));
                Application.DoEvents();
                count++;
                Thread.Sleep(16);
            }
            Marshal.Release(ctx);Marshal.Release(dev);Marshal.Release(swap);
            Console.WriteLine("Generated "+count+" frames");
        }
    }
}
