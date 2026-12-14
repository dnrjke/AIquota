using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

partial class PanelWindow {
    const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string StartupName="AIquota";

    static string StartupCommand(){
        var path=Environment.ProcessPath??Forms.Application.ExecutablePath;
        if(string.Equals(Path.GetFileName(path),"dotnet.exe",StringComparison.OrdinalIgnoreCase)){
            var dll=Path.Combine(AppContext.BaseDirectory,"AIquota.dll");
            return $"\"{path}\" \"{dll}\"";
        }
        return $"\"{path}\"";
    }

    static bool StartupEnabled(RegistryKey? key)=>
        key?.GetValue(StartupName) is string value &&
        string.Equals(value.Trim(),StartupCommand(),StringComparison.OrdinalIgnoreCase);

    bool StartupEnabled(){
        if(preview)return false;
        try{
            using var key=Registry.CurrentUser.OpenSubKey(StartupKey);
            return StartupEnabled(key);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or SecurityException){
            return false;
        }
    }

    bool ToggleStartup(){
        try{
            using var key=Registry.CurrentUser.CreateSubKey(StartupKey);
            if(StartupEnabled(key))key.DeleteValue(StartupName,throwOnMissingValue:false);
            else key.SetValue(StartupName,StartupCommand(),RegistryValueKind.String);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or SecurityException){
            MessageBox.Show(Tr("시작 프로그램 설정 실패"),"AIquota",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        return StartupEnabled();
    }

    void AddStartup(ContextMenu menu){
        var item=MenuRow(Tr("시작 프로그램"));
        item.IsCheckable=true;
        item.StaysOpenOnClick=true;
        item.IsEnabled=!preview;
        menu.Opened+=(_,_)=>item.IsChecked=StartupEnabled();
        item.Click+=(_,_)=>item.IsChecked=ToggleStartup();
        menu.Items.Add(item);
    }

    void AddTrayStartup(Forms.ContextMenuStrip menu){
        var item=new StartupMenuItem{Enabled=!preview};
        menu.Opening+=(_,_)=>item.Checked=StartupEnabled();
        item.Click+=(_,_)=>item.Checked=ToggleStartup();
        menu.Items.Add(item);
    }

    sealed class StartupMenuItem:Forms.ToolStripMenuItem {
        protected override bool DismissWhenClicked=>false;
    }

    static readonly IntPtr PerMonitorV2=new(-4);

    [DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    static void InitializeDpi(){
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,15063))return;
        // A host can already have a process DPI mode. Set the UI thread's mode in that case.
        if(!SetProcessDpiAwarenessContext(PerMonitorV2))
            SetThreadDpiAwarenessContext(PerMonitorV2);
    }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr handle,out NativeRect rect);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr handle,int msg,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromPoint(NativePoint point,uint flags);
    [DllImport("shcore.dll")]
    static extern int GetDpiForMonitor(IntPtr monitor,int kind,out uint dpiX,out uint dpiY);
    delegate bool MonitorProc(IntPtr monitor,IntPtr hdc,ref NativeRect rect,IntPtr data);
    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr hdc,IntPtr clip,MonitorProc proc,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct NativePoint { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct WindowPos {
        public IntPtr hwnd,hwndInsertAfter;
        public int x,y,cx,cy;
        public uint flags;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo {
        public int Size;
        public NativeRect Monitor,Work;
        public uint Flags;
    }
    struct MonitorArea { public int Left,Top,Right,Bottom; public uint Dpi; }

    static MonitorArea[] MonitorList(){
        var list=new List<MonitorArea>();
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(IntPtr monitor,IntPtr hdc,ref NativeRect rect,IntPtr data)=>{
            var info=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};
            if(GetMonitorInfo(monitor,ref info) && GetDpiForMonitor(monitor,0,out var dpi,out _)==0 && dpi!=0)
                list.Add(new MonitorArea{Left=info.Monitor.Left,Top=info.Monitor.Top,Right=info.Monitor.Right,Bottom=info.Monitor.Bottom,Dpi=dpi});
            return true;
        },IntPtr.Zero);
        return list.ToArray();
    }

