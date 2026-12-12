using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

enum LayoutMode { Detail, Compact, Divider, Stacked, ResetBars, Quiet }

partial class PanelWindow {
    readonly List<(Border Fill,Limit Row)>[] resetBars={new(),new(),new(),new()};
    const double TrackWidth=102;
    static bool IsWeekly(Limit row)=>row.PeriodSeconds==7*86400 || row.Name.EndsWith("주간") || row.Name=="Grok Bot";

    static bool IsMonthlyTotal(Limit row)=>row.Name is "월간 전체" or "월간";
    static bool UsesThinBar(Limit row)=>IsWeekly(row) || IsMonthlyTotal(row);

    static long Period(Limit row){
        if(row.PeriodSeconds>0)return row.PeriodSeconds;
        if(IsWeekly(row))return 7*86400;
        if(row.Name.EndsWith("5시간") || row.Name.EndsWith(" 5h"))return 5*3600;
        return 0;
    }

    FrameworkElement TimedRow(int i,Limit row,Brush accent){
        bool quiet=cfg.Mode==LayoutMode.Quiet;
        bool hasClock=row.Reset>0 && Period(row)>0;
        var hint=Tr("상단")+" · "+Tr("잔여량")+"    "+Tr("하단")+" · "+Tr(quiet?"경과 시간":"남은 시간");
        var line=new StackPanel{Orientation=Orientation.Horizontal,Height=24,
            Background=Brushes.Transparent,ToolTip=Reading(i,row)+(hasClock?"\n"+hint:"")};
        var pair=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        bool thin=UsesThinBar(row);
        pair.Children.Add(Meter(row,TrackWidth,5,accent,thin ? .78 : 1));
        if(hasClock){
            var track=Meter(row,TrackWidth,2,Muted,.85);
            track.Margin=new Thickness(0,4,0,0);
            resetBars[i].Add(((Border)track.Children[1],row));
            pair.Children.Add(track);
        }
        line.Children.Add(pair);
        if(quiet)return line;
        var time=Label("",Ink,11);
        time.Width=68;time.TextAlignment=TextAlignment.Right;
        System.Windows.Documents.Typography.SetNumeralAlignment(time,FontNumeralAlignment.Tabular);
        clocks[i].Add((time,row.Reset));
        line.Children.Add(time);
        return line;
    }

    record Lane(string Icon,Limit[] Bars,Limit? Divider);

    IEnumerable<Lane> Lanes(int service,Limit[] rows){
        var split=cfg.Mode==LayoutMode.Divider;
        if(service==3){
            var models=rows.Where(x=>x.Name is "Cursor" or "외부 모델" or "통합 주간").Take(2).ToArray();
            var total=rows.FirstOrDefault(IsMonthlyTotal);
            if(models.Length==0 && total!=null){models=new[]{total};total=null;}
            yield return new(names[service],models,split?total:null);
            yield break;
        }
        foreach(var model in rows.GroupBy(x=>service==2?x.Name.Split(' ')[0]:names[service])){
            var weekly=model.FirstOrDefault(x=>x.Name.EndsWith("주간"));
            var primary=model.Where(x=>x!=weekly).OrderByDescending(x=>Emphasize(service,x.Name));
            if(service!=2 && split && weekly!=null && !primary.Any()){yield return new(model.Key,new[]{weekly},null);continue;}
            var bars=split?primary:primary.Concat(model.Where(x=>x==weekly));
            yield return new(model.Key,bars.Take(2).ToArray(),split?weekly:null);
        }
    }

