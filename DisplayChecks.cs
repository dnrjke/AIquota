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
    static void CheckDisplays(){
        var app=new Application();
        var w=new PanelWindow(true,displayCheck:true){Opacity=0,ShowActivated=false};
        w.Loaded+=async (_,_)=>{
            try{
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await w.ExerciseDisplays();
            }catch(Exception ex){
                Console.Error.WriteLine(ex);
                Environment.ExitCode=1;
            }finally{w.Close();}
        };
        app.Run(w);
    }

    async Task ExerciseDisplays(){
        var handle=new WindowInteropHelper(this).Handle;
        var screens=Forms.Screen.AllScreens;
        async Task Settle(){
            await Task.Delay(100);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
        void ReportSize(string stage){
            var dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
            if(!GetWindowRect(handle,out var b))throw new InvalidOperationException("Window bounds unavailable");
            var width=Math.Min(MaxWidth,cfg.Mode==LayoutMode.Detail?340:186);
            var height=Math.Min(MaxHeight,groups.DesiredSize.Height+30);
            if(Math.Abs(dpi*96-GetDpiForWindow(handle))>.1 || SizeToContent!=SizeToContent.WidthAndHeight ||
               Math.Abs(ActualWidth-width)*dpi>2 || Math.Abs(ActualHeight-height)*dpi>2 ||
               Math.Abs(b.Right-b.Left-ActualWidth*dpi)>1 || Math.Abs(b.Bottom-b.Top-ActualHeight*dpi)>1)
                throw new InvalidOperationException($"{stage} {cfg.Mode}: expected {width}x{height} at {dpi}, got {ActualWidth}x{ActualHeight} ({SizeToContent})");
            Console.WriteLine($"{stage} {cfg.Mode} dpi={GetDpiForWindow(handle)} wpf={dpi:F2} size={ActualWidth:F1}x{ActualHeight:F1} px={b.Right-b.Left}x{b.Bottom-b.Top} frame={frame.ActualWidth:F1}x{frame.ActualHeight:F1} mode={SizeToContent}");
        }
        for(int i=0;i<=screens.Length;i++){
            var area=screens[i%screens.Length].WorkingArea;
            Console.WriteLine($"area={area}");
            if(!SetWindowPos(handle,IntPtr.Zero,area.Left+50,area.Top+45,0,0,0x15))throw new InvalidOperationException("Move failed");
            await Settle();
            ReportSize("moved");
            foreach(var mode in new[]{LayoutMode.Quiet,LayoutMode.Detail}){
                if(mode==LayoutMode.Detail){
                    SizeToContent=SizeToContent.Manual;
                    Width=150;
                    Height=180;
                }
                cfg.Mode=mode;
                LayoutPanel();
                await Settle();
                ReportSize("switch");
            }
        }
    }
}

