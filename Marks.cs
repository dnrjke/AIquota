using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ShapePath=System.Windows.Shapes.Path;

static class Marks {
    // Small monochrome vector marks, drawn on a 20-unit grid.
    public static FrameworkElement For(string name,Brush brush,double size){
        var grid=new Grid{Width=20,Height=20};
        void Add(string path,double thickness=0,double angle=0){
            grid.Children.Add(new ShapePath{Data=Geometry.Parse(path),Fill=thickness==0?brush:null,
                Stroke=brush,StrokeThickness=thickness,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                RenderTransform=new RotateTransform(angle,10,10)});
        }
        if(name.StartsWith("Claude",StringComparison.OrdinalIgnoreCase)){
            for(int j=0;j<12;j++)Add("M10 10 L10 1.7",2.15,j*30+8);
        }else if(name=="Codex"){
            Add("M4 3 H16 Q19 3 19 6 V14 Q19 17 16 17 H4 Q1 17 1 14 V6 Q1 3 4 3 Z",1.9);
            Add("M5 7 L8 10 5 13 M10 13 H15",1.9);
        }else if(name=="Antigravity"){
            Add("M1 16 C6 15 6 3 10 3 C14 3 14 15 19 16",3);
        }else if(name.StartsWith("Cursor")){
            Add("M10 1 L18 5.5 V14.5 L10 19 2 14.5 V5.5 Z M2 5.5 L10 10 18 5.5 M10 10 V19",1.6);
            Add("M2 5.5 L18 5.5 10 10 10 19 Z");
        }else if(name.StartsWith("Grok")){
            Add("M16 9 A7 7 0 1 1 11 3",2);
            Add("M6 14 L19 1 13 11 Z");
        }else if(name.StartsWith("Gemini")){
            Add("M10 0 Q11 9 20 10 Q11 11 10 20 Q9 11 0 10 Q9 9 10 0");
        }else{
            Add("M2 6 L10 2 18 6 10 10 Z M2 10 L10 14 18 10 M2 14 L10 18 18 14",1.8);
        }
        return new Viewbox{Child=grid,Width=size,Height=size,Margin=new Thickness(0,0,size>12?6:4,0),
            VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
    }
}
