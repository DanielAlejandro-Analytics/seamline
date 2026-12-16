using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed class StudioProgress : Panel
{
    public readonly Fancy Cancel = new Fancy { Text = L.T("Cancelar") };
    public int Pct { get; private set; }
    static Color Cyan { get { return Theme.Cur.Lit ? Theme.Cur.Highlight : Color.FromArgb(100,225,248); } }
    static Color Violet { get { return Theme.Cur.Lit ? Theme.Cur.A1 : Color.FromArgb(152,113,255); } }
    static readonly Color Muted = Color.FromArgb(192, 199, 217);
    Bitmap glass, sample;
    string model = "", line = "", eta = "", original = "", goal = "";
    int phase;
    bool stopping;

    public StudioProgress()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(32, 35, 47);
        Size = new Size(UI.S(620), UI.S(320));
        Cancel.Under = () => BackColor;
        Controls.Add(Cancel);
        AccessibleRole = AccessibleRole.Grouping;
        Layout += delegate {
            int w = Math.Min(Width, UI.S(132)), h = Math.Min(UI.S(44), Height * 15 / 100);
            Cancel.Bounds = new Rectangle((Width - w) / 2, Height * 84 / 100, w, h);
        };
        PerformLayout();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 2 || Height < 2) return;
        using (var path = UI.RR(ClientRectangle, Math.Min(Width / 620f, Height / 320f) * 18))
            Region = new Region(path);
    }

    static string Dimensions(Size size) { return size.Width + " × " + size.Height; }

    public void Begin(string name, Size input, Size output) { Begin(name, input, output, null); }

    public void Begin(string name, Size input, Size output, Image source)
    {
        ReleaseImages();
        model = name ?? "";
        original = L.T("Original   ") + Dimensions(input);
        goal = L.T("Objetivo   ") + Dimensions(output);
        stopping = false;
        phase = 0;
        Cancel.Enabled = true;
        Set(L.T("Preparando imagen…"), 0, "");
        // Captura solo la pintura del padre, nunca sus controles hijos ni el escritorio.
        if (Parent != null && Width > 0 && Height > 0 && Parent.ClientSize.Width > 0 && Parent.ClientSize.Height > 0)
        {
            using (var crop = new Bitmap(Width, Height))
            using (var g = Graphics.FromImage(crop))
            using (var args = new PaintEventArgs(g, Bounds))
            {
                g.TranslateTransform(-Left, -Top);
                InvokePaintBackground(Parent, args);
                InvokePaint(Parent, args);
                glass = new Bitmap(crop, 34, 18);
            }
        }
        // La inferencia aún no ha terminado. Mostrar el original, sin simular el resultado.
        if (source != null)
        {
            sample = new Bitmap(UI.S(560), UI.S(92));
            using (var g = Graphics.FromImage(sample))
            {
                float k = Math.Max(sample.Width / (float)source.Width, sample.Height / (float)source.Height);
                float w = sample.Width / k, h = sample.Height / k;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(source, new Rectangle(0, 0, sample.Width, sample.Height),
                    (source.Width - w) / 2, (source.Height - h) / 2, w, h, GraphicsUnit.Pixel);
            }
        }
    }

    public void Set(string message, int percent, string estimate)
    {
        line = message ?? "";
        eta = estimate ?? "";
        Pct = Math.Max(0, Math.Min(100, percent));
        stopping = line == L.T("Cancelando…");
        if (!stopping)
            phase = line == L.T("Guardando PNG…") ? 2 :
                (line == L.T("Preparando el modelo…") || line == L.T("Preparando imagen…")) ? 0 : 1;
        Cancel.Enabled = !stopping;
        AccessibleName = line + " " + Pct + " % " + eta;
        Invalidate();
    }

    static void LabelAt(Graphics g, string text, RectangleF box, float size, Color color, bool bold, bool center)
    {
        using (var f = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(color))
        using (var fmt = new StringFormat { Alignment = center ? StringAlignment.Center : StringAlignment.Near,
            LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(text, f, b, box, fmt);
    }

    static void Badge(Graphics g, string text, float x, Color c)
    {
        var r = new RectangleF(x, 115, 190, 25);
        using (var shape = UI.RR(r, 6))
        using (var b = new SolidBrush(Color.FromArgb(208, 15, 20, 30)))
        using (var p = new Pen(Color.FromArgb(145, c)))
        {
            g.FillPath(b, shape);
            g.DrawPath(p, shape);
        }
        LabelAt(g, text, r, 13, c, true, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(Width / 620f, Height / 320f);
        var bounds = new RectangleF(1, 1, 618, 318);
        if (glass != null) g.DrawImage(glass, new RectangleF(-20, -12, 660, 344));
        using (var tint = new LinearGradientBrush(bounds, Theme.Cur.Lit ? Color.FromArgb(208,Theme.Cur.Side) : Color.FromArgb(204,34,37,47), Theme.Cur.Lit ? Color.FromArgb(232,Theme.Cur.Bg) : Color.FromArgb(232,26,28,43), 85f))
            g.FillRectangle(tint, 0, 0, 620, 320);
        using (var shape = UI.RR(bounds, 17))
        using (var edge = new LinearGradientBrush(bounds, Color.FromArgb(182, Violet), Color.FromArgb(168, Cyan), 24f))
        using (var pen = new Pen(edge, 1.7f))
            g.DrawPath(pen, shape);
        var spark = new RectangleF(30, 16, 24, 24);
        using (var b = new LinearGradientBrush(spark, Violet, Cyan, 0f)) UI.Icon(g, UI.Ico.Spark, spark, Cyan, b);
        LabelAt(g, stopping ? L.T("Cancelando mejora…") : L.T("Mejorando imagen con IA"), new RectangleF(62, 10, 306, 34), 21, Color.White, true, false);
        LabelAt(g, model, new RectangleF(373, 10, 217, 34), 18, Cyan, true, true);

        var strip = new RectangleF(30, 57, 560, 92);
        using (var path = UI.RR(strip, 10))
        using (var pen = new Pen(Color.FromArgb(92, Color.White)))
        {
            var state = g.Save();
            g.SetClip(path);
            if (sample != null) g.DrawImage(sample, strip);
            g.Restore(state);
            g.DrawPath(pen, path);
        }
        Badge(g, original, 40, Color.White);
        Badge(g, goal, 390, Cyan);

        var ring = new RectangleF(66, 163, 62, 62);
        using (var track = new Pen(Color.FromArgb(48, Color.White), 6)) g.DrawEllipse(track, ring);
        if (Pct > 0)
        using (var grad = new LinearGradientBrush(ring, Violet, Cyan, -32f))
        using (var pen = new Pen(grad, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(pen, ring, -90, 3.6f * Pct);
        LabelAt(g, Pct + "%", ring, 16, Cyan, true, true);
        string[] steps = { L.T("Preparación de la imagen"), L.T("Escalado por bloques"), L.T("Guardado del PNG") };
        for (int i = 0; i < 3; i++)
        {
            int y = 161 + i * 22;
            Color ink = i < phase ? Color.FromArgb(101, 226, 183) : i == phase ? Cyan : Muted;
            if (i < phase)
            {
                using (var p = new Pen(ink, 2)) g.DrawLines(p, new Point[] { new Point(164,y+11), new Point(168,y+15), new Point(176,y+6) });
            }
            else
            {
                using (var p = new Pen(ink, 1.5f)) g.DrawEllipse(p, 165, y+6, 10, 10);
                if (i == phase) using (var b = new SolidBrush(ink)) g.FillEllipse(b, 168, y+9, 4, 4);
            }
            LabelAt(g, i == phase ? line : steps[i], new RectangleF(186, y, 404, 22), 14, i == phase ? Color.White : Muted, i == phase, false);
        }
        var bar = new RectangleF(30, 237, 560, 8);
        using (var path = UI.RR(bar, 4))
        using (var track = new SolidBrush(Color.FromArgb(42, Color.White))) g.FillPath(track, path);
        if (Pct > 0)
        {
            var fill = new RectangleF(30, 237, 5.6f * Pct, 8);
            using (var path = UI.RR(fill, 4))
            using (var b = new LinearGradientBrush(fill, Violet, Cyan, 0f)) g.FillPath(b, path);
        }
        LabelAt(g, eta, new RectangleF(30, 248, 445, 20), 13, Muted, false, false);
        LabelAt(g, string.Format(L.T("Fase {0} de 3"),phase+1), new RectangleF(496, 248, 94, 20), 13, Muted, false, true);
    }

    void ReleaseImages()
    {
        if (sample != null) { sample.Dispose(); sample = null; }
        if (glass != null) { glass.Dispose(); glass = null; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) ReleaseImages();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleaseImages();
        base.Dispose(disposing);
    }
}

