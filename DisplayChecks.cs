using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

partial class PanelWindow {
    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr handle);
    [DllImport("user32.dll")]
    static extern IntPtr GetWindowDpiAwarenessContext(IntPtr handle);
    [DllImport("user32.dll")]
    static extern bool AreDpiAwarenessContextsEqual(IntPtr first,IntPtr second);

    static void CheckDisplays(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var w=new PanelWindow(true,displayCheck:true){Opacity=0,ShowActivated=false};
        w.Loaded+=async (_,_)=>{
            try{
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await w.ExerciseDisplays();
            }catch(Exception ex){
                Console.Error.WriteLine(ex);
                Environment.ExitCode=1;
            }finally{w.Close();app.Shutdown();}
        };
        app.Run(w);
    }

    async Task ExerciseDisplays(){
        var handle=new WindowInteropHelper(this).Handle;
        if(OperatingSystem.IsWindowsVersionAtLeast(10,0,15063) &&
            !AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(handle),PerMonitorV2))
            throw new InvalidOperationException("Panel is missing Per-Monitor V2 DPI awareness");
        var screens=Forms.Screen.AllScreens;
        async Task Settle(){
            await Task.Delay(100);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        for(int i=0;i<=screens.Length;i++){
            var area=screens[i%screens.Length].WorkingArea;
            Console.WriteLine($"area={area}");
            if(!SetWindowPos(handle,IntPtr.Zero,area.Left+50,area.Top+45,0,0,0x15))throw new InvalidOperationException("Move failed");
            await Settle();
            CheckDisplaySize("moved",area);
            Hide();
            Show();
            await Settle();
            CheckDisplaySize("shown again",area);
            var reopened=new PanelWindow(true,displayCheck:true){Left=Left,Top=Top,Opacity=0,ShowActivated=false};
            try{
                reopened.Show();
                await Settle();
                reopened.CheckDisplaySize("opened at saved position",area);
            }finally{reopened.Close();}
            foreach(var mode in new[]{LayoutMode.Quiet,LayoutMode.Detail}){
                if(mode==LayoutMode.Detail){
                    SizeToContent=SizeToContent.Manual;
                    Width=150;
                    Height=180;
                }
                cfg.Mode=mode;
                LayoutPanel();
                await Settle();
                CheckDisplaySize("switch",area);
            }
            if(!GetWindowRect(handle,out var sized))throw new InvalidOperationException("Sized bounds unavailable");
            int fullW=sized.Right-sized.Left,fullH=sized.Bottom-sized.Top;
            if(!SetWindowPos(handle,IntPtr.Zero,sized.Left,sized.Top,Math.Max(1,fullW/2),Math.Max(1,fullH/2),0x14))
                throw new InvalidOperationException("Shrink failed");
            await Settle();
            EnsureWindowSize();
            CheckDisplaySize("restored without drag",area);
            await Settle();
            CheckDisplaySize("stayed after layout",area);
        }
        var probe=new PanelWindow(true,displayCheck:true){Opacity=0,ShowActivated=false};
        probe.Show();
        await Settle();
        try{
            var probeHandle=new WindowInteropHelper(probe).Handle;
            if(!GetWindowRect(probeHandle,out var before))throw new InvalidOperationException("Probe bounds unavailable");
            int seen=probe.dpiPatches;
            var suggested=new NativeRect{Left=before.Left+90,Top=before.Top+70,Right=before.Right+90,Bottom=before.Bottom+70};
            var memory=Marshal.AllocHGlobal(Marshal.SizeOf<NativeRect>());
            try{
                Marshal.StructureToPtr(suggested,memory,false);
                SendMessage(probeHandle,0x02E0,(IntPtr)(144|(144<<16)),memory);
            }finally{Marshal.FreeHGlobal(memory);}
            if(!GetWindowRect(probeHandle,out var after))throw new InvalidOperationException("Probe bounds unavailable");
            if(probe.dpiPatches==seen || after.Left!=before.Left || after.Top!=before.Top)
                throw new InvalidOperationException($"DPI change slid the window from {before.Left},{before.Top} to {after.Left},{after.Top}");
        }finally{probe.Close();}
    }

    void CheckDisplaySize(string stage,System.Drawing.Rectangle area){
        var handle=new WindowInteropHelper(this).Handle;
        var dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
        if(!GetWindowRect(handle,out var b))throw new InvalidOperationException("Window bounds unavailable");
        if(Forms.Screen.FromHandle(handle).WorkingArea!=area)
            throw new InvalidOperationException($"{stage}: expected monitor at {area}, found window at {b.Left},{b.Top}");
        var width=Math.Min(MaxWidth,cfg.Mode==LayoutMode.Detail?340:186);
        var height=Math.Min(MaxHeight,groups.DesiredSize.Height+30);
        if(Math.Abs(dpi*96-GetDpiForWindow(handle))>.1 || SizeToContent!=SizeToContent.WidthAndHeight ||
           Math.Abs(ActualWidth-width)*dpi>2 || Math.Abs(ActualHeight-height)*dpi>2 ||
           Math.Abs(b.Right-b.Left-ActualWidth*dpi)>1 || Math.Abs(b.Bottom-b.Top-ActualHeight*dpi)>1)
            throw new InvalidOperationException($"{stage} {cfg.Mode}: expected {width}x{height} at {dpi}, got {ActualWidth}x{ActualHeight} ({SizeToContent})");
        Console.WriteLine($"{stage} {cfg.Mode} dpi={GetDpiForWindow(handle)} wpf={dpi:F2} size={ActualWidth:F1}x{ActualHeight:F1} px={b.Right-b.Left}x{b.Bottom-b.Top}");
    }
}