    static bool Contains(MonitorArea area,double x,double y)=>x>=area.Left && x<area.Right && y>=area.Top && y<area.Bottom;

    static double ScaleForDip(double x,double y,MonitorArea[] monitors){
        double best=0;
        foreach(var area in monitors){
            double scale=area.Dpi/96.0;
            if(scale>=0.5 && Contains(area,x*scale,y*scale) && scale>best)best=scale;
        }
        return best;
    }

    static double ScaleAt(double x,double y,MonitorArea[] monitors){
        foreach(var area in monitors)
            if(Contains(area,x,y) && area.Dpi!=0)return area.Dpi/96.0;
        double best=1;
        long score=long.MaxValue;
        foreach(var area in monitors){
            if(area.Dpi==0)continue;
            long dx=x<area.Left?area.Left-(long)x:x>=area.Right?(long)x-area.Right+1:0;
            long dy=y<area.Top?area.Top-(long)y:y>=area.Bottom?(long)y-area.Bottom+1:0;
            long next=dx*dx+dy*dy;
            if(next>=score)continue;
            score=next;best=area.Dpi/96.0;
        }
        return best;
    }

    const int GwlExStyle=-20;
    const int WsExToolWindow=0x80;
    const int WsExAppWindow=0x40000;

    [DllImport("user32.dll", EntryPoint="GetWindowLongW", SetLastError=true)]
    static extern int GetWindowLong(IntPtr handle,int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW", SetLastError=true)]
    static extern int SetWindowLong(IntPtr handle,int index,int value);

    readonly Stream iconStream=typeof(PanelWindow).Assembly.GetManifestResourceStream("AIquota.assets.AIquota.ico")
        ??throw new InvalidDataException("Missing application icon");

    protected override void OnSourceInitialized(EventArgs e){
        base.OnSourceInitialized(e);
        var hwnd=new WindowInteropHelper(this).Handle;
        int style=GetWindowLong(hwnd,GwlExStyle);
        SetWindowLong(hwnd,GwlExStyle,(style|WsExToolWindow)&~WsExAppWindow);
        HwndSource.FromHwnd(hwnd)?.AddHook(OnPlacement);
        if(!preview)LocationChanged+=(_,_)=>{if(cfg.Physical && !userMoved && !placing && !adjusting && !dragging)SnapIfDrifted();};
        UpdateTrayIcon();
        if(holdPlacement)ApplyPhysical();
    }

    // ShortDeck keeps a physical pixel position and ignores the origin Windows suggests on WM_DPICHANGED.
    // At sign-in this window is created at the primary DPI, so a saved DIP is applied as raw pixels and the panel shifts.
    bool holdPlacement,placing,userMoved,sawTarget;
    int dpiPatches;
    DispatcherTimer? holdTimer;

    void AdoptPhysical(){
        if(cfg.Physical)return;
        double scale=ScaleForDip(cfg.X,cfg.Y,MonitorList());
        if(scale<=0)return;
        cfg.X=Math.Round(cfg.X*scale);
        cfg.Y=Math.Round(cfg.Y*scale);
        cfg.Physical=true;
    }

    bool adjusting;
    void ApplyPhysical(){
        if(placing || !cfg.Physical)return;
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==IntPtr.Zero)return;
        placing=true;
        try{
            int x=(int)Math.Round(cfg.X),y=(int)Math.Round(cfg.Y);
            SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,0x15);
            // WPF reapplies Left/Top with its own scale, which still lags the monitor DPI at sign-in.
            double scale=System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
            if(scale<0.5)scale=1;
            if(Math.Abs(Left-x/scale)>0.01)Left=x/scale;
            if(Math.Abs(Top-y/scale)>0.01)Top=y/scale;
            SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,0x15);
        }finally{placing=false;}
    }

    void SnapIfDrifted(){
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var bounds))return;
        if(bounds.Left!=(int)Math.Round(cfg.X) || bounds.Top!=(int)Math.Round(cfg.Y))ApplyPhysical();
    }

    bool TryPhysicalOrigin(out double x,out double y){
        x=y=0;
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var bounds))return false;
        x=bounds.Left;y=bounds.Top;
        return true;
    }

    bool PlacementStable(){
        if(!cfg.Physical)return false;
        int x=(int)Math.Round(cfg.X),y=(int)Math.Round(cfg.Y);
        var monitor=MonitorFromPoint(new NativePoint{X=x,Y=y},0);
        if(monitor==IntPtr.Zero || GetDpiForMonitor(monitor,0,out var dpi,out _)!=0 || dpi==0)return false;
        var wpf=System.Windows.Media.VisualTreeHelper.GetDpi(this);
        if(Math.Abs(wpf.DpiScaleX-dpi/96.0)>0.02 || Math.Abs(wpf.DpiScaleY-dpi/96.0)>0.02)return false;
        var hwnd=new WindowInteropHelper(this).Handle;
        return hwnd!=IntPtr.Zero && GetWindowRect(hwnd,out var bounds) && bounds.Left==x && bounds.Top==y;
    }

    void WatchPlacement(){
        if(holdTimer!=null)return;
        holdTimer=new DispatcherTimer(TimeSpan.FromSeconds(3),DispatcherPriority.Background,(_,_)=>{
            holdTimer?.Stop();
            if(userMoved || dragging || closing)return;
            if(!cfg.Physical)AdoptPhysical();
            if(!cfg.Physical || userMoved)return;
            if(MonitorFromPoint(new NativePoint{X=(int)Math.Round(cfg.X),Y=(int)Math.Round(cfg.Y)},0)==IntPtr.Zero){
                holdPlacement=false;Fit();return;
            }
            if(holdPlacement)ApplyPhysical();
            EnsureWindowSize();
            if(PlacementStable())ReleasePlacement();
        },Dispatcher);
        if(!holdPlacement){Fit();ScheduleFit(measure:true);}
        else NoteDisplay();
    }

    void NoteDisplay(){
        if(closing || preview || userMoved || dragging)return;
        if(!cfg.Physical){
            AdoptPhysical();
            if(!cfg.Physical)return;
            holdPlacement=true;
            ApplyPhysical();
            if(holdTimer==null)WatchPlacement();
        }
        var target=new NativePoint{X=(int)Math.Round(cfg.X),Y=(int)Math.Round(cfg.Y)};
        bool onMonitor=MonitorFromPoint(target,0)!=IntPtr.Zero;
        if(onMonitor)sawTarget=true;
        else if(sawTarget && !userMoved){holdPlacement=false;Fit();return;}
        if(holdPlacement && PlacementStable())ReleasePlacement();
    }

    void ReleasePlacement(){
        if(!holdPlacement){holdTimer?.Stop();return;}
        holdTimer?.Stop();
        if(closing)return;
        if(cfg.Physical && !userMoved && !dragging)ApplyPhysical();
        holdPlacement=false;
        if(!userMoved && !dragging && IsVisible){remeasure=true;Fit();}
    }

    int enforcedW,enforcedH,sizeNudges;
    bool enforceSize;
    uint MonitorDpiOfWindow(){
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var bounds))return 0;
        var monitor=MonitorFromPoint(new NativePoint{X=(bounds.Left+bounds.Right)/2,Y=(bounds.Top+bounds.Bottom)/2},2);
        if(monitor==IntPtr.Zero || GetDpiForMonitor(monitor,0,out var dpi,out _)!=0 || dpi==0)return 0;
        return dpi;
    }

    void NudgeDpi(){
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var bounds))return;
        placing=true;
        try{
            SetWindowPos(hwnd,IntPtr.Zero,bounds.Left+1,bounds.Top,0,0,0x15);
            int x=!userMoved && cfg.Physical?(int)Math.Round(cfg.X):bounds.Left;
            int y=!userMoved && cfg.Physical?(int)Math.Round(cfg.Y):bounds.Top;
            SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,0x15);
        }finally{placing=false;}
    }

    void EnsureWindowSize(){
        if(closing || dragging || placing || !IsLoaded || ActualWidth<=0 || ActualHeight<=0)return;
        var hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out var bounds))return;
        uint monitorDpi=MonitorDpiOfWindow();
        var wpf=System.Windows.Media.VisualTreeHelper.GetDpi(this);
        double monitorScale=monitorDpi==0?wpf.DpiScaleX:monitorDpi/96.0;
        if(monitorScale<0.5)monitorScale=wpf.DpiScaleX;
        bool lag=monitorDpi!=0 && Math.Abs(wpf.DpiScaleX-monitorScale)>0.02;
        if(!lag)sizeNudges=0;
        else if(sizeNudges<1 && GetDpiForWindow(hwnd)!=monitorDpi){sizeNudges++;NudgeDpi();}
        int width=(int)Math.Round(ActualWidth*(lag?monitorScale:wpf.DpiScaleX));
        int height=(int)Math.Round(ActualHeight*(lag?monitorScale:wpf.DpiScaleY));
        if(width<=0 || height<=0)return;
        enforceSize=lag;
        if(lag){enforcedW=width;enforcedH=height;}
        int pixelW=bounds.Right-bounds.Left,pixelH=bounds.Bottom-bounds.Top;
        if(Math.Abs(pixelW-width)<=1 && Math.Abs(pixelH-height)<=1)return;
        int x=!userMoved && cfg.Physical?(int)Math.Round(cfg.X):bounds.Left;
        int y=!userMoved && cfg.Physical?(int)Math.Round(cfg.Y):bounds.Top;
        placing=true;
        try{SetWindowPos(hwnd,IntPtr.Zero,x,y,width,height,0x14);}
        finally{placing=false;}
    }

    IntPtr OnPlacement(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled){
        if(msg==0x02E0 && lParam!=IntPtr.Zero && !placing && GetWindowRect(hwnd,out var current)){
            var suggested=Marshal.PtrToStructure<NativeRect>(lParam);
            int width=suggested.Right-suggested.Left,height=suggested.Bottom-suggested.Top;
            int left=!userMoved && cfg.Physical?(int)Math.Round(cfg.X):current.Left;
            int top=!userMoved && cfg.Physical?(int)Math.Round(cfg.Y):current.Top;
            if(suggested.Left!=left || suggested.Top!=top)dpiPatches++;
            suggested.Left=left;suggested.Top=top;
            suggested.Right=left+width;suggested.Bottom=top+height;
            Marshal.StructureToPtr(suggested,lParam,false);
        }else if(msg==0x0046 && lParam!=IntPtr.Zero && !placing && !adjusting && !dragging){
            var pos=Marshal.PtrToStructure<WindowPos>(lParam);
            bool changed=false;
            if(cfg.Physical && !userMoved && (pos.flags&0x0002)==0){
                pos.x=(int)Math.Round(cfg.X);
                pos.y=(int)Math.Round(cfg.Y);
                changed=true;
            }
            if(enforceSize){pos.cx=enforcedW;pos.cy=enforcedH;pos.flags&=~1u;changed=true;}
            if(changed)Marshal.StructureToPtr(pos,lParam,false);
        }else if((msg==0x007E || msg==0x001A) && !preview)
            Dispatcher.BeginInvoke(new Action(NoteDisplay));
        return IntPtr.Zero;
    }

    // Keep desktop coordinates physical across monitors with different origins and DPI.
    void MoveByPixels(System.Windows.Vector delta){
        var hwnd=new WindowInteropHelper(this).Handle;
        if(GetWindowRect(hwnd,out var bounds))
            SetWindowPos(hwnd,IntPtr.Zero,bounds.Left+(int)Math.Round(delta.X),
                bounds.Top+(int)Math.Round(delta.Y),0,0,0x15);
    }

    void UpdateTrayIcon(){
        if(closing)return;
        var side=(int)Math.Round(16*System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
        var old=tray.Icon;
        if(old?.Width==side)return;
        iconStream.Position=0;
        tray.Icon=new System.Drawing.Icon(iconStream,side,side);
        old?.Dispose();
    }

    void SetWindowIcon(){
        var decoder=new IconBitmapDecoder(iconStream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        Icon=decoder.Frames[decoder.Frames.Count-1];

    }

    void DisposeTray(){
        var image=tray.Icon;
        tray.Dispose();
        image?.Dispose();
        iconStream.Dispose();
    }
}



