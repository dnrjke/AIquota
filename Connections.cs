using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static Sources;

partial class PanelWindow {
    readonly ConnectionState[] states=new ConnectionState[4];
    int ProviderMask=>(1<<names.Length)-1;
    bool AllServicesHidden=>cfg.HiddenMask==ProviderMask;
    bool Hidden(int i)=>(cfg.HiddenMask & (1<<i))!=0;
    static string StateKey(ConnectionState state)=>state switch {
        ConnectionState.Checking=>"조회 중",
        ConnectionState.SignIn=>"로그인 필요",
        ConnectionState.Offline=>"연결 실패",
        ConnectionState.Timeout=>"시간 초과",
        ConnectionState.RateLimited=>"재시도 대기",
        ConnectionState.Unavailable=>"조회 불가",
        _=>state.ToString()
    };
    string ConnectionText(int i)=>retry[i]>Now?Format("대기 형식",retry[i]-Now):Tr(StateKey(states[i]));

    void SetHidden(int i,bool hide){
        bool wasEmpty=AllServicesHidden;
        if(hide)cfg.HiddenMask|=1<<i;
        else cfg.HiddenMask&=~(1<<i);
        if(wasEmpty!=AllServicesHidden)LayoutPanel();
        else{
            Draw();
            Save();
        }
    }

    void OpenConnectionsMenu(Button anchor){
        var menu=ContextMenu;
        menu.PlacementTarget=anchor;
        menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen=true;
        var connections=menu.Items.OfType<MenuItem>().Single(item=>item.Tag as string=="connections");
        connections.IsSubmenuOpen=true;
    }

    async Task TestService(int i){
        if(closing || retry[i]>Now || states[i]==ConnectionState.Checking)return;
        if(i==0)nextClaude=Now+240;
        await LoadService(i);
        if(i==0)nextClaude=Math.Max(nextClaude,retry[i]);
        if(!closing)Save();
    }

    void AddConnections(ContextMenu menu){
        var drawer=MenuDrawer(Tr("connections"));
        drawer.Tag="connections";
        var labels=new TextBlock[names.Length];
        void Update(){
            for(int i=0;i<names.Length;i++){
                labels[i].Text=Hidden(i)?Tr("hidden"):ConnectionText(i);
                labels[i].Foreground=!Hidden(i) && states[i]==ConnectionState.Connected?
                    ColorOf(cfg.Light?"#14745F":"#65D4B3"):menuMuted;
            }
        }
        for(int i=0;i<names.Length;i++){
            int id=i;
            var row=new DockPanel{LastChildFill=false,MinWidth=230};
            row.Children.Add(Marks.For(names[i],Muted,15));
            row.Children.Add(Label(names[i],menuInk,12,true));
            var state=labels[i]=Label("",menuMuted,11);
            state.Margin=new Thickness(18,0,0,0);
            DockPanel.SetDock(state,Dock.Right);
            row.Children.Add(state);
            var choice=MenuRow(row);
            System.Windows.Automation.AutomationProperties.SetName(choice,names[i]);
            choice.Click+=(_,_)=>Dispatcher.InvokeAsync(()=>ShowConnection(id),DispatcherPriority.Background);
            drawer.Items.Add(choice);
        }
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(_,_)=>Update();
        drawer.SubmenuOpened+=(_,_)=>{Update();timer.Start();};
        drawer.SubmenuClosed+=(_,_)=>timer.Stop();
        menu.Closed+=(_,_)=>timer.Stop();
        menu.Items.Add(drawer);
        Update();
    }

    string Advice(int i)=>Tr(states[i] switch {
        ConnectionState.Offline or ConnectionState.Timeout=>"networkHelp",
        ConnectionState.ServerError=>"serverHelp",
        ConnectionState.RateLimited=>"rateHelp",
        ConnectionState.LocalError=>"fileHelp",
        ConnectionState.AccessDenied=>"accessHelp",
        ConnectionState.MissingCli=>"cliHelp",
        ConnectionState.Unsupported or ConnectionState.Unavailable=>"formatHelp",
        ConnectionState.Connected=>"okHelp",
        ConnectionState.Checking=>"조회 중",
        _=>"loginHelp"
    });

