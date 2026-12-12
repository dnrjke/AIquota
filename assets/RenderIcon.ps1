# Render the quota dial as a multi-resolution Windows icon. Run in Windows PowerShell.
Add-Type -AssemblyName System.Drawing
$draw = @"
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
public static class QuotaDial {
    static byte[] Render(int size) {
        using(var canvas=new Bitmap(size*8,size*8))
        using(var g=Graphics.FromImage(canvas))
        using(var tile=new GraphicsPath()){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/8f,size/8f);
            tile.AddArc(1,1,30,30,180,90);
            tile.AddArc(33,1,30,30,270,90);
            tile.AddArc(33,33,30,30,0,90);
            tile.AddArc(1,33,30,30,90,90);
            tile.CloseFigure();
            using(var bg=new LinearGradientBrush(new Point(0,0),new Point(40,64),Color.FromArgb(39,50,72),Color.FromArgb(15,20,33)))
            using(var ink=new LinearGradientBrush(new Point(10,16),new Point(46,49),Color.FromArgb(89,241,199),Color.FromArgb(107,167,255)))
            using(var dial=new Pen(ink,size<=24?10:9))
            using(var tick=new Pen(Color.White,size<=24?9:8)){
                g.FillPath(bg,tile);
                dial.StartCap=dial.EndCap=tick.StartCap=tick.EndCap=LineCap.Round;
                g.DrawArc(dial,13,13,36,36,82,286);
                g.DrawLine(tick,33,33,50,50);
            }
            using(var output=new Bitmap(size,size))
            using(var dest=Graphics.FromImage(output))
            using(var png=new MemoryStream()){
                dest.InterpolationMode=InterpolationMode.HighQualityBicubic;
                dest.PixelOffsetMode=PixelOffsetMode.Half;
                dest.DrawImage(canvas,0,0,size,size);
                output.Save(png,ImageFormat.Png);
                return png.ToArray();
            }
        }
    }
    public static void Write(string path){
        int[] sizes={16,20,24,28,32,40,48,64,96,128,256};
        byte[][] frames=Array.ConvertAll(sizes,Render);
        using(var writer=new BinaryWriter(File.Create(Path.Combine(path,"AIquota.ico")))){
            writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){
                writer.Write((byte)sizes[i]);writer.Write((byte)sizes[i]);
                writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)32);
                writer.Write(frames[i].Length);writer.Write(offset);offset+=frames[i].Length;
            }
            foreach(var frame in frames)writer.Write(frame);
        }
        File.WriteAllBytes(Path.Combine(path,"AIquota.png"),frames[8]);
        File.WriteAllBytes(Path.Combine(path,"tray.png"),frames[0]);
    }
}
"@
Add-Type -TypeDefinition $draw -ReferencedAssemblies System.Drawing
[QuotaDial]::Write($PSScriptRoot)
