// Duo fondos: temas (Rosa, Café, Oscuro, Claro) y controles dibujados a mano para que todo siga el tema.
// Los controles heredan de Button cuando se pulsan: así siguen funcionando el teclado, la accesibilidad y BM_CLICK.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Theme
{
    public string Id, Name; public bool Dark;
    public Color Bg, Bg2, Side, Surface, SurfaceHi, Border, Fore, Muted, A1, A2, OnAccent, Bezel, Track;

    static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

    public Color Heading, LightL, LightR;
    public bool Lit { get { return !Heading.IsEmpty; } }
    public Color TitleInk { get { return Lit ? Heading : Fore; } }
    public Color Highlight { get { return Lit ? UI.Mix(A2,Color.White,.22f) : UI.Mix(A1,Color.White,.32f); } }
    static Color Hex(int rgb) { return Color.FromArgb(rgb | unchecked((int)0xff000000)); }

    static Theme StudioTheme(string id,string name,int bg,int side,int surface,int border,int muted,
        int start,int end,int ink,int heading,int left,int right)
    {
        return new Theme { Id=id,Name=name,Dark=true,Bg=Hex(bg),Bg2=Hex(surface),Side=Hex(side),
            Surface=Hex(surface),SurfaceHi=UI.Mix(Hex(surface),Hex(border),.55f),Border=Hex(border),
            Fore=UI.Mix(Color.White,Hex(heading),.24f),Muted=Hex(muted),A1=Hex(start),A2=Hex(end),
            OnAccent=Hex(ink),Bezel=Hex(bg),Track=Hex(border),Heading=Hex(heading),LightL=Hex(left),LightR=Hex(right) };
    }

    public static readonly Theme[] All =
    {
        new Theme { Id = "rosa", Name = L.T("Rosa"), Bg = C(253, 237, 241), Bg2 = C(250, 222, 231), Side = C(254, 244, 247), Surface = C(255, 255, 255),
            SurfaceHi = C(255, 236, 242), Border = C(243, 208, 219), Fore = C(52, 34, 42), Muted = C(132, 102, 114),
            A1 = C(255, 86, 142), A2 = C(255, 142, 108), OnAccent = Color.White, Bezel = Color.White, Track = C(245, 216, 225) },
        new Theme { Id = "cafe", Name = L.T("Café"), Bg = C(246, 238, 227), Bg2 = C(238, 225, 207), Side = C(250, 244, 235), Surface = C(255, 251, 245),
            SurfaceHi = C(244, 232, 216), Border = C(226, 207, 184), Fore = C(56, 38, 26), Muted = C(130, 106, 86),
            A1 = C(120, 70, 36), A2 = C(198, 134, 74), OnAccent = C(255, 249, 240), Bezel = C(74, 46, 28), Track = C(232, 216, 196) },
        new Theme { Id = "oscuro", Name = L.T("Oscuro"), Dark = true, Bg = C(34,35,38), Bg2 = C(30,31,34), Side = C(39,40,43), Surface = C(57,58,62),
            SurfaceHi = C(73,75,80), Border = C(79,81,85), Fore = C(244,245,248), Muted = C(186,190,198),
            A1 = C(43,113,213), A2 = C(55,134,232), OnAccent = Color.White, Bezel = C(28,30,34), Track = C(76,78,83) },
        new Theme { Id = "claro", Name = L.T("Claro"), Bg = C(243, 245, 249), Bg2 = C(232, 237, 245), Side = C(250, 251, 253), Surface = C(255, 255, 255),
            SurfaceHi = C(236, 242, 250), Border = C(216, 222, 232), Fore = C(26, 28, 34), Muted = C(100, 108, 122),
            A1 = C(0, 95, 184), A2 = C(0, 120, 215), OnAccent = Color.White, Bezel = Color.White, Track = C(218, 225, 236) },
        StudioTheme("cereza",L.T("Cereza"),0x28151e,0x341924,0x492633,0x693948,0xd7b8c3,
            0xdc1746,0xfa5873,0xffffff,0xffb5c7,0xff594d,0xdf6b90),
        StudioTheme("neon",L.T("Neón"),0x111124,0x1a192f,0x29263f,0x484367,0xc0bed4,
            0xce26fc,0x15dff3,0x100e24,0x63e8ff,0xf83bcf,0x16ceff),
        StudioTheme("jade",L.T("Jade"),0x0c221e,0x112e28,0x1a3932,0x366056,0xb1ccc2,
            0x12c493,0xe4bd49,0x08261e,0xe9cd77,0xffc04c,0x42bd92),
        StudioTheme("ambar",L.T("Ámbar"),0x211914,0x30221a,0x423023,0x684a34,0xd6baa1,
            0xff6600,0xffb000,0x311508,0xffdbac,0xff9321,0xe1945d),
        StudioTheme("aurora",L.T("Aurora"),0x0d1b28,0x102433,0x1b3443,0x345666,0xb0c8d1,
            0x0af1ce,0x1bb8fc,0x042034,0x76fbf1,0x26f7ca,0x4f97ff),
    };

    public static Theme Cur = All[2];
    public static Theme Find(string id) { return All.FirstOrDefault(t => t.Id == id) ?? All[2]; }
}

static class UI
{
    public static readonly float K = Graphics.FromHwnd(IntPtr.Zero).DpiX / 96f;
    public static int S(float v) { return (int)Math.Round(v * K); }
    static Theme T { get { return Theme.Cur; } }

    public static GraphicsPath RR(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1f, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static Color Mix(Color a, Color b, float t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static LinearGradientBrush Accent(RectangleF r, float lighten)
    {
        var a = Mix(T.A1, Color.White, lighten); var b = Mix(T.A2, Color.White, lighten);
        return new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), a, b, 0f);
    }

