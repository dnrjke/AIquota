using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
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
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect { public int Left,Top,Right,Bottom; }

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
        UpdateTrayIcon();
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