    void ShowConnection(int i,string? previewFile=null){
        if(closing)return;
        var dialog=new Window{Owner=this,Title="AIquota · "+Tr("connections"),ShowInTaskbar=false,
            Background=Surface,Foreground=Ink,Icon=Icon,FontFamily=FontFamily,Language=Language,
            SizeToContent=SizeToContent.Height,Width=428,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,MaxHeight=SystemParameters.WorkArea.Height};
        ConfigureText(dialog);
        var body=new StackPanel{Margin=new Thickness(20,16,20,18)};
        dialog.Content=new ScrollViewer{Background=Surface,Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var header=new StackPanel{Orientation=Orientation.Horizontal};
        header.Children.Add(Marks.For(names[i],Ink,20));
        header.Children.Add(Label(names[i],Ink,18,true));
        body.Children.Add(header);
        TextBlock Paragraph(string text,Brush color,bool bold=false){
            var label=Label(text,color,13,bold);
            label.TextWrapping=TextWrapping.Wrap;
            label.Margin=new Thickness(0,9,0,0);
            body.Children.Add(label);
            return label;
        }
        var client=Paragraph("",Muted);
        async Task CheckClient(){
            bool found=await Task.Run(()=>DetectClient(i));
            client.Text=Tr(found?"foundClient":"unknownClient");
        }
        var state=Paragraph("",Muted,true);
        var help=Paragraph("",Ink);
        var last=Paragraph("",Muted);
        body.Children.Add(new Border{Height=1,Background=Line,Margin=new Thickness(0,15,0,3)});
        Paragraph(Tr("setup"),Ink,true);
        Paragraph(Tr("setup"+i),Muted);
        var actionRow=new WrapPanel{Margin=new Thickness(0,14,0,0)};
        body.Children.Add(actionRow);
        Button ActionButton(string key){
            var btn=new Button{Content=Tr(key),Padding=new Thickness(10,6,10,6),
                Margin=new Thickness(0,0,7,7),Cursor=System.Windows.Input.Cursors.Hand,
                Background=cfg.Light?ColorOf("#EDF1F6"):ColorOf("#333741"),Foreground=Ink,
                BorderBrush=Line,Template=(ControlTemplate)menuStyles["Action"]};
            actionRow.Children.Add(btn);
            return btn;
        }
        var test=ActionButton("test");
        var install=ActionButton("install");
        var copy=ActionButton("copy");
        var visible=new CheckBox{Foreground=Ink,Content=Tr("enabled"),IsChecked=!Hidden(i),Margin=new Thickness(0,9,0,0)};
        body.Children.Add(visible);
        var feedback=Paragraph("",Muted);
        feedback.Visibility=Visibility.Collapsed;
        void Feedback(string key){
            feedback.Text=Tr(key);
            feedback.Visibility=Visibility.Visible;
        }
        void Update(){
            state.Text=ConnectionText(i);
            state.Foreground=states[i]==ConnectionState.Connected?ColorOf(cfg.Light?"#14745F":"#65D4B3"):Muted;
            help.Text=Advice(i);
            last.Text=cfg.Cache[i] is Snapshot snap?Tr("lastReading")+"  "+ShortDateTime(snap.Time):"";
            last.Visibility=last.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            test.IsEnabled=states[i]!=ConnectionState.Checking && retry[i]<=Now;
        }
        test.Click+=async (_,_)=>{
            feedback.Visibility=Visibility.Collapsed;
            var job=TestService(i);
            Update();
            await Task.WhenAll(job,CheckClient());
            if(dialog.IsVisible)Update();
        };
        install.ToolTip=SetupUrls[i];
        install.Click+=(_,_)=>{
            try{Process.Start(new ProcessStartInfo(SetupUrls[i]){UseShellExecute=true});}
            catch(System.ComponentModel.Win32Exception){feedback.Text=SetupUrls[i];feedback.Visibility=Visibility.Visible;}
        };
        copy.ToolTip=Report(i,states[i]);
        copy.MouseEnter+=(_,_)=>copy.ToolTip=Report(i,states[i]);
        copy.Click+=(_,_)=>{
            try{Clipboard.SetText(Report(i,states[i]));Feedback("copied");}
            catch(System.Runtime.InteropServices.ExternalException){Feedback("copyFailed");}
        };
        visible.Click+=async (_,_)=>{
            SetHidden(i,visible.IsChecked!=true);
            if(!Hidden(i))await TestService(i);
            if(dialog.IsVisible)Update();
        };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(_,_)=>Update();
        Update();
        timer.Start();
        if(previewFile==null)dialog.Loaded+=async (_,_)=>await CheckClient();
        else client.Text=Tr("unknownClient");
        if(previewFile!=null && preview){
            dialog.ContentRendered+=(_,_)=>{
                Capture(previewFile,(FrameworkElement)dialog.Content);
                dialog.Close();
            };
        }
        try{dialog.ShowDialog();}finally{timer.Stop();}
    }
}
