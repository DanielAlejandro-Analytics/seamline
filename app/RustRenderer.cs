using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// La propiedad de los bitmaps se queda en .NET. Rust recibe los píxeles
// exclusivamente entre LockBits y UnlockBits, sin conservar punteros.
static class RustRenderer
{
    [StructLayout(LayoutKind.Sequential)]
    struct Frame {
        public int W,H,Stride,Channels;
        public Frame(BitmapData data,int channels) {
            W=data.Width; H=data.Height; Stride=data.Stride; Channels=channels;
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct View {
        public int CanvasW,CanvasH,Left,Top,W,H,Fit;
        public float Vertical,Horizontal,Zoom,NativeScale;
        public int Brightness,Contrast,Saturation,Warmth;
    }
    [DllImport("seamline_core.dll", CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int seamline_render_v1(Frame src,IntPtr input,Frame dst,IntPtr output,View view);

    public static Bitmap Single(Image src,int width,int height,int fit,float v,float px,float hs,PhotoEdit edit)
    {
        var size=new Size(Math.Max(1,width),Math.Max(1,height));
        return Render(src,new[]{new Rectangle(Point.Empty,size)},new[]{size},fit,v,hs,edit,px)[0];
    }

    public static Bitmap[] Render(Image src,Rectangle[] layout,Size[] sizes,int fit,float v,float hs,PhotoEdit edit,float px)
    {
        if(layout.Length==0 || layout.Length!=sizes.Length) throw new ArgumentException("layout");
        var bounds=Core.Bounds(layout);
        var bmp=src as Bitmap;
        if(bmp==null || (bmp.PixelFormat!=PixelFormat.Format24bppRgb && bmp.PixelFormat!=PixelFormat.Format32bppArgb)){
            using(var converted=new Bitmap(src)) return Render(converted,layout,sizes,fit,v,hs,edit,px);
        }
        var parts=new Bitmap[sizes.Length];
        try {
            var input=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),ImageLockMode.ReadOnly,bmp.PixelFormat);
            try {
                for(int i=0;i<parts.Length;i++){
                    var rect=layout[i];
                    var view=new View {
                        CanvasW=bounds.Width,CanvasH=bounds.Height,Left=rect.Left-bounds.Left,Top=rect.Top-bounds.Top,
                        W=rect.Width,H=rect.Height,Fit=fit,Vertical=v,Horizontal=hs,Zoom=edit.Zoom,NativeScale=px,
                        Brightness=edit.Brightness,Contrast=edit.Contrast,Saturation=edit.Saturation,Warmth=edit.Warmth
                    };
                    var result=parts[i]=new Bitmap(sizes[i].Width,sizes[i].Height,PixelFormat.Format24bppRgb);
                    var output=result.LockBits(new Rectangle(Point.Empty,sizes[i]),ImageLockMode.WriteOnly,result.PixelFormat);
                    try {
                        int code=seamline_render_v1(new Frame(input,input.PixelFormat==PixelFormat.Format24bppRgb?3:4),input.Scan0,
                            new Frame(output,3),output.Scan0,view);
                        if(code!=0)throw new InvalidOperationException("seamline_render_v1 · "+code);
                    } finally { result.UnlockBits(output); }
                }
            } finally { bmp.UnlockBits(input); }
            return parts;
        } catch {
            foreach(var part in parts) if(part!=null)part.Dispose();
            throw;
        }
    }
}
