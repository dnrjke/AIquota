using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Media.Animation;
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using static Sources;

class Settings {
    public bool Wide,Pin,Light,Headless=true,SeparateOpacity;
    public int PanelAlpha,UiAlpha=100;
    [System.Text.Json.Serialization.JsonPropertyName("BackgroundOnly")]
    public bool LegacyBackgroundOnly {set {if(value)SeparateOpacity=true;}}
    public int Alpha=100;
    public int HiddenMask;
    public LayoutMode Mode=LayoutMode.Quiet;
    public string Language="en";
    // Physical marks X,Y as screen pixels. Older files stored WPF device-independent units.
    public bool Physical;
    public double X=80,Y=80;
    public Snapshot?[] Cache=new Snapshot?[4];
    public long[] RetryUntil=new long[4];
}
partial class PanelWindow:Window {
    static readonly string file=Path.Combine(Folder,"state.json");
    static readonly JsonSerializerOptions json=new(){IncludeFields=true};
    readonly Settings cfg=new();
    readonly Forms.NotifyIcon tray=new(){Text="AIquota"};
    readonly string[] names=ProviderNames;
    readonly string[] links={"https://claude.ai/settings/usage","https://chatgpt.com/codex/settings/usage","https://antigravity.google/","https://cursor.com/dashboard?tab=usage"};
    readonly string[] status={"","","",""};
    readonly StackPanel groups=new();
    readonly Button refresh=new(){Width=40,Height=40,Cursor=System.Windows.Input.Cursors.Hand,ToolTip="지금 갱신"};
    readonly System.Windows.Shapes.Path arc=new(){StrokeThickness=2.3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
    readonly System.Windows.Shapes.Path arrow=new(){
        Data=Geometry.Parse(System.Xml.Linq.XDocument.Load(typeof(PanelWindow).Assembly.GetManifestResourceStream("AIquota.refresh.svg")!).Root!.Elements().Single().Attribute("d")!.Value),
        StrokeThickness=0};
    // Claude shares a small hourly budget with Claude Code. A change polls at 5 minutes, one steady
    // reading steps to 10, and the next steady reading settles at 15. Other providers step 1, 2, then 3.
    const int ClaudeActive=300,ClaudeMid=600,ClaudeCalm=900,OtherActive=60,OtherMid=120,OtherCalm=180;
    readonly int[] gap={ClaudeCalm,OtherActive,OtherActive,OtherActive};
    readonly long[] due=new long[4];
    readonly long[] retry=new long[4];
    bool busy;
    readonly bool preview;
    Brush ArrowBrush=>ColorOf(cfg.Light?"#8190A3":"#909EB2");
    Brush Ink=>ColorOf(cfg.Light?"#222327":"#F4F4F6");
    Brush Muted=>ColorOf(cfg.Light?"#606672":"#ACAFBA");
    // ShortDeck src/style.css .rule and .widget.dark .rule
    readonly SolidColorBrush SectionRule=new();
    Brush Line=>ColorOf(cfg.Light?"#DFE1E6":"#39393E");
    Brush Surface=>ColorOf(cfg.Light?"#FFFFFF":"#1C1C1E");
    static Brush ColorOf(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    TextBlock Label(string value,Brush color,double size=12,bool bold=false)=>new(){
        Text=value,Foreground=color,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
    readonly Grid dots=new(){Width=40,Height=40};
    readonly TextBlock[] notes=new TextBlock[4];
    readonly List<(TextBlock Label,long Reset)>[] clocks={new(),new(),new(),new()};
    readonly Snapshot?[] displayed=new Snapshot?[4];
    bool dragging,closing;
    Task pendingSave=Task.CompletedTask;
    void Save(){
        if(preview || dragging)return;
        // While sign-in placement is still settling, keep the intended pixels rather than a DPI-shifted rect.
        double x=cfg.X,y=cfg.Y;
        bool physical=cfg.Physical;
        if(userMoved && TryPhysicalOrigin(out var px,out var py)){x=px;y=py;physical=true;cfg.X=x;cfg.Y=y;cfg.Physical=true;}
        var state=new Settings{HiddenMask=cfg.HiddenMask,Language=cfg.Language,Alpha=cfg.Alpha,Headless=cfg.Headless,SeparateOpacity=cfg.SeparateOpacity,PanelAlpha=cfg.PanelAlpha,UiAlpha=cfg.UiAlpha,Mode=cfg.Mode,Wide=cfg.Wide,Pin=cfg.Pin,Light=cfg.Light,Physical=physical,X=x,Y=y,Cache=cfg.Cache.ToArray(),RetryUntil=cfg.RetryUntil.ToArray()};
        pendingSave=pendingSave.ContinueWith(_=>{
            var temp=file+"."+Environment.ProcessId+".tmp";
            try{
                File.WriteAllText(temp,JsonSerializer.Serialize(state,json));
                File.Move(temp,file,true);
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        },TaskScheduler.Default);
    }
    // Match ShortDeck: only recover a panel that has left every work area.
    // All geometry here is in physical pixels and excludes the shadow.
    static Vector RecoveryOffset(Rect panel,Rect[] areas){
        if(areas.Length==0 || areas.Any(a=>panel.Left<a.Right && panel.Right>a.Left &&
            panel.Top<a.Bottom && panel.Bottom>a.Top))return default;
        var center=new Point(panel.X+panel.Width/2,panel.Y+panel.Height/2);
        var nearest=areas.MinBy(a=>(center-new Point(Math.Clamp(center.X,a.Left,a.Right),
            Math.Clamp(center.Y,a.Top,a.Bottom))).LengthSquared);
        static double Offset(double start,double size,double min,double max){
            double pad=max-min>size+16?8:0;
            return Math.Clamp(start,min+pad,Math.Max(min+pad,max-pad-size))-start;
        }
        return new Vector(Offset(panel.Left,panel.Width,nearest.Left,nearest.Right),
            Offset(panel.Top,panel.Height,nearest.Top,nearest.Bottom));
    }

    bool pendingFit,remeasure,saveAfterFit;
    void ScheduleFit(bool measure=false,bool save=false){
        if(closing)return;
        remeasure|=measure;
        saveAfterFit|=save;
        if(dragging || pendingFit || !IsLoaded)return;
        pendingFit=true;
        Dispatcher.InvokeAsync(()=>{
            pendingFit=false;
            if(dragging || closing || !IsVisible)return;
            Fit();
            if(saveAfterFit){saveAfterFit=false;Save();}
        },DispatcherPriority.Loaded);
    }

    void Fit(){
        if(!IsLoaded || closing || dragging || !IsVisible)return;
        if(SizeToContent!=SizeToContent.WidthAndHeight){
            ClearValue(WidthProperty);
            ClearValue(HeightProperty);
            SizeToContent=SizeToContent.WidthAndHeight;
            remeasure=true;
        }
        var screen=Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this);
        MaxWidth=screen.Width/dpi.DpiScaleX+frame.Margin.Left+frame.Margin.Right;
        MaxHeight=screen.Height/dpi.DpiScaleY+frame.Margin.Top+frame.Margin.Bottom;
        if(remeasure){
            remeasure=false;
            groups.InvalidateMeasure();
            frame.InvalidateMeasure();
            InvalidateMeasure();
            UpdateTrayIcon();
        }
        UpdateLayout();
        if(frame.ActualWidth<=0 || frame.ActualHeight<=0)return;
        // Position can stay locked at sign-in. Size still has to follow the monitor DPI, or the first
        // layout (often the primary scale) stays small until a drag measures again.
        EnsureWindowSize();
        if(holdPlacement)return;
        var panel=new Rect(frame.PointToScreen(new Point()),frame.PointToScreen(new Point(frame.ActualWidth,frame.ActualHeight)));
        var areas=Forms.Screen.AllScreens.Select(m=>m.WorkingArea)
            .Select(a=>new Rect(a.X,a.Y,a.Width,a.Height)).ToArray();
        var delta=RecoveryOffset(panel,areas);
        if(delta.X==0 && delta.Y==0)return;
        adjusting=true;
        try{
            MoveByPixels(delta);
            if(TryPhysicalOrigin(out var movedX,out var movedY)){cfg.X=movedX;cfg.Y=movedY;cfg.Physical=true;}
        }finally{adjusting=false;}
    }
    void Draw(){
        groups.Children.Clear();
        groups.Orientation=cfg.Wide?Orientation.Horizontal:Orientation.Vertical;
        bool first=true;
        for(int i=0;i<4;i++){
            bool omitLine=first || (!cfg.Wide && cfg.Mode==LayoutMode.Divider);
            groups.Children.Add(new Border{Visibility=Hidden(i)?Visibility.Collapsed:Visibility.Visible,
                SnapsToDevicePixels=true,BorderBrush=SectionRule,
                BorderThickness=omitLine?new(0):cfg.Wide?new(1,0,0,0):new(0,1,0,0)});
            if(!Hidden(i))first=false;
            DrawService(i);
        }
        UpdateText();
    }
    void UpdateText(){
        if(dragging || closing)return;
        long now=Now;
        for(int i=0;i<4;i++){
            var snap=displayed[i];
            string note=retry[i]>now? Format("대기 형식",retry[i]-now):Tr(status[i]);
            if(snap!=null && (note!=""||i==0))
                note+=(note==""?"":" · ")+(note==""?ShortDateTime(snap.Time):DateTimeOffset.FromUnixTimeSeconds(snap.Time).LocalDateTime.ToString("HH:mm",Locale));
            if(cfg.Mode!=LayoutMode.Detail){
                if(snap!=null && (status[i]=="" || status[i]=="조회 중") && retry[i]<=now)note="";
                notes[i].Visibility=note==""?Visibility.Collapsed:Visibility.Visible;
            }
            if(notes[i].Text!=note){notes[i].Text=note;notes[i].ToolTip=note;}
            foreach(var (fill,row) in resetBars[i]){
                double remaining=Math.Clamp((row.Reset-now)/(double)Period(row),0,1);
                double width=Math.Round(TrackWidth*(cfg.Mode==LayoutMode.Quiet?1-remaining:remaining),2);
                if(fill.Width!=width)fill.Width=width;
            }
            foreach(var (label,stamp) in clocks[i]){
                long delta=stamp-now;
                var t=TimeSpan.FromSeconds(Math.Max(0,delta));
                string reset=stamp==0?"—":delta<=0?Tr("리셋 경과"):t.Days>0?Format("시간 형식",t.Days,t.Hours):t.ToString(@"hh\:mm\:ss");
                if(label.Text!=reset)label.Text=reset;
            }
        }
    }
    static bool Emphasize(int service,string name)=>service switch{
        0 or 1=>name=="5시간",
        2=>name.EndsWith(" 5h",StringComparison.OrdinalIgnoreCase) || name.EndsWith(" 5시간"),
        3=>name is "Cursor" or "외부 모델" or "Grok Bot" or "Grok 체험" or "통합 주간",
        _=>false
    };
    void DrawService(int i){
            int id=i;
            clocks[i].Clear();
            resetBars[i].Clear();
            displayed[i]=cfg.Cache[i];
            var accent=ColorOf((cfg.Light?new[]{"#AD491F","#225FC2","#00796D","#576176"}:new[]{"#F99970","#83B3FF","#53D7BE","#CCD1DF"})[i]);
            if(cfg.Mode!=LayoutMode.Detail){
                ((Border)groups.Children[i]).Child=CompactService(i,accent);
                return;
            }
            var group=new StackPanel{Width=310,Margin=new Thickness(0,10,0,cfg.Wide||i==3?13:6)};
            var snap=cfg.Cache[i];
            var title=new DockPanel{Cursor=System.Windows.Input.Cursors.Hand,ToolTip=Tr("서비스 열기")+" ↗  "+(snap==null?"":DateTimeOffset.FromUnixTimeSeconds(snap.Time).LocalDateTime.ToString("g",Locale))};
            title.MouseLeftButtonDown+=(_,e)=>e.Handled=true;
            title.MouseLeftButtonUp+=(_,_)=>Process.Start(new ProcessStartInfo(links[id]){UseShellExecute=true});
            title.Children.Add(Marks.For(names[i],accent,16));
            title.Children.Add(Label(names[i],accent,14,true));
            var info=notes[i]=Label("",Muted,11);info.TextTrimming=TextTrimming.CharacterEllipsis;
            info.HorizontalAlignment=HorizontalAlignment.Right;
            title.Children.Add(info);
            title.Margin=new Thickness(16,0,16,6);
            group.Children.Add(title);
            var highlight=highlightFill;
            var hover=hoverFill;
            IEnumerable<Limit> rows=snap?.Rows??Array.Empty<Limit>();
            if(i==3)rows=rows.OrderBy(IsMonthlyTotal);
            foreach(var row in rows){
                bool emphasized=Emphasize(i,row.Name);
                var normal=emphasized?highlight:Brushes.Transparent;
                var strip=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(16,0,16,0)};
                var band=new Border{Background=normal,Child=strip,Height=emphasized?27:25};
                band.MouseEnter+=(_,_)=>band.Background=hover;
                band.MouseLeave+=(_,_)=>band.Background=normal;
                if(i>=2)strip.Children.Add(Marks.For(row.Name,Muted,11));
                var name=Label(Tr(row.Name),Muted,11);name.ToolTip=Tr(row.Name);name.TextTrimming=TextTrimming.CharacterEllipsis;name.Width=i>=2?90:105;strip.Children.Add(name);
                strip.Children.Add(Meter(row,61,5,accent,1));
                var value=Label($"{row.Left:0}%",Ink,13,true);value.Width=45;value.TextAlignment=TextAlignment.Right;strip.Children.Add(value);
                var time=Label("",Muted,11);clocks[i].Add((time,row.Reset));time.Width=67;time.TextAlignment=TextAlignment.Right;strip.Children.Add(time);
                System.Windows.Documents.Typography.SetNumeralAlignment(value,FontNumeralAlignment.Tabular);
                System.Windows.Documents.Typography.SetNumeralAlignment(time,FontNumeralAlignment.Tabular);
                group.Children.Add(band);
            }
            ((Border)groups.Children[i]).Child=group;
    }
    void ApplyChanges(){
        if(dragging || closing)return;
        for(int i=0;i<4;i++)
            if(displayed[i]!=cfg.Cache[i])DrawService(i);
        UpdateText();
    }
    readonly Func<int,Task<Snapshot>> read;
    static int Pace(int i,bool changed,int current){
        int fast=i==0?ClaudeActive:OtherActive,mid=i==0?ClaudeMid:OtherMid,calm=i==0?ClaudeCalm:OtherCalm;
        if(changed||current>mid)return changed?fast:calm;
        return current<=fast?mid:calm;
    }
    static bool Moved(Snapshot? prior,Snapshot next){
        if(prior==null || prior.Rows.Length!=next.Rows.Length)return prior!=null;
        for(int r=0;r<next.Rows.Length;r++){
            var a=prior.Rows[r]; var b=next.Rows[r];
            if(a.Name!=b.Name || a.Reset!=b.Reset || Math.Abs(a.Left-b.Left)>0.05)return true;
        }
        return false;
    }
    async Task LoadService(int i){
        if(retry[i]>Now || states[i]==ConnectionState.Checking)return;
        var prior=cfg.Cache[i];
        states[i]=ConnectionState.Checking;
        status[i]="조회 중";
        try{
            var snap=await Task.Run(()=>read(i));
            gap[i]=Pace(i,Moved(prior,snap),gap[i]);
            cfg.Cache[i]=snap;states[i]=ConnectionState.Connected;Hold(i,0);status[i]="";
        }
        catch(Limited limit){
            states[i]=ConnectionState.RateLimited;Hold(i,Now+limit.Seconds);status[i]="재시도 대기";
            if(i==0)gap[i]=ClaudeCalm;
        }
        catch(Exception e){
            if(i==0){
                try{
                    var saved=await Task.Run(()=>JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(Claude)));
                    if(saved!=null && saved.Time>(cfg.Cache[i]?.Time??0)) cfg.Cache[i]=saved;
                }catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){}
            }
            states[i]=Diagnose(e);
            status[i]=StateKey(states[i]);
        }
        ApplyChanges();
    }
    void Hold(int i,long until){
        retry[i]=until;
        cfg.RetryUntil[i]=until;
    }
    void RestoreHolds(){
        if(cfg.RetryUntil==null || cfg.RetryUntil.Length!=retry.Length) cfg.RetryUntil=new long[retry.Length];
        for(int i=0;i<retry.Length;i++) if(cfg.RetryUntil[i]>Now) retry[i]=cfg.RetryUntil[i];
    }
    void Reload()=>RefreshServices(true);
    async void RefreshServices(bool manual){
        if(busy||closing)return;
        long started=Now;
        var pick=new bool[4];
        bool any=false;
        for(int i=0;i<4;i++){
            if(Hidden(i))continue;
            if(retry[i]>started){due[i]=Math.Max(due[i],retry[i]);continue;}
            bool ready=started>=due[i];
            // A manual refresh still waits out Claude's own interval. The other providers refresh immediately.
            if(manual ? i!=0 || ready : ready){pick[i]=true;any=true;}
        }
        if(!any){SetDial(false);return;}
        busy=true;refresh.IsEnabled=false;
        SetDial(true);
        var jobs=Enumerable.Range(0,names.Length).Where(i=>pick[i]).Select(LoadService).ToArray();
        UpdateText();
        await Task.WhenAll(jobs);
        if(closing)return;
        for(int i=0;i<4;i++)if(pick[i])due[i]=Math.Max(started+gap[i],retry[i]);
        busy=false;SetDial(false);refresh.IsEnabled=true;Save();
    }
    void Tick(){
        if(!busy && !preview)
            for(int i=0;i<4;i++)if(!Hidden(i) && Now>=due[i]){RefreshServices(false);break;}
        UpdateText();
    }
    void Ring(out long at,out int span){
        at=long.MaxValue;span=OtherActive;
        for(int i=1;i<4;i++)if(!Hidden(i) && due[i]<at){at=due[i];span=Math.Max(gap[i],1);}
        if(at==long.MaxValue){at=due[0];span=Math.Max(gap[0],1);}
    }
    // Animate the stroke on the WPF clock, independent of the one-second text timer.
    void SetDial(bool loading){
        arrow.Visibility=loading?Visibility.Hidden:Visibility.Visible;
        dots.Visibility=loading?Visibility.Visible:Visibility.Hidden;
        arc.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,null);
        arc.Visibility=loading?Visibility.Hidden:Visibility.Visible;
        refresh.ToolTip=Tr(loading?"조회 중":"지금 갱신");
        System.Windows.Automation.AutomationProperties.SetName(refresh,(string)refresh.ToolTip);
        if(loading)return;
        double length=2*Math.PI*14/arc.StrokeThickness;
        arc.StrokeDashArray=new DoubleCollection{length,length};
        Ring(out var at,out var span);
        double left=Math.Clamp(at-Now,0,span);
        arc.StrokeDashOffset=length*(1-left/span);
        if(!preview && !cfg.Headless && !AllServicesHidden && left>0)
            arc.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,
                new DoubleAnimation(arc.StrokeDashOffset,length,TimeSpan.FromSeconds(left)));
    }
    void LayoutPanel(){
        Language=System.Windows.Markup.XmlLanguage.GetLanguage(cfg.Language);
        Background=Brushes.Transparent;Topmost=cfg.Pin;
        var head=new DockPanel{Margin=new Thickness(16,7,12,7),Background=Brushes.Transparent};
        head.MouseLeftButtonDown+=MovePanel;
        bool empty=AllServicesHidden;
        head.Visibility=cfg.Headless && !empty?Visibility.Collapsed:Visibility.Visible;
        groups.MouseLeftButtonDown-=MovePanel;
        if(cfg.Headless)groups.MouseLeftButtonDown+=MovePanel;
        groups.Background=Brushes.Transparent;
        panelFill.Color=((SolidColorBrush)Surface).Color;
        highlightFill.Color=((SolidColorBrush)ColorOf(cfg.Light?"#F1F3F6":"#262629")).Color;
        hoverFill.Color=((SolidColorBrush)ColorOf(cfg.Light?"#E6EAF0":"#303034")).Color;
        if(refresh.Parent is DockPanel old)old.Children.Remove(refresh);
        if(empty){
            var connections=new Button{Content=Tr("connections"),Foreground=Ink,Background=Surface,BorderBrush=Line,
                Margin=new Thickness(14,0,0,0),Padding=new Thickness(10,4,10,4),MinHeight=32,
                Template=(ControlTemplate)menuStyles["Action"],FocusVisualStyle=(Style)menuStyles["RoundedFocus"]};
            connections.Click+=(_,_)=>OpenConnectionsMenu(connections);
            DockPanel.SetDock(connections,Dock.Right);
            head.Children.Add(connections);
        }else{
            DockPanel.SetDock(refresh,Dock.Right);
            head.Children.Add(refresh);
        }
        head.Children.Add(Label("AIquota",Ink,18,true));
        arc.Data=Geometry.Parse("M20,6 A14,14 0 1 1 19.999,6");
        arc.Stroke=ColorOf(cfg.Light?"#475A74":"#CED6E2");arrow.Fill=ArrowBrush;
        dots.Children.Clear();
        for(int x=-5;x<=5;x+=5)
            dots.Children.Add(new System.Windows.Shapes.Ellipse{Width=3,Height=3,Fill=Muted,RenderTransform=new TranslateTransform(x,0)});
        SetDial(busy);

        refresh.FocusVisualStyle=(Style)menuStyles["RoundedFocus"];
        refresh.Template=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
        refresh.Content=null;
        if(arc.Parent is Grid prior)prior.Children.Clear();
        var dial=new Grid{Width=40,Height=40,Background=Brushes.Transparent};
        dial.Children.Add(new System.Windows.Shapes.Ellipse{Margin=new Thickness(4.85),Stroke=Line,StrokeThickness=2.3,Fill=ColorOf(cfg.Light?"#F0F3F7":"#292C32")});
        dial.Children.Add(arc);dial.Children.Add(arrow);dial.Children.Add(dots);refresh.Content=dial;
        var stack=new DockPanel();
        // Border.CornerRadius does not clip child backgrounds or scrollbars.
        stack.SizeChanged+=(_,args)=>{
            var clip=new RectangleGeometry(new Rect(args.NewSize),17,17);
            clip.Freeze();
            stack.Clip=clip;
        };
        DockPanel.SetDock(head,Dock.Top);
        stack.Children.Add(head);
        if(groups.Parent is ScrollViewer parent)parent.Content=null;
        stack.Children.Add(new Border{SnapsToDevicePixels=true,BorderBrush=SectionRule,
            Visibility=empty?Visibility.Collapsed:Visibility.Visible,
            BorderThickness=cfg.Headless?new(0):new(0,1,0,0),
            Child=new ScrollViewer{Content=groups,FocusVisualStyle=(Style)menuStyles["RoundedFocus"],HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
        frame=new Border{Child=stack,Background=panelFill,BorderBrush=Line,BorderThickness=new(1),CornerRadius=new(18),Margin=new Thickness(14)};
        // Keep text out of the shadow bitmap, including on translucent panels.
        var layers=new Grid();
        shadow=new Grid{IsHitTestVisible=false};
        shadow.Children.Add(new Border{Margin=frame.Margin,CornerRadius=frame.CornerRadius,Background=Brushes.Black,
            Effect=new DropShadowEffect{ShadowDepth=3,BlurRadius=16,Opacity=.22}});
        shadow.SizeChanged+=(_,args)=>{
            var bounds=new Rect(args.NewSize);
            var inner=bounds;
            inner.Inflate(-14,-14);
            if(inner.IsEmpty)return;
            var cutout=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(bounds),
                new RectangleGeometry(inner,18,18));
            cutout.Freeze();
            shadow.Clip=cutout;
        };
        layers.Children.Add(shadow);
        layers.Children.Add(frame);
        Content=layers;
        ApplyOpacity();
        syncPanelMenu();
        Draw();
        if(IsLoaded){Fit();ScheduleFit(measure:true,save:true);}
    }

    Action syncPanelMenu=null!;
    void BuildPanelMenu(){
        var menu=new ContextMenu{Background=menuSurface,Foreground=menuInk,BorderBrush=menuLine,
            Template=(ControlTemplate)menuStyles["PanelMenu"]};
        ConfigureText(menu);
        menu.Language=System.Windows.Markup.XmlLanguage.GetLanguage(cfg.Language);
        void Divider()=>menu.Items.Add(new Separator{Template=(ControlTemplate)menuStyles["Rule"]});
        void Item(string label,Action run){
            var item=MenuRow(Tr(label));item.Click+=(_,_)=>run();menu.Items.Add(item);
        }
        MenuItem Toggle(string label,Action change){
            var item=MenuRow(Tr(label));
            item.StaysOpenOnClick=true;
            item.Click+=(_,_)=>{change();LayoutPanel();};
            menu.Items.Add(item);
            return item;
        }
        Item("지금 갱신",Reload);
        AddConnections(menu);
        Divider();
        var layouts=new List<(MenuItem Item,LayoutMode Mode)>();
        void LayoutChoice(ItemCollection items,LayoutMode mode,string label){
            var choice=MenuRow(Tr(label));
            choice.StaysOpenOnClick=true;
            choice.Click+=(_,_)=>{cfg.Mode=mode;LayoutPanel();};
            items.Add(choice);
            layouts.Add((choice,mode));
        }
        LayoutChoice(menu.Items,LayoutMode.Quiet,"조용한 모드");
        LayoutChoice(menu.Items,LayoutMode.Detail,"상세형");
        var more=MenuDrawer(Tr("다른 레이아웃"));
        LayoutChoice(more.Items,LayoutMode.Compact,"축약형");
        LayoutChoice(more.Items,LayoutMode.Stacked,"두 줄");
        LayoutChoice(more.Items,LayoutMode.Divider,"장기 구분선");
        LayoutChoice(more.Items,LayoutMode.ResetBars,"갱신 바");
        menu.Items.Add(more);
        var direction=Toggle("가로 배치",()=>cfg.Wide=!cfg.Wide);
        Divider();
        var headless=Toggle("헤드리스",()=>cfg.Headless=!cfg.Headless);
        AddAppearance(menu);
        var theme=Toggle("라이트 모드",()=>cfg.Light=!cfg.Light);
        var pin=Toggle("항상 위",()=>cfg.Pin=!cfg.Pin);
        Divider();
        AddLanguages(menu);
        AddStartup(menu);
        UpdateTrayLanguage();
        Item("숨기기",Hide);Item("종료",Close);
        syncPanelMenu=()=>{
            ApplyMenuTheme(menu);
            foreach(var (item,mode) in layouts)item.IsChecked=cfg.Mode==mode;
            direction.Header=Tr(cfg.Wide?"세로 배치":"가로 배치");
            headless.IsChecked=cfg.Headless;
            theme.Header=Tr(cfg.Light?"다크 모드":"라이트 모드");
            pin.IsChecked=cfg.Pin;
        };
        ContextMenu=menu;
    }
    public PanelWindow(bool sample,Func<int,Task<Snapshot>>? provider=null,bool displayCheck=false){
        read=provider??Read;
        preview=sample;
        if(!sample && File.Exists(file))try{
            var saved=JsonSerializer.Deserialize<Settings>(File.ReadAllText(file),json);
            if(saved?.Cache?.Length==names.Length && double.IsFinite(saved.X) && double.IsFinite(saved.Y))cfg=saved;
        }catch(Exception ex) when(ex is JsonException or IOException or UnauthorizedAccessException){}
        cfg.HiddenMask&=ProviderMask;
        if(!Codes.Contains(cfg.Language))cfg.Language="en";
        cfg.Alpha=Math.Clamp(cfg.Alpha,25,100);
        if(cfg.PanelAlpha!=0)cfg.PanelAlpha=Math.Clamp(cfg.PanelAlpha,25,100);
        cfg.UiAlpha=Math.Clamp(cfg.UiAlpha,25,100);
        RestoreHolds();
        if(!preview){AdoptPhysical();holdPlacement=cfg.Physical;}
        SetWindowIcon();
        Title="AIquota";WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;
        SizeToContent=SizeToContent.WidthAndHeight;ShowInTaskbar=false;
        Left=cfg.X;Top=cfg.Y;
        FontFamily=new FontFamily("Segoe UI");ConfigureText(this);
        AddHandler(System.Windows.Input.Mouse.PreviewMouseUpEvent,
            new System.Windows.Input.MouseButtonEventHandler(PanelMouseUp),true);
        refresh.MouseEnter+=(_,_)=>arrow.Fill=ColorOf(cfg.Light?"#34445A":"#D8E2F0");
        refresh.MouseLeave+=(_,_)=>arrow.Fill=ArrowBrush;
        refresh.Click+=(_,_)=>Reload();
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("열기 / 숨기기",null,(_,_)=>Toggle());
        menu.Items.Add("지금 갱신",null,(_,_)=>Reload());
        AddTrayStartup(menu);
        menu.Items.Add("종료",null,(_,_)=>Close());
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Toggle();tray.Visible=!sample;
        void Toggle(){if(IsVisible)Hide();else{Show();Fit();Activate();}}
        SizeChanged+=(_,_)=>ScheduleFit();
        DpiChanged+=(_,_)=>{if(cfg.Physical && !userMoved && !dragging)ApplyPhysical();if(holdPlacement)NoteDisplay();ScheduleFit(measure:true);};
        IsVisibleChanged+=(_,_)=>{if(IsVisible)ScheduleFit(measure:true);};
        Closed+=(_,_)=>{closing=true;holdPlacement=false;holdTimer?.Stop();Save();DisposeTray();};
        if(sample){
            due[1]=due[2]=due[3]=Now+41;
            for(int i=0;i<4;i++){status[i]="";cfg.Cache[i]=new(Now,new[]{new Limit("5시간",82-i*17,Now+8500),new Limit("주간",45+i*14,Now+320000)});}
            cfg.Cache[2]=new(Now,new[]{new Limit("Gemini 5h",48,Now+8500),new Limit("Gemini 주간",73,Now+320000),new Limit("Claude/GPT 5h",35,Now+10000),new Limit("Claude/GPT 주간",64,Now+340000)});
            cfg.Cache[3]=new(Now,new[]{new Limit("월간 전체",87,Now+1250000,30*86400),new Limit("Cursor",76,Now+1250000,30*86400),new Limit("외부 모델",92,Now+1250000,30*86400),new Limit("Grok Bot",65,Now+235000)});
        }
        BuildPanelMenu();
        LayoutPanel();
        Loaded+=async (_,_)=>{
            Tick();
            if(preview){Fit();ScheduleFit(measure:true);}
            else WatchPlacement();
            if(displayCheck)return;
            if(provider!=null){Reload();return;}
            if(sample){
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                Capture("default");
                cfg.Mode=LayoutMode.Detail;cfg.Headless=false;LayoutPanel();
                Capture("vertical");SetDial(true);Capture("loading");cfg.Wide=true;cfg.Light=true;LayoutPanel();Capture("horizontal");
                foreach(var mode in new[]{LayoutMode.Compact,LayoutMode.Divider,LayoutMode.Stacked,LayoutMode.ResetBars,LayoutMode.Quiet}){
                    cfg.Mode=mode;
                    cfg.Wide=cfg.Light=false;LayoutPanel();Capture(mode.ToString().ToLowerInvariant());
                    cfg.Wide=cfg.Light=true;LayoutPanel();Capture(mode.ToString().ToLowerInvariant()+"-wide");
                }
                cfg.Headless=true;cfg.Light=false;cfg.SeparateOpacity=true;cfg.PanelAlpha=75;
                LayoutPanel();Capture("headless-wide");
                cfg.Wide=false;cfg.Mode=LayoutMode.Compact;LayoutPanel();Capture("headless");
                cfg.Mode=LayoutMode.Stacked;LayoutPanel();Capture("stacked-headless");
                cfg.Mode=LayoutMode.Quiet;LayoutPanel();Capture("quiet-headless");
                cfg.PanelAlpha=50;cfg.UiAlpha=78;ApplyOpacity();Capture("quiet-translucent");
                cfg.PanelAlpha=75;cfg.UiAlpha=100;ApplyOpacity();
                BuildPanelMenu();
                syncPanelMenu();
                ContextMenu.IsOpen=true;
                ContextMenu.UpdateLayout();
                Capture("menu",ContextMenu);
                var languages=ContextMenu.Items.OfType<MenuItem>().Single(m=>m.Tag as string=="language");
                languages.IsSubmenuOpen=true;
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                var popup=(System.Windows.Controls.Primitives.Popup)languages.Template.FindName("PART_Popup",languages);
                Capture("languages",(FrameworkElement)popup.Child);
                languages.IsSubmenuOpen=false;
                states[0]=ConnectionState.Connected;
                states[1]=ConnectionState.SignIn;
                states[2]=ConnectionState.MissingCli;
                states[3]=ConnectionState.Offline;
                var connections=ContextMenu.Items.OfType<MenuItem>().Single(m=>m.Tag as string=="connections");
                connections.IsSubmenuOpen=true;
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                var sub=(System.Windows.Controls.Primitives.Popup)connections.Template.FindName("PART_Popup",connections);
                Capture("connections",(FrameworkElement)sub.Child);
                connections.IsSubmenuOpen=false;
                ContextMenu.IsOpen=false;
                var initial=cfg.Cache[2];
                cfg.Cache[2]=null;
                ShowConnection(2,"setup");
                SetLanguage("ko");
                ShowConnection(2,"setup-ko");
                cfg.Cache[2]=initial;
                Draw();
                Capture("quiet-ko");
                cfg.Mode=LayoutMode.Detail;cfg.Headless=false;LayoutPanel();Capture("detailed-ko");
                SetLanguage("en");
                cfg.Mode=LayoutMode.Divider;cfg.Headless=false;cfg.SeparateOpacity=false;cfg.Alpha=100;
                cfg.Cache[2]=new(Now,cfg.Cache[2]!.Rows.Where(r=>r.Name.EndsWith("주간")).ToArray());
                LayoutPanel();Capture("weekly-only");
                Close();return;
            }
            new DispatcherTimer(TimeSpan.FromSeconds(1),DispatcherPriority.Background,(_,_)=>Tick(),Dispatcher).Start();
        };
    }
    void Capture(string name,FrameworkElement? target=null){
        target??=this;
        UpdateLayout();
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth),(int)Math.Ceiling(target.ActualHeight),96,96,PixelFormats.Pbgra32);
        bitmap.Render(target);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output=File.Create(name+".png");png.Save(output);
    }
    [STAThread] static void Main(string[] args){
        InitializeDpi();
        if(args.Contains("--dpi-check")){CheckDisplays();return;}
        if(args.Contains("--ui-check")){CheckInteraction();return;}
        if(args.Contains("--preview")){new Application().Run(new PanelWindow(true));return;}
        if(args.Contains("--check")){
            CheckProviders();var sample=Parse(JsonNode.Parse("""{"primary":{"usedPercent":25,"windowDurationMins":300}}""")!,false);
            if(sample.Rows.Single().Left!=75)throw new InvalidDataException();
            Environment.ExitCode=RunChecks(args).GetAwaiter().GetResult();
            return;
        }
        Directory.CreateDirectory(Folder);
        if(args.Contains("--claude")){
            var data=JsonNode.Parse(Console.In.ReadToEnd())?["rate_limits"];
            if(data!=null)File.WriteAllText(Claude,JsonSerializer.Serialize(Parse(data,true)));
            return;
        }
        var window=new PanelWindow(false);
        new Application().Run(window);
        window.pendingSave.GetAwaiter().GetResult();
    }
}
















