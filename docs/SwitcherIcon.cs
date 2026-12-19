using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
static class SwitcherIcon {
 [STAThread]static void Main(string[] args){
    var visual=new DrawingVisual();
    using(var d=visual.RenderOpen()){
        var bg=new SolidColorBrush(Color.FromRgb(49,49,44));
        var line=new SolidColorBrush(Color.FromRgb(221,217,205));
        var accent=new SolidColorBrush(Color.FromRgb(244,243,239));
        d.DrawRoundedRectangle(bg,null,new Rect(1,1,254,254),53,53);
        // Two offset silhouettes stay recognizable at tray size.
        d.DrawEllipse(line,null,new Point(164,92),31,31);
        d.DrawGeometry(line,null,Geometry.Parse("M 115,180 C 115,113 219,113 219,180 Z"));
        d.DrawEllipse(accent,new Pen(bg,12),new Point(99,98),37,37);
        d.DrawGeometry(accent,new Pen(bg,10),Geometry.Parse("M 36,191 C 36,119 162,119 162,191 Q 100,212 36,191 Z"));
    }
    var bmp=new RenderTargetBitmap(256,256,96,96,PixelFormats.Pbgra32);bmp.Render(visual);
    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
    using(var data=new MemoryStream()){png.Save(data);using(var output=new BinaryWriter(File.Create(args[0]))){
        output.Write(new byte[]{0,0,1,0,1,0,0,0,0,0,1,0,32,0});
        output.Write((int)data.Length);output.Write(22);output.Write(data.ToArray());
    }}
 }
}