    // Halo suave del color de acento alrededor de r (se dibuja dentro del margen que deja el control).
    public static void Glow(Graphics g, RectangleF r, float rad, int size)
    {
        for (int k = size; k >= 1; k--)
            using (var p = RR(new RectangleF(r.X - k, r.Y - k + 1, r.Width + 2 * k, r.Height + 2 * k), rad + k))
            using (var b = new SolidBrush(Color.FromArgb(T.Dark ? 34 / k + 6 : 26 / k + 4, T.A1))) g.FillPath(b, p);
    }

    public static void Shadow(Graphics g, RectangleF r, float rad, int size)
    {
        for (int k = size; k >= 1; k--)
            using (var p = RR(new RectangleF(r.X - k, r.Y - k + 2, r.Width + 2 * k, r.Height + 2 * k), rad + k))
            using (var b = new SolidBrush(Color.FromArgb(T.Dark ? 40 / k : 14 / k + 1, T.Dark ? Color.Black : Mix(T.A1, Color.Black, 0.6f)))) g.FillPath(b, p);
    }

    // Fondo de la zona de la vista previa: degradado suave de arriba abajo. r = el área del control que pinta.
    public static LinearGradientBrush BgBrush(Rectangle r)
    {
        return new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, Math.Max(1, r.Width), Math.Max(2, r.Height + 2)), T.Bg, T.Bg2, 90f);
    }

    public enum Ico { None, Plus, Spark, Bookmark, Close, Menu, Folder, Sliders, Info, Exit }

    // Iconos dibujados con trazos: no dependen de que Windows tenga una fuente de iconos concreta.
    public static void Icon(Graphics g, Ico ic, RectangleF r, Color c, Brush fill)
    {
        float w = Math.Max(1.4f, K * 1.6f);
        using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, h = r.Width / 2;
            switch (ic)
            {
                case Ico.Plus:
                    g.DrawLine(pen, cx - h * 0.75f, cy, cx + h * 0.75f, cy); g.DrawLine(pen, cx, cy - h * 0.75f, cx, cy + h * 0.75f); break;
                case Ico.Close:
                    g.DrawLine(pen, cx - h * 0.55f, cy - h * 0.55f, cx + h * 0.55f, cy + h * 0.55f);
                    g.DrawLine(pen, cx + h * 0.55f, cy - h * 0.55f, cx - h * 0.55f, cy + h * 0.55f); break;
                case Ico.Menu:
                    for (int i = -1; i <= 1; i++) g.DrawLine(pen, cx - h * 0.8f, cy + i * h * 0.55f, cx + h * 0.8f, cy + i * h * 0.55f); break;
                case Ico.Bookmark:
                    g.DrawLines(pen, new[] { new PointF(cx - h * 0.55f, cy + h * 0.85f), new PointF(cx - h * 0.55f, cy - h * 0.85f),
                        new PointF(cx + h * 0.55f, cy - h * 0.85f), new PointF(cx + h * 0.55f, cy + h * 0.85f), new PointF(cx, cy + h * 0.4f),
                        new PointF(cx - h * 0.55f, cy + h * 0.85f) }); break;
                case Ico.Folder:
                    g.DrawLines(pen, new[] { new PointF(cx - h * 0.85f, cy - h * 0.6f), new PointF(cx - h * 0.2f, cy - h * 0.6f),
                        new PointF(cx, cy - h * 0.35f), new PointF(cx + h * 0.85f, cy - h * 0.35f), new PointF(cx + h * 0.85f, cy + h * 0.7f),
                        new PointF(cx - h * 0.85f, cy + h * 0.7f), new PointF(cx - h * 0.85f, cy - h * 0.6f) }); break;
                case Ico.Sliders:
                    for (int i = -1; i <= 1; i++)
                    {
                        float y = cy + i * h * 0.6f, k = cx + (i == 0 ? 0.35f : -0.35f) * h;
                        g.DrawLine(pen, cx - h * 0.85f, y, cx + h * 0.85f, y);
                        using (var b = new SolidBrush(c)) g.FillEllipse(b, k - h * 0.2f, y - h * 0.2f, h * 0.4f, h * 0.4f);
                    }
                    break;
                case Ico.Info:
                    g.DrawEllipse(pen, cx - h * 0.85f, cy - h * 0.85f, h * 1.7f, h * 1.7f);
                    g.DrawLine(pen, cx, cy - h * 0.1f, cx, cy + h * 0.45f);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - w * 0.7f, cy - h * 0.45f - w * 0.7f, w * 1.4f, w * 1.4f);
                    break;
                case Ico.Exit:
                    g.DrawLines(pen, new[] { new PointF(cx + h * 0.1f, cy - h * 0.8f), new PointF(cx - h * 0.8f, cy - h * 0.8f),
                        new PointF(cx - h * 0.8f, cy + h * 0.8f), new PointF(cx + h * 0.1f, cy + h * 0.8f) });
                    g.DrawLine(pen, cx - h * 0.25f, cy, cx + h * 0.85f, cy);
                    g.DrawLines(pen, new[] { new PointF(cx + h * 0.5f, cy - h * 0.35f), new PointF(cx + h * 0.85f, cy), new PointF(cx + h * 0.5f, cy + h * 0.35f) });
                    break;
                case Ico.Spark:
                    Spark(g, new PointF(cx - h * 0.15f, cy + h * 0.1f), h * 0.85f, fill ?? new SolidBrush(c));
                    Spark(g, new PointF(cx + h * 0.62f, cy - h * 0.6f), h * 0.36f, fill ?? new SolidBrush(c)); break;
            }
        }
    }

    // Estrella de 4 puntas (la «chispa» de la IA).
    public static void Spark(Graphics g, PointF c, float r, Brush b)
    {
        float q = r * 0.22f;
        using (var p = new GraphicsPath())
        {
            p.AddBeziers(new[] {
                new PointF(c.X, c.Y - r), new PointF(c.X + q * 0.4f, c.Y - q), new PointF(c.X + q, c.Y - q * 0.4f), new PointF(c.X + r, c.Y),
                new PointF(c.X + q, c.Y + q * 0.4f), new PointF(c.X + q * 0.4f, c.Y + q), new PointF(c.X, c.Y + r),
                new PointF(c.X - q * 0.4f, c.Y + q), new PointF(c.X - q, c.Y + q * 0.4f), new PointF(c.X - r, c.Y),
                new PointF(c.X - q, c.Y - q * 0.4f), new PointF(c.X - q * 0.4f, c.Y - q), new PointF(c.X, c.Y - r) });
            g.FillPath(b, p);
        }
    }

    // Rueda de carga: 8 rayos que se desvanecen; phase avanza con un temporizador.
    public static void Spinner(Graphics g, RectangleF r, Color c, int phase)
    {
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, ro = r.Width / 2, ri = ro * 0.45f;
        for (int i = 0; i < 8; i++)
        {
            double a = (i - phase) * Math.PI / 4;
            int alpha = 255 - ((i + 8) % 8) * 28;
            using (var p = new Pen(Color.FromArgb(Math.Max(40, alpha), c), Math.Max(1.5f, K * 1.7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(p, cx + (float)Math.Cos(a) * ri, cy + (float)Math.Sin(a) * ri, cx + (float)Math.Cos(a) * ro, cy + (float)Math.Sin(a) * ro);
        }
    }

    // Icono suelto para menús (16 px lógicos).
    public static Bitmap IconBmp(Ico ic)
    {
        int n = S(16);
        var b = new Bitmap(n, n);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1, 1, n - 2, n - 2);
            using (var br = Accent(r, 0f)) Icon(g, ic, r, T.Muted, br);
        }
        return b;
    }

    // Logotipo: dos pantallas superpuestas con el degradado del tema.
    public static Bitmap Logo(int size)
    {
        var b = new Bitmap(size, size);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float u = size / 32f;
            var back = new RectangleF(3 * u, 4 * u, 20 * u, 17 * u);
            var front = new RectangleF(10 * u, 11 * u, 20 * u, 17 * u);
            using (var p = RR(back, 4 * u)) using (var br = new SolidBrush(Mix(T.A2, Color.White, 0.25f))) g.FillPath(br, p);
            using (var p = RR(front, 4 * u)) using (var br = Accent(front, 0f)) g.FillPath(br, p);
        }
        return b;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    static int Ref(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

    // Barra de título del color del tema (Windows 11) y esquinas redondeadas en menús.
    public static void TitleBar(Form f)
    {
        if (!f.IsHandleCreated) return;
        try
        {
            int dark = T.Dark ? 1 : 0, cap = Ref(T.Side), txt = Ref(T.Fore);
            DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);
            DwmSetWindowAttribute(f.Handle, 35, ref cap, 4);
            DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);
        }
        catch (Exception) { } // Windows 10: se queda la barra normal
    }

    public static void RoundCorners(Control c)
    {
        try { int round = 2; DwmSetWindowAttribute(c.Handle, 33, ref round, 4); } catch (Exception) { }
    }

    public static Icon AppIcon()
    {
        using (var b = Logo(S(32)))
        {
            IntPtr h = b.GetHicon();
            var ic = (Icon)System.Drawing.Icon.FromHandle(h).Clone();
            DestroyIcon(h);
            return ic;
        }
    }

    // Pinta con el tema actual todo lo que no se dibuja solo: etiquetas atenuadas, separadores, cuadros numéricos.
    public static void Restyle(Control root)
    {
        foreach (Control c in root.Controls)
        {
            string tag = c.Tag as string;
            if (tag == "heading") c.ForeColor = T.TitleInk;
            else if (tag == "muted") c.ForeColor = T.Muted;
            else if (tag == "sep") c.BackColor = T.Border;
            else if (tag == "side") c.BackColor = T.Side;
            else if (tag == "bg") c.BackColor = T.Bg;
            else if (c is NumericUpDown) { c.BackColor = T.Surface; c.ForeColor = T.Fore; }
            Restyle(c);
            c.Invalidate();
        }
    }

    // Ventanas secundarias (configuración, avisos, calibración) con el tema.
    public static void Style(Form f)
    {
        f.BackColor = T.Side; f.ForeColor = T.Fore;
        f.HandleCreated += delegate { TitleBar(f); };
        Restyle(f);
    }

    public static Label Muted(string text)
    {
        return new Label { Text = text, AutoSize = true, ForeColor = T.Muted, Tag = "muted" };
    }

    public static Panel Sep(int width)
    {
        return new Panel { Width = width, Height = 1, BackColor = T.Border, Tag = "sep", Margin = new Padding(0, S(12), 0, S(12)) };
    }
}

