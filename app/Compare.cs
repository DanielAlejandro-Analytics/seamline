using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Ambas imágenes se prestan al visor. El trabajo de mejora las libera al cerrar.
sealed class Comparison : Form
{
    internal readonly SplitPhoto Photo;
    public Comparison(Bitmap source, Bitmap output, string model, Rectangle area)
    {
        Text=L.T("Duo fondos  ·  Comparar mejora");
        StartPosition=FormStartPosition.CenterParent;
        ShowInTaskbar=false;
        Font=new Font("Segoe UI",10);
        MinimumSize=new Size(UI.S(760),UI.S(460));
        ClientSize=new Size(Math.Min(UI.S(1280),area.Width-UI.S(76)),Math.Min(UI.S(854),area.Height-UI.S(90)));
        var header=new Panel { Dock=DockStyle.Top, Height=UI.S(72) };
        var footer=new Panel { Dock=DockStyle.Bottom, Height=UI.S(66) };
        var title=new Label { AutoSize=true, Text=L.T("Comparar mejora"), Font=new Font("Segoe UI Semibold",14),
            Location=new Point(UI.S(19),UI.S(9)),ForeColor=Theme.Cur.TitleInk };
        var info=UI.Muted(model+"   ·   "+L.T("PNG guardado"));
        info.Location=new Point(UI.S(20),UI.S(39));
        header.Controls.AddRange(new Control[]{title,info});
        var zoomBar=new FlowLayoutPanel { Dock=DockStyle.Right,Width=UI.S(303),Padding=new Padding(0,UI.S(13),0,0),WrapContents=false };
        header.Controls.Add(zoomBar);
        Photo=new SplitPhoto(source,output) { Dock=DockStyle.Fill };
        var hint=UI.Muted("");
        hint.AutoSize=false;hint.Dock=DockStyle.Fill;hint.TextAlign=ContentAlignment.MiddleLeft;
        hint.Padding=new Padding(UI.S(18),0,0,0);
        var done=new Fancy { Text=L.T("Listo"),Kind=Fancy.Kinds.Primary,DialogResult=DialogResult.OK,
            Size=new Size(UI.S(115),UI.S(46)),Location=new Point(UI.S(5),UI.S(10)) };
        var right=new Panel { Dock=DockStyle.Right,Width=UI.S(135) };
        right.Controls.Add(done);
        footer.Controls.Add(hint);footer.Controls.Add(right);
        CancelButton=done;
        foreach(int z in new[]{0,1,2})
        {
            var button=new Fancy { Text=z==0?L.T("Ajustar"):(z*100)+" %", Tag=z,Size=new Size(UI.S(92),UI.S(44)),Margin=Padding.Empty };
            button.Click+=delegate { Photo.SetZoom(z); Photo.Focus(); };
            zoomBar.Controls.Add(button);
        }
        Photo.ZoomChanged=delegate {
            foreach(Fancy button in zoomBar.Controls)
                button.Kind=(int)button.Tag==Photo.Zoom ? Fancy.Kinds.Primary : Fancy.Kinds.Normal;
            hint.Text=Photo.Zoom==0 ? L.T("Arrastra la barra o usa ← y →. Usa la rueda para acercar.") :
                L.T("Arrastra la barra para comparar. Arrastra con el botón derecho para recorrer la foto.");
        };
        Photo.ZoomChanged();
        Controls.Add(Photo);Controls.Add(header);Controls.Add(footer);
        UI.Style(this);
        Shown+=delegate { Photo.Focus(); };
    }
}

