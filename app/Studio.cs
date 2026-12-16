using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    string[] currentWall;
    readonly Bitmap studio = new Bitmap(typeof(MainForm).Assembly.GetManifestResourceStream("Studio.png"));

    Bitmap litStudio;

    // La luz ambiental se calcula al cambiar de tema, fuera del render de las fotos.
    void UpdateLighting()
    {
        if(litStudio!=null) { litStudio.Dispose(); litStudio=null; }
        var t=Theme.Cur;
        if(!t.Lit) return;
        litStudio=new Bitmap(studio.Width,studio.Height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(litStudio)) g.DrawImageUnscaled(studio,0,0);
        var data=litStudio.LockBits(new Rectangle(Point.Empty,litStudio.Size),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try
        {
            var pixels=new byte[data.Stride*data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0,pixels,0,pixels.Length);
            var ramps=new int[data.Width,3];
            for(int x=0;x<data.Width;x++)
            {
                float u=Math.Max(0f,Math.Min(1f,(x/(float)data.Width-.12f)/.76f));
                var tint=UI.Mix(t.LightL,t.LightR,u*u*(3-2*u));
                ramps[x,0]=tint.B; ramps[x,1]=tint.G; ramps[x,2]=tint.R;
            }
            int[] baseColor={t.Bg.B,t.Bg.G,t.Bg.R};
            for(int y=0;y<data.Height;y++)
            {
                bool wall=y<data.Height*.788;
                for(int x=0,i=y*data.Stride;x<data.Width;x++,i+=4)
                {
                    int l=(pixels[i]*29+pixels[i+1]*150+pixels[i+2]*77)>>8;
                    int light=wall ? Math.Max(0,l-22) : l;
                    for(int c=0;c<3;c++)
                    {
                        int tint=ramps[x,c];
                        int v=wall ? (l*baseColor[c]/56 + light*tint/186 + l/6) : (pixels[i+c]+l+3*l*tint/255)/5;
                        if(l<24) v=(v+l)/2;
                        pixels[i+c]=(byte)Math.Min(255,v);
                    }
                }
            }
            System.Runtime.InteropServices.Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
        }
        finally { litStudio.UnlockBits(data); }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing) { if(litStudio!=null) litStudio.Dispose(); studio.Dispose(); }
        base.Dispose(disposing);
    }

    int DeskY() { return preview.Height - Math.Min(S(284), Math.Max(S(209),(int)(preview.Height*0.309f))); }

    static void RoundPanel(Control c)
    {
        using (var shape=UI.RR(c.ClientRectangle,S(15))) c.Region = new Region(shape);
    }

    void PanelEdge(object sender, PaintEventArgs e)
    {
        var c = (Control)sender;
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using(var path=UI.RR(new Rectangle(1,1,c.Width-2,c.Height-2),S(14)))
        using(var pen=new Pen(Theme.Cur.Border,S(1))) e.Graphics.DrawPath(pen,path);
    }

    void StudioLayout(Panel side, FlowLayoutPanel stack, Control library)
    {
        int w=preview.Width,h=preview.Height;
        if(w<S(700)||h<S(350)) return;
        bool compact=h<S(708);
        foreach(Control child in stack.Controls)
            if((string)child.Tag=="sep") child.Margin=new Padding(0,S(compact?4:12),0,S(compact?4:12));
        side.Padding=new Padding(S(20),S(compact?10:18),S(20),S(compact?6:12));
        int sh=Math.Min(h-S(compact?14:40), Math.Max(S(560),stack.GetPreferredSize(new Size(side.Width-S(40),0)).Height+side.Padding.Vertical+S(4)));
        side.SetBounds(S(20), Math.Min(S(30),(h-sh)/2), side.Width,sh);
        int lw=Math.Min(S(1010),w-side.Right-S(44));
        library.SetBounds(side.Right+(w-side.Right-lw)/2,h-library.Height-S(14),lw,library.Height);
        RoundPanel(side); RoundPanel(library);
        card.Location=new Point((w+side.Right-card.Width)/2,Math.Max(S(10),(DeskY()-card.Height)/2));
    }

    void PaintBrand(object sender,PaintEventArgs e)
    {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.DrawIcon(Icon,new Rectangle(S(23),S(18),S(40),S(40)));
        using(var title=new Font("Segoe UI",14f,FontStyle.Bold))
            TextRenderer.DrawText(g,"Duo fondos",title,new Point(S(74),S(12)),Theme.Cur.TitleInk);
        TextRenderer.DrawText(g,L.T("Estudio de escritorio"),Font,new Point(S(75),S(41)),Muted);
        using(var edge=new Pen(Theme.Cur.Border)) g.DrawLine(edge,0,((Control)sender).Height-1,Width,((Control)sender).Height-1);
    }

    static void Solid(Graphics g, RectangleF rect, int radius, Color color)
    {
        using(var path=UI.RR(rect,radius))
        using(var brush=new SolidBrush(color)) g.FillPath(brush,path);
    }

    void PaintStudio(Graphics g)
    {
        int w=preview.Width,h=preview.Height,y=DeskY();
        if(w<1 || y<1) return;
        int x=S(237);
        g.Clear(Color.FromArgb(36,32,29));
        // El tablero y el pie comparten el mismo horizonte al redimensionar.
        int dh=(int)Math.Round(y/0.788);
        using(var attr=new ImageAttributes())
        {
            attr.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(litStudio??studio,new Rectangle(0,0,w,dh), -x*studio.Width/(float)Math.Max(1,w-x),0,
                w*studio.Width/(float)Math.Max(1,w-x),studio.Height,GraphicsUnit.Pixel,attr);
        }
        if(dh<h) g.FillRectangle(Brushes.Black,0,dh,w,h-dh);
        if(sc<=0 || mons.Count==0) return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int cx=org.X+(int)(box.Width*sc/2);
        int foot=y+S(8);
        using(var shadow=new GraphicsPath())
        {
            shadow.AddEllipse(cx-S(132),foot-S(10),S(264),S(24));
            using(var b=new PathGradientBrush(shadow){CenterColor=Color.FromArgb(210,0,0,0),SurroundColors=new[]{Color.Transparent}}) g.FillPath(b,shadow);
        }
        foreach(var m in mons)
        {
            var r=Scaled(m.L);
            int sign=Math.Sign(r.X+r.Width/2-cx);
            int bx=cx+sign*S(19);
            int reach=Math.Min(r.Width/3,S(106));
            var points=new[]{new Point(bx,foot-S(7)),new Point(bx,foot-S(38)),new Point(bx+sign*reach,foot-S(118)),new Point(bx+sign*reach,r.Y+r.Height/2)};
            using(var p=new Pen(Color.FromArgb(11,12,14),S(27)){LineJoin=LineJoin.Round}) g.DrawLines(p,points);
            using(var metal=new LinearGradientBrush(new Rectangle(bx-S(132),0,S(264),1),Color.FromArgb(49,50,52),Color.FromArgb(15,16,18),0f))
            using(var p=new Pen(metal,S(22)){LineJoin=LineJoin.Round}) {metal.WrapMode=WrapMode.TileFlipX; g.DrawLines(p,points);}
        }
        Solid(g,new Rectangle(cx-S(56),foot-S(12),S(112),S(16)),S(6),Color.FromArgb(13,14,16));
        Solid(g,new Rectangle(cx-S(52),foot-S(15),S(104),S(10)),S(5),Color.FromArgb(42,43,45));
        for(int i=0;i<mons.Count;i++)
        {
            var r=Scaled(mons[i].L);
            if(r.Width<1||r.Height<1) continue;
            bool active=!span && i==sel;
            Color cyan=Theme.Cur.Lit?Theme.Cur.Highlight:Color.FromArgb(96,220,245);
            int rim=Math.Max(2,Math.Min(S(6),(int)(gap*sc/2)));
            var frame=new Rectangle(r.X-rim,r.Y-S(6),r.Width+rim*2,r.Height+S(18));
            UI.Shadow(g,frame,S(6),S(12));
            if(active)
                for(int j=S(14);j>0;j-=2)
                    Solid(g,Rectangle.Inflate(frame,j,j),S(6)+j,Color.FromArgb(11,cyan));
            Solid(g,frame,S(5),Color.FromArgb(16,18,21));
            using(var path=UI.RR(frame,S(5)))
            using(var p=new Pen(active?cyan:Color.FromArgb(76,78,80),active?S(2):1)) g.DrawPath(p,path);
            var img=span?prevSpan:prevPer[i];
            var state=g.Save();
            g.SetClip(r,CombineMode.Intersect);
            if(img!=null) g.DrawImageUnscaled(img,span?org.X:r.X,span?org.Y:r.Y);
            else
            {
                using(var b=new LinearGradientBrush(r,Color.FromArgb(23,34,50),Color.FromArgb(9,13,22),45f)) g.FillRectangle(b,r);
                TextRenderer.DrawText(g, L.T("Elige una imagen"),Font,r,Color.Silver,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
            g.Restore(state);
            if(active) using(var p=new Pen(cyan,S(2))) g.DrawRectangle(p,r);
            using(var led=new SolidBrush(cyan)) g.FillEllipse(led,r.Right-S(21),r.Bottom+S(5),S(3),S(3));
            string text=mons[i].Name;
            int tw=Math.Min(r.Width,TextRenderer.MeasureText(text,Font).Width+S(20));
            var tag=new Rectangle(r.X-rim,r.Top-S(43),tw,S(29));
            Solid(g,tag,S(7),Theme.Cur.Lit?Color.FromArgb(225,Theme.Cur.Bg):active?Color.FromArgb(225,22,58,71):Color.FromArgb(213,22,22,24));
            if(active) using(var path=UI.RR(tag,S(7))) using(var pen=new Pen(cyan)) g.DrawPath(pen,path);
            TextRenderer.DrawText(g,text,Font,tag,Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
        }
    }

    // Exportar el encuadre seleccionado sin aplicar nada a Windows.
    Bitmap ExportFrame(string target)
    {
        float scale=span?mons.Max(m=>m.Scale):1f;
        var size=span?new Size((int)Math.Round(box.Width*scale),(int)Math.Round(box.Height*scale)):mons[sel].R.Size;
        using(var src=Core.Load(target))
            return Core.Render(src,size.Width,size.Height,fit,v,1f,hs,CurrentEdit);
    }

    void ExportWallpaper()
    {
        var target=Target();
        if(target==null){status.Text=L.T("Elige una imagen de la biblioteca para exportarla.");return;}
        using(var d=new SaveFileDialog {Filter=L.T("Imagen PNG")+"|*.png",InitialDirectory=OutDir,FileName=Path.GetFileNameWithoutExtension(target)+" - "+(span?"Extendido":mons[sel].Name.Split(' ')[0])+".png"})
        {
            if(d.ShowDialog(this)!=DialogResult.OK) return;
            if(string.Equals(d.FileName,target,StringComparison.OrdinalIgnoreCase)){status.Text=L.T("Elige un nombre distinto al original.");return;}
            Cursor=Cursors.WaitCursor;
            try
            {
                string temp=Path.Combine(Path.GetDirectoryName(d.FileName),Guid.NewGuid().ToString("N")+".tmp");
                try
                {
                    using(var result=ExportFrame(target)) result.Save(temp,ImageFormat.Png);
                    if(File.Exists(d.FileName)) File.Replace(temp,d.FileName,null);
                    else File.Move(temp,d.FileName);
                }
                finally { DiscardTemp(temp); }
                bool tagged=SaveScreen(d.FileName,span);
                Core.Forget(d.FileName);
                LoadThumbs();
                if (tagged) status.Text=string.Format(L.T("Guardado en {0}"),d.FileName);
            }
            catch(Exception ex){status.Text=L.T("No se pudo guardar: ")+ex.Message;}
            finally{Cursor=Cursors.Default;}
        }
    }
}