// Botón con forma de píldora: normal, principal (degradado con halo), segmento, peligro.
class Fancy : Button
{
    public enum Kinds { Normal, Primary, Seg, Danger }
    Kinds kind;
    public Kinds Kind { get { return kind; } set { kind = value; Invalidate(); } }
    public UI.Ico Ico;
    bool selected, busy;
    public bool Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }
    public bool Busy { get { return busy; } set { if (busy != value) { busy = value; Invalidate(); } } }
    public int Phase;
    public bool IconOnly; // solo el icono; el texto queda como nombre accesible
    public Func<Color> Under; // color que hay detrás (para las esquinas)
    bool hot, down;
    public int G { get { return kind == Kinds.Seg ? 0 : UI.S(4); } } // margen para el halo

    public Fancy()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
    }

    public override Size GetPreferredSize(Size proposed)
    {
        string txt = IconOnly ? "" : Text;
        var t = txt.Length > 0 ? TextRenderer.MeasureText(txt, Font) : Size.Empty;
        int icon = Ico != UI.Ico.None ? UI.S(18) + (txt.Length > 0 ? UI.S(10) : 0) : 0;
        return new Size(t.Width + icon + UI.S(txt.Length > 0 ? 34 : 22) + 2 * G, UI.S(40) + 2 * G);
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        g.Clear(Under != null ? Under() : kind == Kinds.Seg ? T.Surface : Parent != null ? Parent.BackColor : T.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int gi = G;
        var r = new RectangleF(gi + 0.5f, gi + 0.5f, Width - 2 * gi - 1, Height - 2 * gi - 1);
        float rad = UI.S(kind == Kinds.Seg ? 8 : 10);
        bool acc = Enabled && (kind == Kinds.Primary || (kind == Kinds.Seg && selected));
        using (var p = UI.RR(r, rad))
        {
            if (acc)
            {
                if (kind == Kinds.Primary) UI.Glow(g, r, rad, gi);
                if (Text==L.T("Guardar como…") && (T.Id=="jade" || T.Id=="aurora"))
                {
                    using(var brush=new LinearGradientBrush(r,T.Id=="jade"?Color.FromArgb(212,167,43):T.A1,
                        T.Id=="jade"?Color.FromArgb(255,223,125):Color.FromArgb(113,126,255),0f)) g.FillPath(brush,p);
                }
                else using (var b = UI.Accent(r, hot ? 0.1f : 0f)) g.FillPath(b, p);
                if(T.Lit) using(var edge=new Pen(Color.FromArgb(140,T.Highlight),UI.S(1.5f))) g.DrawPath(edge,p);
                using (var hi = new LinearGradientBrush(r, Color.FromArgb(40, Color.White), Color.FromArgb(0, Color.White), 90f)) g.FillPath(hi, p);
            }
            else if (kind == Kinds.Danger)
                using (var b = new SolidBrush(hot ? Color.FromArgb(214, 58, 70) : Color.FromArgb(196, 46, 58))) g.FillPath(b, p);
            else if (kind == Kinds.Seg) { if (hot) using (var b = new SolidBrush(T.SurfaceHi)) g.FillPath(b, p); }
            else
            {
                using (var b = new SolidBrush(hot && Enabled ? T.SurfaceHi : T.Surface)) g.FillPath(b, p);
                if (busy)
                {
                    UI.Glow(g, r, rad, gi);
                    using (var b = new SolidBrush(Color.FromArgb(T.Dark ? 40 : 28, T.A1))) g.FillPath(b, p);
                    using (var br = UI.Accent(r, 0f)) using (var pen = new Pen(br, UI.S(2))) g.DrawPath(pen, p);
                }
                else using (var pen = new Pen(T.Border)) g.DrawPath(pen, p);
            }
            if (down) using (var d = new SolidBrush(Color.FromArgb(28, 0, 0, 0))) g.FillPath(d, p);
            if (Focused && ShowFocusCues)
                using (var f = new Pen(Color.FromArgb(160, T.A1), UI.S(2))) using (var fp = UI.RR(RectangleF.Inflate(r, -UI.S(3), -UI.S(3)), rad - 3)) g.DrawPath(f, fp);
        }
        Color tc = kind == Kinds.Danger ? Color.White : acc ? T.OnAccent : busy ? (T.Dark ? T.Fore : T.A1) : kind == Kinds.Seg ? T.Muted : T.Fore;
        if (!Enabled) tc = UI.Mix(T.Muted, T.Surface, 0.35f);
        string txt = IconOnly ? "" : Text;
        var ts = txt.Length > 0 ? TextRenderer.MeasureText(g, txt, Font, Size.Empty, TextFormatFlags.NoPadding) : Size.Empty;
        int iw = Ico != UI.Ico.None || busy ? UI.S(18) : 0, gap = iw > 0 && txt.Length > 0 ? UI.S(10) : 0;
        float x = r.X + (r.Width - iw - gap - ts.Width) / 2, cy = r.Y + r.Height / 2;
        var ir = new RectangleF(x, cy - UI.S(9), UI.S(18), UI.S(18));
        if (busy) UI.Spinner(g, ir, T.Dark ? T.A2 : T.A1, Phase);
        else if (Ico == UI.Ico.Spark && !acc) using (var b = UI.Accent(ir, 0f)) UI.Icon(g, Ico, ir, tc, b);
        else if (Ico != UI.Ico.None) UI.Icon(g, Ico, ir, tc, null);
        if (txt.Length > 0) TextRenderer.DrawText(g, txt, Font, new Point((int)(x + iw + gap), (int)(cy - ts.Height / 2f)), tc, TextFormatFlags.NoPadding);
    }
}