    FrameworkElement CompactService(int i,Brush accent){
        bool timed=cfg.Mode is LayoutMode.ResetBars or LayoutMode.Quiet;
        bool stacked=cfg.Mode==LayoutMode.Stacked || timed;
        var panel=new StackPanel{Margin=new Thickness(0,3,0,6)};
        var entries=new StackPanel{Orientation=cfg.Wide?Orientation.Horizontal:Orientation.Vertical};
        panel.Children.Add(entries);
        var rows=cfg.Cache[i]?.Rows??Array.Empty<Limit>();
        var lanes=Lanes(i,rows).DefaultIfEmpty(new Lane(names[i],Array.Empty<Limit>(),null));
        foreach(var lane in lanes){
            var entry=new StackPanel{Width=cfg.Mode==LayoutMode.Quiet?156:timed?224:stacked?166:232};
            entries.Children.Add(entry);
            bool onlyDivider=lane.Bars.Length==0 && lane.Divider!=null;
            var line=new StackPanel{Orientation=Orientation.Horizontal,Height=onlyDivider?27:timed?Math.Max(32,24*lane.Bars.Length+4):stacked?39:35,Margin=new Thickness(12,0,12,0)};
            var icon=new Border{Width=30,Background=Brushes.Transparent,Cursor=System.Windows.Input.Cursors.Hand,
                ToolTip=names[i]+(lane.Icon==names[i]?"":" · "+lane.Icon)+" ↗",
                Child=Marks.For(lane.Icon,accent,18)};
            icon.MouseLeftButtonDown+=(_,e)=>e.Handled=true;
            icon.MouseLeftButtonUp+=(_,_)=>Process.Start(new ProcessStartInfo(links[i]){UseShellExecute=true});
            line.Children.Add(icon);
            if(lane.Bars.Length==0 && lane.Divider==null)
                line.Children.Add(Label(rows.Length==0?"—":Tr("상세형에서 확인"),Muted,11));
            var meters=new StackPanel{Orientation=stacked?Orientation.Vertical:Orientation.Horizontal,
                VerticalAlignment=VerticalAlignment.Center};
            line.Children.Add(meters);
            for(int k=0;k<lane.Bars.Length;k++){
                var row=lane.Bars[k];
                if(timed){meters.Children.Add(TimedRow(i,row,accent));continue;}
                var part=new StackPanel{Orientation=Orientation.Horizontal,Background=Brushes.Transparent,
                    Margin=new Thickness(k==0||stacked?0:10,0,0,0),Height=stacked?17:35,ToolTip=Reading(i,row)};
                bool longTermOnly=lane.Bars.Length==1 && UsesThinBar(row);
                var primary=!longTermOnly && k==0;
                part.Children.Add(Meter(row,stacked?74:lane.Bars.Length==1?140:46,stacked?4:5,accent,primary?1:.68));
                var number=Label($"{row.Left:0}%",primary?Ink:Muted,11,true);
                number.Width=38;number.TextAlignment=TextAlignment.Right;
                System.Windows.Documents.Typography.SetNumeralAlignment(number,FontNumeralAlignment.Tabular);
                part.Children.Add(number);
                meters.Children.Add(part);
            }
            entry.Children.Add(line);
            if(lane.Divider is Limit longTerm){
                var rule=new Border{Background=Brushes.Transparent,Height=9,Margin=new Thickness(0,-3,0,0),
                    ToolTip=Reading(i,longTerm),Child=Meter(longTerm,208,2,accent,.78,SectionRule)};
                entry.Children.Add(rule);
            }
        }
        var note=notes[i]=Label("",Muted,10);
        note.TextTrimming=TextTrimming.CharacterEllipsis;
        note.Margin=new Thickness(42,0,8,2);
        panel.Children.Add(note);
        return panel;
    }

    string Reading(int i,Limit row){
        var reset=row.Reset>0?"\n"+Tr("리셋")+"  "+ShortDateTime(row.Reset):"";
        return $"{names[i]} · {Tr(row.Name)}   "+Format("남음 형식",row.Left.ToString("0.#",Locale))+reset;
    }

    Grid Meter(Limit row,double width,double height,Brush accent,double opacity,Brush? background=null){
        if(UsesThinBar(row))height=2;
        var track=new Grid{Width=width,Height=height};
        var corner=new CornerRadius(height/2);
        track.Children.Add(new Border{Background=background??Line,CornerRadius=corner});
        track.Children.Add(new Border{Background=accent,Opacity=opacity,CornerRadius=corner,
            HorizontalAlignment=HorizontalAlignment.Left,Width=width*Math.Clamp(row.Left,0,100)/100});
        return track;
    }
}



