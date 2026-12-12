using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

partial class PanelWindow {
    // The first column holds stable keys shared with cached provider readings.
    static readonly Dictionary<string,string[]> Strings=LoadStrings();
    static readonly string[] Codes=Strings["key"];
    static Dictionary<string,string[]> LoadStrings(){
        using var stream=typeof(PanelWindow).Assembly.GetManifestResourceStream("AIquota.Languages.txt")!;
        using var reader=new StreamReader(stream);
        var rows=new Dictionary<string,string[]>();
        while(reader.ReadLine() is string line){
            if(string.IsNullOrWhiteSpace(line))continue;
            var cells=line.Split('|');
            if(cells.Any(string.IsNullOrWhiteSpace) || (rows.Count>0 && cells.Length!=rows["key"].Length+1))
                throw new InvalidDataException("Incomplete language entry: "+cells[0]);
            rows.Add(cells[0],cells[1..]);
        }
        return rows;
    }

    CultureInfo Locale=>CultureInfo.GetCultureInfo(cfg.Language);
    string ShortDateTime(long stamp){
        var pattern=Locale.DateTimeFormat.ShortDatePattern;
        var format=pattern.IndexOf('d')<pattern.IndexOf('M')?"dd/MM HH:mm":"MM/dd HH:mm";
        return DateTimeOffset.FromUnixTimeSeconds(stamp).LocalDateTime.ToString(format,Locale);
    }
    string Format(string key,params object[] args)=>string.Format(Locale,Tr(key),args);
    string Tr(string key){
        if(Strings.TryGetValue(key,out var values))return values[Array.IndexOf(Codes,cfg.Language)];
        if(key.EndsWith(" 5h",StringComparison.Ordinal))return key[..^3]+" "+Tr("5시간");
        if(key.EndsWith(" 주간",StringComparison.Ordinal))return key[..^3]+" "+Tr("일주일");
        if(key.EndsWith("분",StringComparison.Ordinal) && int.TryParse(key[..^1],out _))return key[..^1]+Tr("분 단위");
        return key;
    }

    void SetLanguage(string code){
        if(cfg.Language==code)return;
        cfg.Language=code;
        LayoutPanel();
    }

    void AddLanguages(ContextMenu menu){
        var header=new DockPanel{LastChildFill=false};
        header.Children.Add(Label(Tr("언어"),Ink));
        var current=Label(Tr("name"),Muted);
        current.Margin=new Thickness(14,0,0,0);
        DockPanel.SetDock(current,Dock.Right);
        header.Children.Add(current);
        var languages=MenuRow(header);
        languages.Tag="language";
        languages.Template=(ControlTemplate)menuStyles["LayoutDrawer"];
        languages.Background=Surface;
        languages.BorderBrush=Line;
        System.Windows.Automation.AutomationProperties.SetName(languages,Tr("언어")+" "+Tr("name"));
        foreach(var code in Codes.OrderBy(code=>code=="en"?0:1)){
            var choice=MenuRow(Strings["name"][Array.IndexOf(Codes,code)]);
            choice.Language=System.Windows.Markup.XmlLanguage.GetLanguage(code);
            choice.IsChecked=code==cfg.Language;
            choice.Click+=(_,_)=>SetLanguage(code);
            languages.Items.Add(choice);
        }
        menu.Items.Add(languages);
    }

    void UpdateTrayLanguage(){
        if(tray.ContextMenuStrip is not { } menu)return;
        menu.Items[0].Text=Tr("열기 / 숨기기");
        menu.Items[1].Text=Tr("지금 갱신");
        menu.Items[2].Text=Tr("종료");
    }
}