// Interruptor «Por pantalla | Extendido»: fondo de cápsula y dos segmentos.
class SegHost : Panel
{
    public SegHost() { DoubleBuffered = true; ResizeRedraw = true; Padding = new Padding(UI.S(4)); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = UI.RR(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), UI.S(11)))
        {
            using (var b = new SolidBrush(T.Surface)) g.FillPath(b, p);
            using (var pen = new Pen(T.Border)) g.DrawPath(pen, p);
        }
    }
}

// Deslizador con pista en degradado y tirador redondo (reemplaza al TrackBar gris de Windows).
class Slider : Control
{
    int min, max = 100, val;
    public int SmallChange = 1, LargeChange = 5;
    public event EventHandler ValueChanged;
    public int Minimum { get { return min; } set { min = value; if (val < min) Value = min; Invalidate(); } }
    public int Maximum { get { return max; } set { max = value; if (val > max) Value = max; Invalidate(); } }
    public int Value
    {
        get { return val; }
        set
        {
            int v = Math.Max(min, Math.Min(max, value));
            if (v == val) return;
            val = v; Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    bool hot, drag;

    public Slider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true; Height = UI.S(28); Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider;
    }

    int R { get { return UI.S(9); } }
    float Frac { get { return max == min ? 0 : (val - min) / (float)(max - min); } }
    float ThumbX { get { return R + 2 + Frac * (Width - 2 * R - 4); } }

    void SetFromX(int x)
    {
        float f = (x - R - 2) / (float)Math.Max(1, Width - 2 * R - 4);
        Value = min + (int)Math.Round(Math.Max(0, Math.Min(1, f)) * (max - min));
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); drag = true; SetFromX(e.X); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFromX(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { drag = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { Value += Math.Sign(e.Delta) * SmallChange; base.OnMouseWheel(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys k)
    {
        return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.Down: Value -= SmallChange; break;
            case Keys.Right: case Keys.Up: Value += SmallChange; break;
            case Keys.PageDown: Value -= LargeChange; break;
            case Keys.PageUp: Value += LargeChange; break;
            case Keys.Home: Value = min; break;
            case Keys.End: Value = max; break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : T.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
        float cy = Height / 2f, th = UI.S(6), x = ThumbX;
        var track = new RectangleF(R, cy - th / 2, Width - 2 * R, th);
        using (var p = UI.RR(track, th / 2)) using (var b = new SolidBrush(Enabled ? T.Track : UI.Mix(T.Track, T.Side, 0.5f))) g.FillPath(b, p);
        var fill = new RectangleF(R, cy - th / 2, Math.Max(th, x - R), th);
        if (Enabled) using (var p = UI.RR(fill, th / 2)) using (var b = UI.Accent(new RectangleF(R, fill.Y, Width - 2 * R, th), 0f)) g.FillPath(b, p);
        float r = R + (hot || drag ? 1 : 0);
        var knob = new RectangleF(x - r, cy - r, 2 * r, 2 * r);
        for (int k = 3; k >= 1; k--)
            using (var b = new SolidBrush(Color.FromArgb(T.Dark ? 60 / k : 24 / k, T.Dark ? T.A2 : Color.Black)))
                g.FillEllipse(b, RectangleF.Inflate(new RectangleF(knob.X, knob.Y + 1, knob.Width, knob.Height), k, k));
        using (var b = new SolidBrush(Enabled ? UI.Mix(T.A1, T.A2, Frac) : T.Muted)) g.FillEllipse(b, knob);
        using (var pen = new Pen(T.Dark ? Color.FromArgb(230, 255, 255, 255) : Color.White, UI.S(2.5f))) g.DrawEllipse(pen, RectangleF.Inflate(knob, -UI.S(1.2f), -UI.S(1.2f)));
        if (Focused && ShowFocusCues) using (var pen = new Pen(Color.FromArgb(120, T.A1), UI.S(2))) g.DrawEllipse(pen, RectangleF.Inflate(knob, UI.S(3), UI.S(3)));
    }

    protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
    class Acc : ControlAccessibleObject
    {
        readonly Slider s;
        public Acc(Slider s) : base(s) { this.s = s; }
        public override string Value { get { return s.Value.ToString(); } set { int v; if (int.TryParse(value, out v)) s.Value = v; } }
        public override AccessibleRole Role { get { return AccessibleRole.Slider; } }
    }
}

// Desplegable propio: caja redondeada y lista como menú con el tema (el ComboBox de Windows
// se pinta a sí mismo en blanco o gris según el momento, y no sigue los temas).
class Picker : Button
{
    public readonly List<string> Items = new List<string>();
    int idx = -1;
    bool hot;
    public event EventHandler SelectedIndexChanged, DropDown, DropDownClosed;
    public event Action<int, Rectangle> ItemHover; // opción bajo el ratón y su rectángulo dentro de la lista
    public bool DroppedDown { get; private set; }
    public int SelectedIndex
    {
        get { return idx; }
        set
        {
            if (value < -1 || value >= Items.Count || value == idx) return;
            idx = value; Text = idx >= 0 ? Items[idx] : ""; Invalidate();
            if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    public object SelectedItem { get { return idx >= 0 ? Items[idx] : null; } }

    public Picker()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        Height = UI.S(38); AccessibleRole = AccessibleRole.ComboBox;
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Open(); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down)) Open();
        else if (e.KeyCode == Keys.Down) SelectedIndex = Math.Min(Items.Count - 1, idx + 1);
        else if (e.KeyCode == Keys.Up) SelectedIndex = Math.Max(0, idx - 1);
        base.OnKeyDown(e);
    }

    public void Open()
    {
        if (Items.Count == 0 || DroppedDown) return;
        var m = new ContextMenuStrip { Renderer = new MenuRenderer(), Font = Font, ShowImageMargin = true, ShowCheckMargin = false };
        m.Padding = new Padding(UI.S(4));
        for (int i = 0; i < Items.Count; i++)
        {
            int k = i;
            var it = new ToolStripMenuItem(Items[i]) { Checked = i == idx, AutoSize = false, Width = Width, Height = UI.S(34) };
            it.Click += delegate { SelectedIndex = k; };
            it.MouseEnter += delegate { if (ItemHover != null) ItemHover(k, it.Bounds); };
            m.Items.Add(it);
        }
        m.MinimumSize = new Size(Width, 0);
        m.Opened += delegate { UI.RoundCorners(m); };
        m.Closed += delegate
        {
            DroppedDown = false; Invalidate();
            if (DropDownClosed != null) DropDownClosed(this, EventArgs.Empty);
            BeginInvoke((Action)m.Dispose);
        };
        DroppedDown = true; Invalidate();
        if (DropDown != null) DropDown(this, EventArgs.Empty);
        m.Show(this, new Point(0, Height + UI.S(2)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : T.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        using (var p = UI.RR(r, UI.S(9)))
        {
            using (var b = new SolidBrush(hot || DroppedDown ? T.SurfaceHi : T.Surface)) g.FillPath(b, p);
            using (var pen = new Pen(Focused || DroppedDown ? UI.Mix(T.Border, T.A1, 0.6f) : T.Border)) g.DrawPath(pen, p);
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(UI.S(14), 0, Width - UI.S(44), Height), Enabled ? T.Fore : T.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        float cx = Width - UI.S(20), cy = Height / 2f, h = UI.S(4);
        using (var pen = new Pen(T.Muted, UI.S(1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pen, DroppedDown
                ? new[] { new PointF(cx - h, cy + h / 2), new PointF(cx, cy - h / 2), new PointF(cx + h, cy + h / 2) }
                : new[] { new PointF(cx - h, cy - h / 2), new PointF(cx, cy + h / 2), new PointF(cx + h, cy - h / 2) });
    }
}

// Caja redondeada para un NumericUpDown, con flechas propias (las de Windows son grises en cualquier tema).
class SpinHost : Panel
{
    public readonly NumericUpDown N;
    readonly Timer rep = new Timer();
    int dir;
    readonly Panel clip = new Panel();
    public SpinHost(NumericUpDown n, int width)
    {
        N = n; DoubleBuffered = true; ResizeRedraw = true;
        Size = new Size(width, UI.S(38)); Margin = n.Margin; Cursor = Cursors.Default;
        n.BorderStyle = BorderStyle.None; n.Margin = Padding.Empty; n.TextAlign = HorizontalAlignment.Left;
        n.BackColor = Theme.Cur.Surface; n.ForeColor = Theme.Cur.Fore;
        // Las flechas grises de Windows quedan fuera del recorte: se dibujan unas propias.
        clip.Controls.Add(n);
        Controls.Add(clip);
        n.GotFocus += delegate { Invalidate(); }; n.LostFocus += delegate { Invalidate(); };
        n.EnabledChanged += delegate { Invalidate(); };
        rep.Tick += delegate { rep.Interval = 60; Step(); };
        AccessibleName = n.AccessibleName;
        Place();
    }
    void Place()
    {
        if (N == null) return;
        clip.BackColor = Theme.Cur.Surface;
        clip.Bounds = new Rectangle(UI.S(12), (Height - N.Height) / 2, Width - UI.S(12) - UI.S(34), N.Height);
        N.Location = Point.Empty;
        N.Width = clip.Width + (N.Controls.Count > 0 ? N.Controls[0].Width + 4 : 20);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Place(); }
    Rectangle Arrows { get { return new Rectangle(Width - UI.S(32), 0, UI.S(32), Height); } }
    void Step() { if (!N.Enabled) return; if (dir > 0) N.UpButton(); else N.DownButton(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Arrows.Contains(e.Location)) { dir = e.Y < Height / 2 ? 1 : -1; Step(); rep.Interval = 400; rep.Start(); N.Focus(); }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) { rep.Stop(); base.OnMouseUp(e); }
    protected override void OnMouseMove(MouseEventArgs e) { Cursor = Arrows.Contains(e.Location) ? Cursors.Hand : Cursors.IBeam; base.OnMouseMove(e); }
    protected override void Dispose(bool d) { if (d) rep.Dispose(); base.Dispose(d); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        if (N.BackColor != T.Surface) { N.BackColor = T.Surface; N.ForeColor = T.Fore; clip.BackColor = T.Surface; }
        g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = UI.RR(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), UI.S(9)))
        {
            using (var b = new SolidBrush(T.Surface)) g.FillPath(b, p);
            using (var pen = new Pen(N.Focused ? UI.Mix(T.Border, T.A1, 0.6f) : T.Border)) g.DrawPath(pen, p);
        }
        float cx = Width - UI.S(17), h = UI.S(4);
        Color c = N.Enabled ? T.Muted : UI.Mix(T.Muted, T.Surface, 0.5f);
        using (var pen = new Pen(c, UI.S(1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            float y1 = Height / 2f - UI.S(6), y2 = Height / 2f + UI.S(6);
            g.DrawLines(pen, new[] { new PointF(cx - h, y1 + h / 2), new PointF(cx, y1 - h / 2), new PointF(cx + h, y1 + h / 2) });
            g.DrawLines(pen, new[] { new PointF(cx - h, y2 - h / 2), new PointF(cx, y2 + h / 2), new PointF(cx + h, y2 - h / 2) });
        }
    }
}

// Casilla redondeada con marca en el color de acento.
class Check : Button
{
    bool on;
    public event EventHandler CheckedChanged;
    public bool Checked { get { return on; } set { if (on == value) return; on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
    public Check(string text)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Text = text; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand; AutoSize = true;
        AccessibleRole = AccessibleRole.CheckButton;
    }
    public override Size GetPreferredSize(Size p)
    {
        var t = TextRenderer.MeasureText(Text, Font);
        return new Size(t.Width + UI.S(34), Math.Max(UI.S(28), t.Height + UI.S(6)));
    }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
    class Acc : ButtonBaseAccessibleObject
    {
        readonly Check c;
        public Acc(Check c) : base(c) { this.c = c; }
        public override AccessibleStates State { get { return base.State | (c.Checked ? AccessibleStates.Checked : 0); } }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = UI.S(18), y = (Height - s) / 2f;
        var r = new RectangleF(1, y, s, s);
        using (var p = UI.RR(r, UI.S(5)))
        {
            if (on) using (var b = UI.Accent(r, 0f)) g.FillPath(b, p);
            else
            {
                using (var b = new SolidBrush(T.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(UI.Mix(T.Border, T.Muted, 0.4f), UI.S(1.4f))) g.DrawPath(pen, p);
            }
        }
        if (on) using (var pen = new Pen(T.OnAccent, UI.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pen, new[] { new PointF(r.X + s * 0.25f, r.Y + s * 0.52f), new PointF(r.X + s * 0.43f, r.Y + s * 0.7f), new PointF(r.X + s * 0.76f, r.Y + s * 0.32f) });
        if (Focused && ShowFocusCues) using (var pen = new Pen(Color.FromArgb(140, T.A1), UI.S(1.5f))) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(g, Text, Font, new Point((int)(s + UI.S(10)), (Height - TextRenderer.MeasureText(Text, Font).Height) / 2), Enabled ? T.Fore : T.Muted);
    }
}

// Miniatura de la biblioteca: imagen con esquinas redondeadas, anillo de acento si está elegida y ✕ para borrar.
class Thumb : Button
{
    public event EventHandler DeleteClicked;
    bool selected, hot, hotX, downOnX;
    public bool Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }
    public string TipFile = "", TipX = L.T("Eliminar esta imagen");
    public ToolTip Tip;

    public Thumb()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
    }
    Rectangle XRect { get { return new Rectangle(Width - UI.S(26), UI.S(6), UI.S(20), UI.S(20)); } }

    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = hotX = downOnX = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool x = XRect.Contains(e.Location);
        if (x != hotX) { hotX = x; Invalidate(); if (Tip != null) Tip.SetToolTip(this, x ? TipX : TipFile); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseDown(MouseEventArgs e) { downOnX = XRect.Contains(e.Location); base.OnMouseDown(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete && DeleteClicked != null) DeleteClicked(this, e);
        base.OnKeyDown(e);
    }
    protected override void OnClick(EventArgs e)
    {
        bool x = downOnX; downOnX = false;
        if (x) { if (DeleteClicked != null) DeleteClicked(this, e); }
        else base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : T.Side); g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var r = new RectangleF(UI.S(2), UI.S(2), Width - UI.S(4) - 1, Height - UI.S(4) - 1);
        float rad = UI.S(9);
        using (var p = UI.RR(r, rad))
        {
            var img = BackgroundImage;
            if (img != null)
            {
                float k = Math.Max(r.Width / img.Width, r.Height / img.Height);
                float w = img.Width * k, h = img.Height * k;
                g.SetClip(p);
                g.DrawImage(img, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
                if (hot && !hotX) using (var b = new SolidBrush(Color.FromArgb(28, Color.White))) g.FillPath(b, p);
                g.ResetClip();
            }
            else using (var b = new SolidBrush(T.SurfaceHi)) g.FillPath(b, p);
            if (selected)
            {
                using (var o = UI.RR(RectangleF.Inflate(r, UI.S(1), UI.S(1)), rad + 1)) using (var b = UI.Accent(r, 0f)) using (var pen = new Pen(b, UI.S(2.5f))) g.DrawPath(pen, o);
            }
            else using (var pen = new Pen(Color.FromArgb(T.Dark ? 70 : 120, T.Border))) g.DrawPath(pen, p);
        }
        var xr = XRect;
        using (var b = new SolidBrush(hotX ? Color.FromArgb(222, 56, 68) : Color.FromArgb(205, T.Surface))) g.FillEllipse(b, xr);
        UI.Icon(g, UI.Ico.Close, new RectangleF(xr.X + UI.S(3), xr.Y + UI.S(3), xr.Width - UI.S(6), xr.Height - UI.S(6)), hotX ? Color.White : T.Fore, null);
        if (Focused && ShowFocusCues) using (var pen = new Pen(Color.FromArgb(160, T.A1), UI.S(1.5f)) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

// Tarjeta de progreso de «Mejorar»: texto, barra en degradado, porcentaje, tiempo restante y Cancelar.
class ProgressCard : Control
{
    public string Line = ""; public int Pct; public string Eta = "";
    public readonly Fancy Cancel = new Fancy { Text = L.T("Cancelar"), Ico = UI.Ico.Close };
    public ProgressCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = UI.S(104);
        Cancel.Under = () => Theme.Cur.Surface;
        Cancel.Size = Cancel.GetPreferredSize(Size.Empty);
        Controls.Add(Cancel);
        Layout += delegate { Cancel.Location = new Point(Width - Cancel.Width - UI.S(24), (Height - Cancel.Height) / 2); };
    }
    public void Set(string line, int pct, string eta) { Line = line; Pct = pct; Eta = eta; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        if (Parent != null)
            using (var b = UI.BgBrush(Parent.ClientRectangle)) { g.TranslateTransform(-Left, -Top); g.FillRectangle(b, Parent.ClientRectangle); g.ResetTransform(); }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int m = UI.S(8);
        var r = new RectangleF(m, m, Width - 2 * m - 1, Height - 2 * m - 1);
        float rad = UI.S(14);
        UI.Shadow(g, r, rad, m);
        using (var p = UI.RR(r, rad))
        {
            using (var b = new SolidBrush(T.Surface)) g.FillPath(b, p);
            using (var pen = new Pen(T.Border)) g.DrawPath(pen, p);
        }
        float x = r.X + UI.S(20), right = Cancel.Left - UI.S(24);
        var ir = new RectangleF(x, r.Y + UI.S(14), UI.S(22), UI.S(22));
        using (var b = UI.Accent(ir, 0f)) UI.Icon(g, UI.Ico.Spark, ir, T.A1, b);
        using (var f = new Font(Font.FontFamily, Font.Size * 1.05f, FontStyle.Bold))
            TextRenderer.DrawText(g, Line, f, new Rectangle((int)(x + UI.S(32)), (int)ir.Y, (int)(right - x - UI.S(32)), (int)ir.Height), T.Fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        string pct = Pct + " %";
        var ps = TextRenderer.MeasureText(pct, Font);
        var es = TextRenderer.MeasureText(Eta, Font);
        float by = r.Y + UI.S(56), bh = UI.S(8);
        float bw = right - x - ps.Width - UI.S(20) - es.Width - UI.S(12);
        var bar = new RectangleF(x, by, Math.Max(UI.S(40), bw), bh);
        using (var p = UI.RR(bar, bh / 2)) using (var b = new SolidBrush(T.Track)) g.FillPath(b, p);
        var fill = new RectangleF(bar.X, bar.Y, Math.Max(bh, bar.Width * Pct / 100f), bh);
        using (var p = UI.RR(fill, bh / 2))
        {
            using (var b = UI.Accent(bar, 0f)) g.FillPath(b, p);
            g.SetClip(p);
            using (var pen = new Pen(Color.FromArgb(70, Color.White), 1))
                for (int i = 1; i < 10; i++) g.DrawLine(pen, bar.X + bar.Width * i / 10f, bar.Y + 1, bar.X + bar.Width * i / 10f, bar.Bottom - 1);
            g.ResetClip();
        }
        // punto brillante en la punta
        using (var b = new SolidBrush(Color.FromArgb(200, Color.White))) g.FillEllipse(b, fill.Right - bh * 0.9f, by + bh * 0.2f, bh * 0.6f, bh * 0.6f);
        var pill = new RectangleF(bar.Right + UI.S(12), by + bh / 2 - (ps.Height + UI.S(6)) / 2f, ps.Width + UI.S(14), ps.Height + UI.S(6));
        using (var p = UI.RR(pill, pill.Height / 2))
        using (var b = new SolidBrush(Color.FromArgb(T.Dark ? 60 : 36, T.A1))) g.FillPath(b, p);
        TextRenderer.DrawText(g, pct, Font, Rectangle.Round(pill), T.Dark ? T.A2 : T.A1, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, Eta, Font, new Point((int)(pill.Right + UI.S(12)), (int)(by + bh / 2 - es.Height / 2f)), T.Muted);
    }
}

// Menú ☰ con el tema: fondo, selección redondeada, separadores y marcas.
class MenuRenderer : ToolStripProfessionalRenderer
{
    public MenuRenderer() : base(new Colors()) { RoundedEdges = false; }
    static Theme T { get { return Theme.Cur; } }
    class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Cur.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Cur.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Cur.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Cur.Surface; } }
        public override Color MenuBorder { get { return Theme.Cur.Surface; } } // el borde redondeado lo pone Windows 11
        public override Color SeparatorDark { get { return Theme.Cur.Border; } }
        public override Color SeparatorLight { get { return Theme.Cur.Surface; } }
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(UI.S(4), 1, e.Item.Width - UI.S(8), e.Item.Height - 2);
        using (var p = UI.RR(r, UI.S(6))) using (var b = new SolidBrush(T.SurfaceHi)) g.FillPath(b, p);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? T.Fore : T.Muted;
        base.OnRenderItemText(e);
    }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = T.Muted; base.OnRenderArrow(e); }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = e.ImageRectangle; float s = Math.Min(r.Width, r.Height);
        using (var pen = new Pen(T.A1, UI.S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pen, new[] { new PointF(r.X + s * 0.2f, r.Y + s * 0.52f), new PointF(r.X + s * 0.42f, r.Y + s * 0.74f), new PointF(r.X + s * 0.82f, r.Y + s * 0.3f) });
    }
}

// Tarjeta de tema en «Configuración»: una ventana en miniatura con los colores de ese tema.
class ThemeCard : Button
{
    readonly Theme t;
    bool hot;
    public ThemeCard(Theme t)
    {
        this.t = t;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        Size = new Size(UI.S(115), UI.S(101)); Text = t.Name; AccessibleName = L.T("Tema ") + t.Name;
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var C = Theme.Cur; var g = e.Graphics;
        g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        bool sel = C == t;
        var r = new RectangleF(UI.S(3), UI.S(3), Width - UI.S(6) - 1, UI.S(68));
        using (var p = UI.RR(r, UI.S(10)))
        {
            using (var b = new LinearGradientBrush(r, t.Bg, t.Bg2, 90f)) g.FillPath(b, p);
            g.SetClip(p);
            using (var b = new SolidBrush(t.Side)) g.FillRectangle(b, r.X, r.Y, r.Width * 0.3f, r.Height);
            using (var pen = new Pen(t.Border)) g.DrawLine(pen, r.X + r.Width * 0.3f, r.Y, r.X + r.Width * 0.3f, r.Bottom);
            // dos «pantallas» y un botón de acento
            var m1 = new RectangleF(r.X + r.Width * 0.38f, r.Y + r.Height * 0.3f, r.Width * 0.28f, r.Height * 0.32f);
            var m2 = new RectangleF(r.X + r.Width * 0.68f, r.Y + r.Height * 0.38f, r.Width * 0.26f, r.Height * 0.32f);
            foreach (var m in new[] { m1, m2 })
                using (var mp = UI.RR(m, UI.S(3)))
                using (var b = new LinearGradientBrush(m, UI.Mix(t.A1,t.Bg,.26f), UI.Mix(t.A2,t.Fore,.2f), 30f)) g.FillPath(b, mp);
            var pill = new RectangleF(r.X + UI.S(8), r.Bottom - UI.S(20), r.Width * 0.3f - UI.S(14), UI.S(10));
            using (var pp = UI.RR(pill, UI.S(5))) using (var b = new LinearGradientBrush(pill, t.A1, t.A2, 0f)) g.FillPath(b, pp);
            for (int i = 0; i < 3; i++)
                using (var b = new SolidBrush(t.Surface)) using (var pp = UI.RR(new RectangleF(r.X + UI.S(8), r.Y + UI.S(10) + i * UI.S(12), r.Width * 0.3f - UI.S(14), UI.S(7)), UI.S(3))) g.FillPath(b, pp);
            g.ResetClip();
            using (var pen = new Pen(sel ? Color.Transparent : C.Border)) g.DrawPath(pen, p);
        }
        if (sel)
            using (var o = UI.RR(RectangleF.Inflate(r, UI.S(1.5f), UI.S(1.5f)), UI.S(11))) using (var b = UI.Accent(r, 0f)) using (var pen = new Pen(b, UI.S(2.5f))) g.DrawPath(pen, o);
        else if (hot)
            using (var o = UI.RR(RectangleF.Inflate(r, UI.S(1), UI.S(1)), UI.S(11))) using (var pen = new Pen(UI.Mix(C.Border, C.A1, 0.5f), UI.S(1.5f))) g.DrawPath(pen, o);
        var tr = new Rectangle(0, (int)r.Bottom + UI.S(6), Width, Height - (int)r.Bottom - UI.S(6));
        using (var f = new Font(Font, sel ? FontStyle.Bold : FontStyle.Regular))
            TextRenderer.DrawText(g, (sel ? "✓ " : "") + t.Name, f, tr, sel ? C.Fore : C.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top);
        if (Focused && ShowFocusCues) using (var pen = new Pen(Color.FromArgb(140, C.A1)) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
