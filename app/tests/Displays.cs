using System;
using System.Drawing;

partial class MainForm
{
    void TestDisplays()
    {
        VerifyDisplays("vertical 1080p",0,new[] {
            new Rectangle(-1080,-300,1080,1920)
        },new[] {new Size(1080,1920)},new Rectangle(-1080,-300,1080,1920));

        VerifyDisplays("1440p y 4K al 150 %",70,new[] {
            new Rectangle(0,0,2560,1440),new Rectangle(0,307,2560,1440)
        },new[] {new Size(2560,1440),new Size(3840,2160)},new Rectangle(0,0,5190,1747));

        // Las dos matrices siguientes usan resoluciones reducidas para limitar la RAM de la prueba.
        VerifyDisplays("tres con ultraancho y vertical",0,new[] {
            new Rectangle(-90,-70,90,160),new Rectangle(0,0,344,144),new Rectangle(0,12,160,90)
        },new[] {new Size(135,240),new Size(430,180),new Size(160,90)},new Rectangle(-90,-70,594,214));

        VerifyDisplays("cuatro con marco y escalas mixtas",13,new[] {
            new Rectangle(-400,10,160,90),new Rectangle(0,-27,128,72),
            new Rectangle(0,5,72,128),new Rectangle(0,0,160,90)
        },new[] {new Size(160,90),new Size(160,90),new Size(144,256),new Size(240,135)},
            new Rectangle(-400,-27,559,160));
    }

    // El rojo codifica la coordenada X y el verde la Y. El azul constante detecta bordes negros.
    static void VerifyDisplays(string name,int gap,Rectangle[] layout,Size[] output,Rectangle bounds)
    {
        SetGapForTest(layout,gap);
        Check(Core.Bounds(layout)==bounds,name+" / lienzo");
        int divisor=Math.Max(1,bounds.Width/520);
        using(var sample=new Bitmap(bounds.Width/divisor,bounds.Height/divisor))
        {
            for(int y=0;y<sample.Height;y++)
                for(int x=0;x<sample.Width;x++)
                    sample.SetPixel(x,y,Color.FromArgb(x*240/sample.Width,y*240/sample.Height,180));
            var parts=Core.SpanParts(sample,layout,output,Core.Rellenar,.5f);
            try
            {
                Check(parts.Length==output.Length,name+" / cantidad");
                for(int i=0;i<parts.Length;i++)
                {
                    var part=parts[i];
                    var rect=layout[i];
                    Check(part.Size==output[i],name+" / resolución "+i);
                    bool valid=true;
                    foreach(int x in new[]{0,part.Width/2,part.Width-1})
                    foreach(int y in new[]{0,part.Height/2,part.Height-1})
                    {
                        Color pixel=part.GetPixel(x,y);
                        double red=240*(rect.Left-bounds.Left+(x+.5)*rect.Width/part.Width)/bounds.Width;
                        double green=240*(rect.Top-bounds.Top+(y+.5)*rect.Height/part.Height)/bounds.Height;
                        // Dos pasos de interpolación y redondeo de píxeles en los marcos.
                        valid &= Math.Abs(pixel.R-red)<8 && Math.Abs(pixel.G-green)<8 && pixel.B>160;
                    }
                    Check(valid,name+" / recorte y cobertura "+i);
                }
            }
            finally {foreach(var part in parts) part.Dispose();}
        }
    }
}