class SplitPhoto : Control
{
    readonly Bitmap original, improved;
    Bitmap leftView, rightView;
    float fraction=.5f;
    PointF offset;
    Point last;
    bool sliding, panning;
    public int Zoom { get; private set; }
    public Action ZoomChanged;
    public SplitPhoto(Bitmap a,Bitmap b)
    {
        original=a; improved=b;
        DoubleBuffered=true; ResizeRedraw=true; TabStop=true;
        BackColor=Color.FromArgb(13,14,18);
        AccessibleName=L.T("Comparar original a la izquierda y mejora a la derecha");
        AccessibleRole=AccessibleRole.Slider;
        Cursor=Cursors.VSplit;
    }
    float ScaleFactor
    {
        get { return Zoom==0 ? Math.Min(Width/(float)improved.Width,Height/(float)improved.Height) : Zoom; }
    }
    static float Clamp(float x,float max) { return Math.Max(-max,Math.Min(max,x)); }
    Rectangle Frame
    {
        get
        {
            int w=Math.Max(1,(int)Math.Round(improved.Width*ScaleFactor));
            int h=Math.Max(1,(int)Math.Round(improved.Height*ScaleFactor));
            offset.X=Clamp(offset.X,Math.Max(0,(w-Width)/2f));
            offset.Y=Clamp(offset.Y,Math.Max(0,(h-Height)/2f));
            return new Rectangle((int)Math.Round((Width-w)/2f+offset.X),(int)Math.Round((Height-h)/2f+offset.Y),w,h);
        }
    }
    Rectangle VisiblePhoto { get { return Rectangle.Intersect(ClientRectangle,Frame); } }
    public void SetZoom(int level) { SetZoom(level,new Point(Width/2,Height/2)); }
    void SetZoom(int level, Point focus)
    {
        if(level==Zoom || level<0 || level>2) return;
        var old=Frame;
        Zoom=level;
        offset=PointF.Empty;
        var next=Frame;
        if(level>0 && old.Contains(focus))
            offset=new PointF(focus.X-next.X-(focus.X-old.X)*(next.Width/(float)old.Width),
                focus.Y-next.Y-(focus.Y-old.Y)*(next.Height/(float)old.Height));
        ResetViews();
        if(ZoomChanged!=null) ZoomChanged();
    }
    void ResetViews()
    {
        if(leftView!=null) leftView.Dispose();
        if(rightView!=null) rightView.Dispose();
        leftView=rightView=null;
        Invalidate();
    }
    protected override void Dispose(bool disposing) { if(disposing) ResetViews(); base.Dispose(disposing); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); ResetViews(); }
    protected override void OnMouseWheel(MouseEventArgs e) { SetZoom(Zoom+Math.Sign(e.Delta),e.Location); }
    void MoveBar(int x)
    {
        var r=VisiblePhoto;
        fraction=Math.Max(0,Math.Min(1,(x-r.Left)/(float)Math.Max(1,r.Width)));
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus(); last=e.Location;
        sliding=e.Button==MouseButtons.Left;
        panning=e.Button==MouseButtons.Right && Zoom>0;
        Capture=sliding||panning;
        if(sliding) MoveBar(e.X);
        if(panning) Cursor=Cursors.SizeAll;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(sliding) MoveBar(e.X);
        if(panning) { offset.X+=e.X-last.X;offset.Y+=e.Y-last.Y;last=e.Location;ResetViews(); }
    }
    protected override void OnMouseUp(MouseEventArgs e) { Capture=false; }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if(!Capture){ sliding=panning=false; Cursor=Cursors.VSplit; }
    }
    protected override bool IsInputKey(Keys key)
    {
        return key==Keys.Left || key==Keys.Right || key==Keys.Home || key==Keys.End || base.IsInputKey(key);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Left || e.KeyCode==Keys.Right)
            fraction=Math.Max(0,Math.Min(1,fraction+(e.KeyCode==Keys.Left?-.02f:.02f)));
        else if(e.KeyCode==Keys.Home) fraction=0;
        else if(e.KeyCode==Keys.End) fraction=1;
        else {base.OnKeyDown(e);return;}
        e.Handled=true; Invalidate();
    }
    // Una sola geometría para ambas vistas. Al mover el divisor solo se recortan los búferes.
    Bitmap RenderView(Bitmap image)
    {
        var view=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(view))
        using(var attr=new ImageAttributes())
        {
            var r=Frame;
            g.Clear(BackColor);
            if(r.Size==image.Size) g.DrawImageUnscaled(image,r.Location);
            else
            {
                g.InterpolationMode=Zoom==0?InterpolationMode.HighQualityBicubic:InterpolationMode.Bilinear;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                attr.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(image,r,0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
            }
        }
        return view;
    }
    void Badge(Graphics g,string label,Bitmap image,Rectangle area,bool right)
    {
        string text=label+"   ·   "+image.Width+" × "+image.Height;
        int w=TextRenderer.MeasureText(text,Font).Width+UI.S(22);
        if(area.Width<w+UI.S(42)) return;
        var r=new Rectangle(right?area.Right-w-UI.S(16):area.Left+UI.S(16),area.Y+UI.S(15),w,UI.S(32));
        using(var path=UI.RR(r,UI.S(9)))
        using(var b=new SolidBrush(Color.FromArgb(220,16,19,27))) g.FillPath(b,path);
        TextRenderer.DrawText(g,text,Font,r,right?Theme.Cur.Highlight:Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Width<1 || Height<1) return;
        if(leftView==null) leftView=RenderView(original);
        if(rightView==null) rightView=RenderView(improved);
        var g=e.Graphics;
        var r=VisiblePhoto;
        int x=r.X+(int)Math.Round(fraction*r.Width), y=r.Y+r.Height/2;
        var left=new Rectangle(r.X,r.Y,x-r.X,r.Height);
        var right=new Rectangle(x,r.Y,r.Right-x,r.Height);
        g.DrawImageUnscaled(rightView,0,0);
        var state=g.Save();
        g.SetClip(left,CombineMode.Intersect);
        g.DrawImageUnscaled(leftView,0,0);g.Restore(state);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Badge(g,L.T("Original"),original,left,false);
        Badge(g,L.T("Mejorada"),improved,right,true);
        using(var shadow=new Pen(Color.FromArgb(94,0,0,0),UI.S(5))) g.DrawLine(shadow,x,r.Top,x,r.Bottom);
        using(var line=new Pen(Color.White,UI.S(2))) g.DrawLine(line,x,r.Top,x,r.Bottom);
        int radius=UI.S(22);
        var grip=new Rectangle(x-radius,y-radius,2*radius,2*radius);
        using(var b=UI.Accent(grip,0)) g.FillEllipse(b,grip);
        using(var border=new Pen(Color.White,UI.S(2))) g.DrawEllipse(border,grip);
        using(var pen=new Pen(Theme.Cur.OnAccent,UI.S(2.5f)){LineJoin=LineJoin.Round})
            foreach(int sign in new[]{-1,1}) g.DrawLines(pen,new[]{new Point(x+sign*UI.S(5),y-UI.S(6)),new Point(x+sign*UI.S(11),y),new Point(x+sign*UI.S(5),y+UI.S(6))});
    }
}
