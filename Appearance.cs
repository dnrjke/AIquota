using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class PanelWindow {
    readonly SolidColorBrush panelFill=new();
    readonly SolidColorBrush highlightFill=new();
    readonly SolidColorBrush hoverFill=new();
    Border frame=null!;
    Grid shadow=null!;

    static void ConfigureText(FrameworkElement root){
        root.UseLayoutRounding=true;
        root.SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(root,TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(root,TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(root,TextHintingMode.Fixed);
    }

    void ApplyOpacity(){
        frame.Opacity=cfg.SeparateOpacity?1:cfg.Alpha/100d;
        frame.Child.Opacity=cfg.SeparateOpacity?cfg.UiAlpha/100d:1;
        panelFill.Opacity=highlightFill.Opacity=hoverFill.Opacity=cfg.SeparateOpacity?PanelValue/100d:1;
        // A white overlay keeps the rule lighter than the composited panel.
        // 44 / 227 matches ShortDeck's #48484A over #1C1C1E at full opacity.
        double alpha=44d/(255-28)/frame.Child.Opacity;
        SectionRule.Color=cfg.Light?Color.FromRgb(216,216,220)
            :Color.FromArgb((byte)Math.Round(255*alpha),255,255,255);
        shadow.Opacity=frame.Opacity*panelFill.Opacity;
        frame.BorderBrush=Line;
        frame.BorderBrush.Opacity=panelFill.Opacity;
    }

    readonly ResourceDictionary menuStyles=new(){Source=new Uri("/AIquota;component/Menu.xaml",UriKind.Relative)};
    readonly SolidColorBrush menuInk=new(),menuMuted=new(),menuSurface=new(),menuLine=new();
    MenuItem MenuRow(object header)=>new(){Header=header,Foreground=menuInk,Template=(ControlTemplate)menuStyles["Row"]};
    MenuItem MenuDrawer(object header)=>new(){Header=header,Foreground=menuInk,Background=menuSurface,BorderBrush=menuLine,
        Template=(ControlTemplate)menuStyles["LayoutDrawer"]};

    void ApplyMenuTheme(ContextMenu menu){
        menuInk.Color=((SolidColorBrush)Ink).Color;
        menuMuted.Color=((SolidColorBrush)Muted).Color;
        menuSurface.Color=((SolidColorBrush)Surface).Color;
        menuLine.Color=((SolidColorBrush)Line).Color;
        menu.Resources["RowHover"]=ColorOf(cfg.Light?"#EBEEF3":"#34353B");
        menu.Resources["Selected"]=ColorOf(cfg.Light?"#D5E7FF":"#324968");
        menu.Resources["SelectedText"]=ColorOf(cfg.Light?"#164881":"#C8E0FF");
        menu.Resources["Edge"]=Line;
    }

    int PanelValue=>cfg.PanelAlpha==0?cfg.Alpha:cfg.PanelAlpha;

    void AddAppearance(ContextMenu menu){
        bool dirty=false,updating=false;
        (MenuItem Item,TextBlock Title,Slider Slider,StackPanel Row) AddSlider(string name,int initial,Action<int> change){
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            var title=Label(Tr(name),menuInk);
            title.Width=cfg.Language switch {"ko" or "ja" or "zh-CN" or "zh-TW"=>64,"ru"=>105,_=>80};
            var value=Label($"{initial}%",menuInk,11);
            value.Width=36;
            value.TextAlignment=TextAlignment.Right;
            var slider=new Slider{Minimum=25,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,
                IsMoveToPointEnabled=true,Width=95,Value=initial,Margin=new Thickness(7,0,0,0)};
            System.Windows.Automation.AutomationProperties.SetLabeledBy(slider,title);
            row.Children.Add(title);
            row.Children.Add(slider);
            row.Children.Add(value);
            slider.ValueChanged+=(_,_)=>{
                int percent=(int)Math.Round(slider.Value);
                value.Text=$"{percent}%";
                if(updating)return;
                change(percent);
                ApplyOpacity();
                dirty=true;
            };
            var item=MenuRow(row);
            item.StaysOpenOnClick=true;
            menu.Items.Add(item);
            return (item,title,slider,row);
        }
        var main=AddSlider("투명도",cfg.Alpha,v=>{
            if(cfg.SeparateOpacity)cfg.PanelAlpha=v;
            else cfg.Alpha=v;
        });
        var ui=AddSlider("내부 UI",cfg.UiAlpha,v=>cfg.UiAlpha=v);
        var badge=new System.Windows.Controls.Primitives.ToggleButton{
            Content=Tr("세부"),IsChecked=cfg.SeparateOpacity,Foreground=menuMuted,Background=menuLine,
            Template=(ControlTemplate)menuStyles["Badge"],Margin=new Thickness(10,0,0,0),
            ToolTip=Tr("분리 설명")
        };
        main.Row.Children.Add(badge);
        void Sync(){
            updating=true;
            main.Title.Text=Tr(cfg.SeparateOpacity?"배경":"투명도");
            main.Slider.Value=cfg.SeparateOpacity?PanelValue:cfg.Alpha;
            ui.Item.Visibility=cfg.SeparateOpacity?Visibility.Visible:Visibility.Collapsed;
            updating=false;
        }
        Sync();
        void Toggle(object sender,RoutedEventArgs e){
            if(cfg.PanelAlpha==0)cfg.PanelAlpha=cfg.Alpha;
            cfg.SeparateOpacity=badge.IsChecked==true;
            Sync();
            ApplyOpacity();
            dirty=true;
        }
        badge.Checked+=Toggle;
        badge.Unchecked+=Toggle;
        menu.Closed+=(_,_)=>{if(dirty){dirty=false;Save();}};
    }

    void PanelMouseUp(object sender,System.Windows.Input.MouseButtonEventArgs e){
        if(e.ChangedButton!=System.Windows.Input.MouseButton.Right || closing || dragging)return;
        e.Handled=true;
        var menu=ContextMenu;
        if(menu.IsOpen)return;
        // Finish the mouse-up route before the popup captures input.
        Dispatcher.InvokeAsync(()=>{
            if(closing || !IsVisible || dragging || menu!=ContextMenu || menu.IsOpen)return;
            if(!IsActive && !preview)Activate();
            menu.PlacementTarget=this;
            menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen=true;
        },System.Windows.Threading.DispatcherPriority.Input);
    }

    void MovePanel(object sender,System.Windows.Input.MouseButtonEventArgs e){
        if(e.LeftButton!=System.Windows.Input.MouseButtonState.Pressed || dragging)return;
        userMoved=true;holdPlacement=false;holdTimer?.Stop();
        dragging=true;
        try{DragMove();}
        finally{dragging=false;ApplyChanges();ScheduleFit(measure:true,save:true);}
    }
}


