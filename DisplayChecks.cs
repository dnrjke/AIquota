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
        }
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

