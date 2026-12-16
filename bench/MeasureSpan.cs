using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

class MeasureSpan {
    // Control GDI+ solo para esta medición de Rellenar, sin zoom, edición ni movimiento.
    static Bitmap[] Direct(Bitmap src,Rectangle[] screens,Size[] sizes){
        var box=Core.Bounds(screens);
        float scale=Math.Max((float)box.Width/src.Width,(float)box.Height/src.Height);
        var parts=new Bitmap[sizes.Length];
        for(int i=0;i<sizes.Length;i++){
            var r=screens[i];
            var size=sizes[i];
            float k=(float)size.Width/r.Width;
            float x=(box.Left+(box.Width-src.Width*scale)*.5f-r.Left)*k;
            float y=(box.Top+(box.Height-src.Height*scale)*.5f-r.Top)*k;
            parts[i]=new Bitmap(size.Width,size.Height,PixelFormat.Format24bppRgb);
            using(var g=Graphics.FromImage(parts[i]))
            using(var attr=new ImageAttributes()){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                attr.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(src,new[]{new PointF(x,y),new PointF(x+src.Width*k*scale,y),new PointF(x,y+src.Height*k*scale)},
                    new RectangleF(0,0,src.Width,src.Height),GraphicsUnit.Pixel,attr);
            }
        }
        return parts;
    }
    static void Main(string[] args){
        var screens=new[]{new Rectangle(0,0,2560,1440),new Rectangle(2630,309,2560,1440)};
        var sizes=new[]{new Size(2560,1440),new Size(3840,2160)};
        using(var src=new Bitmap(7680,4320,PixelFormat.Format24bppRgb)){
            using(var g=Graphics.FromImage(src))
            using(var brush=new LinearGradientBrush(new Point(0,0),new Point(7680,4320),Color.Blue,Color.Gold)){
                g.FillRectangle(brush,0,0,7680,4320);
            }
            for(int i=0;i<6;i++){
                var sw=Stopwatch.StartNew();
                var parts=args.Length==0?Core.SpanParts(src,screens,sizes,Core.Rellenar,.5f):Direct(src,screens,sizes);
                sw.Stop();
                Console.WriteLine("{0} ms {1} MiB",sw.ElapsedMilliseconds,Process.GetCurrentProcess().PeakWorkingSet64/1048576);
                if(i==5){
                    for(int j=0;j<parts.Length;j++){
                        if(parts[j].Size!=sizes[j])throw new Exception("size");
                        for(int y=0;y<parts[j].Height;y+=37)
                        for(int x=0;x<parts[j].Width;x+=37){
                            var c=parts[j].GetPixel(x,y);
                            double gx=(screens[j].X+(x+.5)*screens[j].Width/parts[j].Width)*7680/5190;
                            double gy=(screens[j].Y+(y+.5)*screens[j].Height/parts[j].Height-874.5)*7680/5190+2160;
                            double red=255*(gx*7680+gy*4320)/(7680*7680+4320*4320);
                            if(Math.Abs(red-c.R)>4||Math.Abs(255-red-c.B)>4)throw new Exception("gradient");
                        }
                    }
                    Console.WriteLine("OK gradient");
                }
                foreach(var part in parts)part.Dispose();
            }
        }
    }
}
