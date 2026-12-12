using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

partial class PanelWindow {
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



