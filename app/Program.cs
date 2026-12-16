// Duo fondos: fondo por pantalla o una imagen extendida entre varias pantallas,
// corrigiendo desnivel y escalado distinto (p. ej. 1440p al 100 % junto a 4K al 150 %).
// Compila con el csc.exe que trae Windows (ver build.ps1).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Duo fondos Rust Alpha 1")]
[assembly: System.Reflection.AssemblyProduct("Duo fondos")]
[assembly: System.Reflection.AssemblyVersion("3.0.0.1")]
[assembly: System.Reflection.AssemblyFileVersion("3.0.0.1")]

[StructLayout(LayoutKind.Sequential)]
struct RECT { public int Left, Top, Right, Bottom; }

[StructLayout(LayoutKind.Sequential)]
struct PT { public int X, Y; }

// API de Windows para fondos por monitor. Solo se declaran los métodos usados, en orden de vtable.
[ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint monitorIndex);
    uint GetMonitorDevicePathCount();
    RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
    void SetBackgroundColor(uint color);
    uint GetBackgroundColor();
    void SetPosition(int position);
}

[ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
class DesktopWallpaperClass { }

class Mon
{
    public string Id, Name;
    public Rectangle R;   // píxeles físicos (lo que recibe el fondo)
    public float Scale;   // escalado de Windows: 1 = 100 %, 1.5 = 150 %
    public Rectangle L;   // tamaño "real" en píxeles lógicos: misma unidad física en todas las pantallas
    public int B, Sat, T, M; // corrección de color del fondo, -50..50: brillo, saturación, temperatura, tono
}

static class Core
{
    public const int Rellenar = 0, Ajustar = 1, Centrar = 2;

    public static Bitmap Render(Image src, int w, int h, int fit, float v, float px) { return Render(src, w, h, fit, v, px, 0f); }

    // Cuánto hay que agrandar (además de cubrir) para mover la imagen hs·w sin dejar borde negro.
    public static float PhotoScale(Size size,float w,float h,int fit,float px,float hs,float zoom)
    {
        float sx=w/size.Width,sy=h/size.Height;
        if(fit==Rellenar) return Math.Max(Math.Max(sx,sy)*zoom,sx*ShiftZoom(hs));
        return (fit==Ajustar?Math.Min(sx,sy):px)*zoom;
    }
    public static float ShiftZoom(float hs) { return 1 + 2 * Math.Abs(hs); }

    // Dibuja src en un lienzo w×h. v (0..1) elige qué franja vertical se ve cuando la imagen sobra en alto.
    // hs (-0.25..0.25) mueve la imagen a la izquierda (-) o derecha (+) en fracción del ancho; en «Rellenar»
    // agranda lo justo para que el lado contrario siga cubierto. px = escala de "Centrar" (1 = píxel a píxel).
    public static Bitmap Render(Image src, int w, int h, int fit, float v, float px, float hs, PhotoEdit edit=default(PhotoEdit))
    {
        return RustRenderer.Single(src,w,h,fit,v,px,hs,edit);
    }

    public static Rectangle Bounds(IEnumerable<Rectangle> rs)
    {
        Rectangle b = Rectangle.Empty; bool first = true;
        foreach (var r in rs) { b = first ? r : Rectangle.Union(b, r); first = false; }
        return b;
    }

    // Rust proyecta cada monitor desde la foto sin materializar un lienzo intermedio.
    public static Bitmap[] SpanParts(Image src, Rectangle[] L, Size[] P, int fit, float v) { return SpanParts(src, L, P, fit, v, 0f); }

    public static Bitmap[] SpanParts(Image src, Rectangle[] L, Size[] P, int fit, float v, float hs, PhotoEdit edit=default(PhotoEdit))
    {
        // Un píxel nativo en el lienzo de máxima densidad.
        float hi=1f;
        for(int i=0;i<L.Length;i++) hi=Math.Max(hi,P[i].Width/(float)L[i].Width);
        return RustRenderer.Render(src,L,P,fit,v,hs,edit,1f/hi);
    }

    // Corrige el color de un fondo para una pantalla concreta (paneles distintos muestran colores distintos).
    // b brillo, s saturación, t temperatura (+ cálido), m tono (+ magenta, - verde); todos -50..50.
    public static Bitmap ColorFix(Bitmap src, int b, int s, int t, int m)
    {
        float sat = 1 + s / 100f, gain = 1 + b / 200f;
        float[] lw = { 0.2126f, 0.7152f, 0.0722f };
        float[] ch = { gain * (1 + 0.15f * t / 50f), gain * (1 - 0.12f * m / 50f), gain * (1 - 0.15f * t / 50f) };
        var cm = new ColorMatrix();
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                cm[i, j] = ((1 - sat) * lw[i] + (i == j ? sat : 0)) * ch[j];
        var outB = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(outB))
        using (var attr = new ImageAttributes())
        {
            attr.SetColorMatrix(cm);
            g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attr);
        }
        return outB;
    }

    // El original no se conserva. El llamador es dueño del bitmap.
    public static Bitmap Load(string path)
    {
        using (var fs = File.OpenRead(path))
        using (var tmp = Image.FromStream(fs)) return new Bitmap(tmp);
    }

    // LRU de vistas y miniaturas. Nunca se entrega una referencia que pueda
    // quedar invalidada al expulsar la entrada desde el otro hilo.
    sealed class Entry
    {
        public Bitmap Small, Thumb;
        public Size Original;
        public long Length, Modified, Bytes, Access;
    }
    static readonly object pLock = new object();
    static readonly Dictionary<string, Entry> previews = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
    public const long CacheLimit = 128L * 1024 * 1024;
    static long used, clock;
    public static long CacheBytes { get { lock (pLock) return used; } }

    static void Drop(string path)
    {
        Entry e;
        if (!previews.TryGetValue(path, out e)) return;
        previews.Remove(path);
        used -= e.Bytes;
        e.Small.Dispose();
        e.Thumb.Dispose();
    }

    public static void Forget(string path) { lock (pLock) Drop(path); }

    static Entry Find(string path)
    {
        Entry e;
        if (!previews.TryGetValue(path, out e)) return null;
        try
        {
            var f = new FileInfo(path);
            if (f.Exists && f.LastWriteTimeUtc.Ticks == e.Modified && f.Length == e.Length)
            {
                e.Access = ++clock;
                return e;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Drop(path);
        return null;
    }

    public static Bitmap Prepare(string path, Size thumb)
    {
        lock (pLock)
        {
            var hit = Find(path);
            if (hit != null && hit.Thumb.Size == thumb) return (Bitmap)hit.Thumb.Clone();
        }
        // Lecturas simultáneas permitidas, escritura bloqueada hasta publicar la versión.
        using (var fs = File.OpenRead(path))
        using (var src = Image.FromStream(fs))
        {
            long modified = File.GetLastWriteTimeUtc(path).Ticks;
            float k = Math.Min(1f, 2560f / Math.Max(src.Width, src.Height));
            var small = Render(src, Math.Max(1, (int)Math.Round(src.Width * k)), Math.Max(1, (int)Math.Round(src.Height * k)), Rellenar, 0.5f, 1f);
            Bitmap th = null;
            try
            {
                th = Render(small, thumb.Width, thumb.Height, Rellenar, 0.5f, 1f);
                long bytes = 4L * small.Width * small.Height + 4L * th.Width * th.Height;
                lock (pLock)
                {
                    if (bytes > CacheLimit) return (Bitmap)th.Clone();
                    Drop(path);
                    while (used + bytes > CacheLimit) Drop(previews.OrderBy(pair => pair.Value.Access).First().Key);
                    var item = new Entry { Small = small, Thumb = th, Original = src.Size, Modified = modified,
                        Length = fs.Length, Bytes = bytes, Access = ++clock };
                    previews[path] = item;
                    used += bytes;
                    small = th = null;
                    return (Bitmap)item.Thumb.Clone();
                }
            }
            finally
            {
                if (th != null) th.Dispose();
                if (small != null) small.Dispose();
            }
        }
    }

    public static Bitmap PreviewOf(string path)
    {
        lock (pLock) { var e = Find(path); return e == null ? null : (Bitmap)e.Small.Clone(); }
    }

    public static Size SizeOf(string path)
    {
        lock (pLock) { var e = Find(path); return e == null ? Size.Empty : e.Original; }
    }

    public static void SaveJpg(Bitmap b, string path)
    {
        var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using (var p = new EncoderParameters(1))
        {
            p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
            b.Save(path, enc, p);
        }
    }

    // DuoFondos.exe --selftest : con tu disposición (1440p al 100 % + 4K al 150 %, desnivel 122)
    // comprueba tamaños y que el horizonte caiga a la misma altura física en las dos pantallas.
    public static int SelfTest()
    {
        var L = new[] { new Rectangle(0, 122, 2560, 1440), new Rectangle(2560, 0, 2560, 1440) };
        var P = new[] { new Size(2560, 1440), new Size(3840, 2160) };
        using (var src = new Bitmap(1600, 900))
        {
            using (var g = Graphics.FromImage(src))
            {
                g.Clear(Color.Blue);
                g.FillRectangle(Brushes.Red, 0, 440, 1600, 20); // "horizonte"
            }
            var parts = SpanParts(src, L, P, Rellenar, 0.5f);
            if (parts[0].Size != P[0] || parts[1].Size != P[1]) return 3;
            int ya = FirstRed(parts[0], 2500), yb = FirstRed(parts[1], 50);
            if (ya < 0 || yb < 0) return 4;
            // fila lógica: izquierda ya + 122; derecha yb / 1.5
            if (Math.Abs((ya + 122) - yb / 1.5f) > 2) return 5;
            foreach (var p in parts) p.Dispose();
            using (var fit = Render(src, 2560, 1440, Ajustar, 0.5f, 1f))
                if (fit.GetPixel(5, 5).B < 200) return 6; // misma proporción: sin bandas negras
            // Marco entre pantallas: la franja del marco no aparece; la 2.ª pantalla empieza donde termina el marco
            using (var ramp = new Bitmap(255, 100))
            {
                for (int x = 0; x < 255; x++) for (int y = 0; y < 100; y++) ramp.SetPixel(x, y, Color.FromArgb(x, 0, 0));
                var Lg = new[] { new Rectangle(0, 0, 100, 100), new Rectangle(100, 0, 100, 100) };
                MainForm.SetGapForTest(Lg, 55);
                var pg = SpanParts(ramp, Lg, new[] { new Size(100, 100), new Size(100, 100) }, Rellenar, 0.5f);
                int r0 = pg[1].GetPixel(2, 50).R, rEnd = pg[0].GetPixel(97, 50).R;
                foreach (var b in pg) b.Dispose();
                if (Math.Abs(r0 - 157) > 4 || Math.Abs(rEnd - 97) > 4) return 17;
            }
            // Los trozos ya aplicados no se usan como imagen original (calibración y «Por pantalla»)
            if (!MainForm.IsApplied(@"C:\x\Fondos\_aplicados\20261215_0.jpg") || MainForm.IsApplied(@"D:\Wallpapers\foto.jpg")) return 18;
            // Reescalar casi 1:1 una imagen grande no deja bordes negros (fallo de GDI+ corregido)
            using (var near = new Bitmap(3840, 2159))
            {
                using (var g = Graphics.FromImage(near)) g.Clear(Color.White);
                using (var r = Render(near, 3840, 2160, Rellenar, 0.5f, 1f))
                    if (r.GetPixel(3839, 1080).R < 200 || r.GetPixel(1920, 2159).R < 200) return 16;
            }
            // Mover a la derecha un 25 %: sin bordes negros y el contenido desplazado
            using (var half = new Bitmap(160, 90))
            {
                using (var g = Graphics.FromImage(half)) { g.Clear(Color.Blue); g.FillRectangle(Brushes.Red, 0, 0, 80, 90); }
                using (var mv = Render(half, 200, 100, Rellenar, 0.5f, 1f, 0.25f))
                {
                    var l = mv.GetPixel(1, 50); var r = mv.GetPixel(198, 50);
                    if (l.R + l.G + l.B < 100 || r.R + r.G + r.B < 100) return 14; // ningún lado negro
                    if (mv.GetPixel(140, 50).R < 200) return 15; // la mitad roja llegó hasta pasado el centro
                }
            }
        }
        using (var gray = new Bitmap(4, 4))
        {
            using (var g = Graphics.FromImage(gray)) g.Clear(Color.FromArgb(128, 128, 128));
            using (var same = ColorFix(gray, 0, 0, 0, 0))
                if (Math.Abs(same.GetPixel(1, 1).R - 128) > 1) return 7; // sin ajustes no cambia nada
            using (var warm = ColorFix(gray, 0, 0, 50, 0))
                if (warm.GetPixel(1, 1).R <= warm.GetPixel(1, 1).B) return 8; // cálido = más rojo que azul
            using (var mag = ColorFix(gray, 0, 0, 0, 50))
                if (mag.GetPixel(1, 1).G >= mag.GetPixel(1, 1).R) return 9; // magenta = menos verde
        }
        return 0;
    }

    static int FirstRed(Bitmap b, int x)
    {
        for (int y = 0; y < b.Height; y++) { var c = b.GetPixel(x, y); if (c.R > 200 && c.B < 80) return y; }
        return -1;
    }
}

class Preview : Panel
{
    public Preview() { DoubleBuffered = true; ResizeRedraw = true; }
}

partial class MainForm : Form
{
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(PT pt, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint dpiX, out uint dpiY);

    // Colores del tema elegido (ver Ui.cs): cambian en vivo desde el menú ☰.
    static Color Bg { get { return Theme.Cur.Bg; } }
    static Color Side { get { return Theme.Cur.Side; } }
    static Color Fore { get { return Theme.Cur.Fore; } }
    static Color Muted { get { return Theme.Cur.Muted; } }
    static Color Accent { get { return Theme.Cur.A1; } }
    static int S(int v) { return UI.S(v); }
    static readonly string Version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3)+"-alpha.1";
    bool smooth = true; // transiciones suaves (ajustes.txt: transiciones=0 las apaga)

    // shortcut: la biblioteca vive junto al .exe; si se instala en Program Files, moverla a Mis imágenes.
    readonly string lib = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fondos");
    readonly string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ajustes.txt");
#if REGRESSION
    readonly FakeWallpaper wp = new FakeWallpaper();
#else
    readonly IDesktopWallpaper wp = (IDesktopWallpaper)new DesktopWallpaperClass();
#endif
    readonly List<Mon> mons = new List<Mon>();
    string[] perPath;
    string spanPath;
    bool span;
    int sel, fit = Core.Rellenar;
    float v = 0.5f, hs;
    readonly Slider tH = new Slider();

    Bitmap[] prevPer;
    Bitmap prevSpan;
    Rectangle box;
    float sc;
    Point org;

    readonly Preview preview = new Preview();
    readonly FlowLayoutPanel thumbs = new FlowLayoutPanel();
    readonly Fancy bPer, bSpan, bApply;
    readonly Label hint, status;
    readonly FlowLayoutPanel yPanel;
    readonly NumericUpDown[] yBox;
    readonly Picker cFit = new Picker(), cModel = new Picker();
    readonly Fancy bEnh, bSaved, bMenu;
    readonly StudioProgress card = new StudioProgress { Visible = false };
    readonly System.Windows.Forms.Timer spinT = new System.Windows.Forms.Timer { Interval = 80 };
    int busyMon = -1; // pantalla cuya imagen se está mejorando (para la etiqueta «Mejorando…»)
    volatile bool closing;
    bool enhancing;
    readonly ToolTip savedTip = new ToolTip();
    string savedDir; // carpeta de Guardados; null = la biblioteca (Fondos)

    string OutDir { get { return savedDir != null && Directory.Exists(savedDir) ? savedDir : lib; } }

    void ChooseSaved()
    {
        using (var d = new FolderBrowserDialog { Description = L.T("Elige la carpeta donde se guardarán las imágenes mejoradas."),
            SelectedPath = OutDir, ShowNewFolderButton = true })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            savedDir = string.Equals(Path.GetFullPath(d.SelectedPath).TrimEnd('\\'), Path.GetFullPath(lib).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) ? null : d.SelectedPath;
            SaveSettings();
            UpdateSavedTip();
            LoadThumbs();
            Rebuild();
            status.Text = string.Format(L.T("Las fotos subidas irán a {0} y las mejoradas a su carpeta «mejoras»."),OutDir);
        }
    }

    void UpdateSavedTip()
    {
        savedTip.SetToolTip(bSaved, L.T("Exportar el encuadre a PNG. Cambia la carpeta de la biblioteca en Configuración."));
    }
    System.Threading.Thread upThread;
    volatile bool cancelUp;
    readonly Slider tV = new Slider();
    NumericUpDown MakeY(int value, string name)
    {
        var n = new NumericUpDown { Minimum = -1440, Maximum = 1440, Increment = 2, Width = S(80), BackColor = Theme.Cur.Surface, ForeColor = Fore,
            Margin = new Padding(S(6), S(5), S(8), 0), AccessibleName = string.Format(L.T("Altura de {0} en píxeles, positivo baja"),name) };
        n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, value));
        return n;
    }

    NumericUpDown gapBox;
    NumericUpDown MakeGap()
    {
        var n = new NumericUpDown { Minimum = 0, Maximum = 400, Increment = 2, Width = S(70), BackColor = Theme.Cur.Surface, ForeColor = Fore,
            Margin = new Padding(S(6), S(5), S(8), 0), AccessibleName = L.T("Ancho del marco entre pantallas en píxeles") };
        n.Value = gap;
        return n;
    }

    static void SetY(IList<Mon> ms, int k, int y) { ms[k].L = new Rectangle(ms[k].L.X, y, ms[k].L.Width, ms[k].L.Height); }

    // Marco entre pantallas, en píxeles lógicos (~0,23 mm cada uno en estas pantallas: mm × 4,3).
    // La foto sigue «por detrás» del marco: esa franja no se ve en ninguna pantalla y las líneas continúan rectas.
    int gap;
    public static void SetGapForTest(Rectangle[] L, int g) { SetGap(L, g); }
    static void SetGap(Rectangle[] L, int g)
    {
        for (int i = 1; i < L.Length; i++) L[i] = new Rectangle(L[i - 1].Right + g, L[i].Y, L[i].Width, L[i].Height);
    }
    void ApplyGap()
    {
        var L = mons.Select(m => m.L).ToArray();
        SetGap(L, gap);
        for (int i = 0; i < mons.Count; i++) mons[i].L = L[i];
        box = Core.Bounds(L);
    }

    public MainForm()
    {
        Text = "Duo fondos · Rust α1";
        Font = new Font("Segoe UI", 10f);
        LoadTheme(); UpdateLighting(); // antes de crear controles: todos nacen con el tema guardado
        BackColor = Bg; ForeColor = Fore;
        ClientSize = new Size(S(1510), S(890));
        MinimumSize = new Size(S(1110), S(750));
        StartPosition = FormStartPosition.CenterScreen;
        Icon = UI.AppIcon();
        try { Directory.CreateDirectory(lib); }
        catch(IOException) { } // La edición sigue disponible desde otra carpeta de guardados.
        catch(UnauthorizedAccessException) { }

        LoadMonitors();
        int CW = S(246); // ancho útil de la barra lateral
        int line = TextRenderer.MeasureText("Ág", Font).Height;

        var side = new Panel { AutoScroll = true, Width = CW + S(40), Padding = new Padding(S(20), S(18), S(20), S(12)), Tag = "side", BackColor = Side };
        var stack = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        stack.Controls.Add(new Label { Text = L.T("CONFIGURACIÓN"), Tag="heading", ForeColor=Theme.Cur.TitleInk, Font = new Font("Segoe UI",10f,FontStyle.Bold), AutoSize = true, Margin = new Padding(0,0,0,S(14)) });

        var seg = new SegHost { Width = CW, Height = S(44), Margin = Padding.Empty };
        bPer = MakeButton(L.T("Por pantalla")); bSpan = MakeButton(L.T("Extendido"));
        foreach (var b in new[] { bPer, bSpan }) { b.Kind = Fancy.Kinds.Seg; b.AutoSize = false; b.Height = seg.Height - S(8); b.Width = (CW - S(8)) / 2; b.Margin = Padding.Empty; }
        bPer.Location = new Point(S(4), S(4)); bSpan.Location = new Point(S(4) + bPer.Width, S(4));
        seg.Controls.Add(bPer); seg.Controls.Add(bSpan);
        bPer.Click += delegate { if (span) StartFade(); span = false; Rebuild(); };
        bSpan.Click += delegate { if (!span) StartFade(); span = true; Rebuild(); };
        fadeT.Tick += delegate { FadeTick(); };

        // El aviso tiene alto fijo (3 líneas): un texto largo no mueve nada; el completo, al pasar el ratón.
        hint = new Label { AutoSize = false, AutoEllipsis = true, Width = CW, Height = line * 3, ForeColor = Muted, Tag = "muted",
            TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, S(6), 0, 0) };
        hint.TextChanged += delegate { savedTip.SetToolTip(hint, hint.Text); };

        cFit.Items.AddRange(new[] { L.T("Rellenar"), L.T("Ajustar"), L.T("Centrar") });
        cFit.SelectedIndex = 0; cFit.Width = CW; cFit.Margin = Padding.Empty;
        cFit.AccessibleName = L.T("Encuadre");
        cFit.SelectedIndexChanged += delegate { ChangePhoto("fit"); };

        var lV = new Label { Text = L.T("Posición vertical"), AutoSize = true, Margin = new Padding(0, S(16), 0, S(2)) };
        tV.Minimum = 0; tV.Maximum = 100; tV.Value = 50; tV.Width = CW; tV.Margin = Padding.Empty;
        tV.AccessibleName = L.T("Posición vertical");
        tV.ValueChanged += delegate { ChangePhoto("vertical"); };

        // Mover a izquierda/derecha (hasta un 25 % del ancho). Con «Rellenar» se agranda lo justo para no dejar negro.
        // Pasos de 0,5 %: cada unidad del control es medio punto (−50..50 = −25 %..25 %). Flechas = 0,5 %, RePág/AvPág = 2,5 %.
        var rowH = new Panel { Width = CW, Height = line + S(4), Margin = new Padding(0, S(12), 0, S(2)) };
        var lH = new Label { Text = L.T("Mover ←→"), AutoSize = true, Dock = DockStyle.Left };
        var lHv = new Label { Text = L.T("centro"), AutoSize = true, Dock = DockStyle.Right, ForeColor = Muted, Tag = "muted", Cursor = Cursors.Hand };
        rowH.Controls.Add(lH); rowH.Controls.Add(lHv);
        tH.Minimum = -50; tH.Maximum = 50; tH.Value = 0; tH.Width = CW; tH.Margin = Padding.Empty;
        tH.SmallChange = 1; tH.LargeChange = 5;
        tH.AccessibleName = L.T("Mover la imagen a la izquierda o a la derecha");
        savedTip.SetToolTip(lHv, L.T("Clic para volver al centro"));
        lHv.Click += delegate { tH.Value = 0; };
        tH.ValueChanged += delegate
        {

            string pct = (Math.Abs(tH.Value) / 2f).ToString("0.0") + " %";
            lHv.Text = tH.Value == 0 ? L.T("centro") : tH.Value < 0 ? "← " + pct : pct + " →";
            ChangePhoto("horizontal");
        };

        // Altura de cada pantalla en el modo extendido (+ baja, - sube). Windows da un valor inicial,
        // pero no sabe cómo están las pantallas en tu escritorio: se afina a ojo o con «Calibrar».
        // Las filas siempre están; en «Por pantalla» se apagan (no cambian nada ahí) para que nada se mueva.
        yPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, Margin = Padding.Empty };
        yBox = new NumericUpDown[mons.Count];
        for (int i = 0; i < mons.Count; i++)
        {
            int k = i;
            yBox[i] = MakeY(mons[i].L.Y, mons[i].Name);
            yBox[i].ValueChanged += delegate
            {
                SetY(mons, k, (int)yBox[k].Value);
                box = Core.Bounds(mons.Select(m => m.L));
                SaveSettings();
                Rebuild();
            };
            yPanel.Controls.Add(Row(CW, mons[i].Name.Split('·')[0].Trim() + " ↕", new SpinHost(yBox[i], S(140)), null));
        }
        if (mons.Count > 1)
        {
            gapBox = MakeGap();
            gapBox.ValueChanged += delegate { gap = (int)gapBox.Value; ApplyGap(); SaveSettings(); Rebuild(); };
            yPanel.Controls.Add(Row(CW, L.T("Marco ↔"), new SpinHost(gapBox, S(140)),
                L.T("Ancho del marco negro entre pantallas. La foto pasa «por detrás» y las líneas siguen rectas.\nRegla: milímetros × 4,3. Para medirlo a ojo, usa «Calibrar».")));
        }

        bApply = MakeButton(L.T("Aplicar"));
        bApply.Kind = Fancy.Kinds.Primary; bApply.AutoSize = false; bApply.Width = CW; bApply.Height = S(56);
        bApply.Margin = new Padding(0, S(10), 0, 0);
        bApply.Click += delegate { Apply(); };
        status = new Label { AutoSize = false, AutoEllipsis = true, Width = CW, Height = line * 2 + S(4), ForeColor = Muted, Tag = "muted", Margin = new Padding(0, S(4), 0, 0) };
        status.TextChanged += delegate { savedTip.SetToolTip(status, status.Text); };

        stack.Controls.AddRange(new Control[] { seg, hint, UI.Sep(CW), cFit, lV, tV, rowH, tH, UI.Sep(CW), yPanel, bApply, status });
        side.Controls.Add(stack);
        side.Paint += PanelEdge;

        // ── Barra superior: calibrar, IA, guardados y menú ☰ ──
        var topBar = new Panel { Dock = DockStyle.Top, Height = S(76), Tag = "bg", BackColor = Bg };
        var top = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, Padding = new Padding(0, S(14), 0, 0), WrapContents = false };
        var bCal = MakeButton(L.T("Calibrar altura y color…"));
        bCal.Click += delegate { Calibrate(); };
        // Mejorar con IA (motor nativo, ver Upscaler.cs). Solo aparece si ncnn.dll y los modelos están junto al .exe.
        cModel.Width = S(170); cModel.Height = S(40); cModel.Margin = new Padding(S(10), S(4), S(6), 0);
        cModel.AccessibleName = L.T("Modelo de IA para mejorar la imagen");
        ScanModels();
        cModel.SelectedIndexChanged += delegate { if(!scanning && cModel.SelectedItem!=null) { lastModel = (string)cModel.SelectedItem; SaveSettings(); } };
        SetupModelTips();
        bEnh = MakeButton(L.T("Mejorar"));
        bEnh.Ico = UI.Ico.Spark; bEnh.AutoSize = false;
        bEnh.Size = new Size(new[] { L.T("Mejorar ×4,0"), L.T("Mejorando…") }.Max(t => { bEnh.Text = t; return bEnh.GetPreferredSize(Size.Empty).Width; }), bEnh.GetPreferredSize(Size.Empty).Height);
        bEnh.Text = L.T("Mejorar");
        bEnh.Click += delegate { Enhance(); };
        bSaved = MakeButton(L.T("Guardar como…"));
        bSaved.Kind = Fancy.Kinds.Primary;
        bSaved.Click += delegate { ExportWallpaper(); };
        cModel.Visible = bEnh.Visible = cModel.Items.Count > 0;
        top.Controls.AddRange(new Control[] { bCal, cModel, bEnh, bSaved });
        UpdateSavedTip();

        bMenu = new Fancy { Text = L.T("Menú"), IconOnly = true, Ico = UI.Ico.Menu, Margin = Padding.Empty };
        bMenu.Size = bMenu.GetPreferredSize(Size.Empty);
        savedTip.SetToolTip(bMenu, L.T("Menú: tema, configuración y versión"));
        var menuHost = new Panel { Dock = DockStyle.Right, Width = bMenu.Width + S(28) };
        bMenu.Location = new Point(S(6), S(14));
        menuHost.Controls.Add(bMenu);
        bMenu.Click += delegate { ShowMenu(); };
        topBar.Controls.Add(top); topBar.Controls.Add(menuHost);
        var donate=new SupportButton {Location=new Point(S(231),S(17))};
        donate.Click+=delegate {Support();};
        savedTip.SetToolTip(donate,L.T("Apoyar el desarrollo de Duo fondos"));
        topBar.Controls.Add(donate);
        topBar.Layout+=delegate { donate.Visible=top.Left>=donate.Right+S(4); };
        topBar.Paint += PaintBrand;

        FormClosing += delegate(object sender, FormClosingEventArgs args)
        {
            closing = true;
            if (!enhancing) return;
            // Mantener el bucle de mensajes hasta liberar la GPU y retirar el temporal.
            args.Cancel = true;
            cancelUp = true;
            Enabled = false;
        };

        preview.Paint += PaintPreview;
        preview.MouseDown += ClickPreview;
        SetupEditor(side,stack,CW);
        preview.Controls.Add(card);
        card.Cancel.Click += delegate { cancelUp = true; card.Set(L.T("Cancelando…"), card.Pct, ""); };
        spinT.Tick += delegate
        {
            bEnh.Phase = (bEnh.Phase + 1) % 8; bEnh.Invalidate();
            if (busyMon >= 0 && busyMon < mons.Count) preview.Invalidate(BadgeRect(busyMon));
        };

        var library = BuildLibrary();
        library.Dock = DockStyle.None; library.Paint += PanelEdge;
        preview.Controls.Add(side);
        preview.Controls.Add(library);
        preview.Dock = DockStyle.Fill;
        preview.Resize += delegate { StudioLayout(side, stack, library); Rebuild(); };
        Controls.Add(preview); Controls.Add(topBar);
        preview.BringToFront();
        StudioLayout(side,stack,library);

        // BeginInvoke necesita un destino desde la primera miniatura.
        if (!IsHandleCreated) CreateHandle();
        LoadThumbs();
        Rebuild();
        if(!Directory.Exists(lib)) status.Text=L.T("Sin acceso a Fondos. Mueve la app a una carpeta con permiso de escritura.");
        SetupRotation();
        filterTimer.Tick+=delegate {filterTimer.Stop();FilterLibrary();};
        Disposed+=delegate {
            thumbGen++;
            filterTimer.Dispose();spinT.Dispose();fadeT.Dispose();savedTip.Dispose();
            if(prevSpan!=null)prevSpan.Dispose();
            foreach(var frame in prevPer) if(frame!=null) frame.Dispose();
            if(fadeFrom!=null)fadeFrom.Dispose();
        };
    }

    // Fila de la barra lateral: etiqueta a la izquierda y control a la derecha.
    Panel Row(int width, string text, Control right, string tip)
    {
        var row = new Panel { Width = width, Height = right.Height + S(6), Margin = Padding.Empty };
        var l = new Label { Text = text, AutoSize = true, Location = new Point(0, (row.Height - Font.Height) / 2) };
        right.Location = new Point(width - right.Width, S(3));
        row.Controls.Add(l); row.Controls.Add(right);
        if (tip != null) savedTip.SetToolTip(l, tip);
        return row;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UI.TitleBar(this); }

    Fancy MakeButton(string t)
    {
        var b = new Fancy { Text = t, AutoSize = true, Margin = new Padding(0, 0, S(4), 0) };
        b.Size = b.GetPreferredSize(Size.Empty);
        return b;
    }

    // ── Tema ──
    string lastModel;
    void LoadTheme()
    {
        if (!File.Exists(cfg)) return;
        try
        {
            foreach (var l in File.ReadAllLines(cfg))
            {
                if (l.StartsWith("tema=")) Theme.Cur = Theme.Find(l.Substring(5));
                if (l == "transiciones=0") smooth = false;
                if(l=="solo_cpu=1") cpuOnly=true;
                if (l.StartsWith("modelo=")) lastModel = l.Substring(7);
            }
        }
        catch (IOException) { }
    }

    void SetTheme(Theme t)
    {
        Theme.Cur = t;
        UpdateLighting();
        fadeT.Stop();
        if(fadeFrom!=null){fadeFrom.Dispose();fadeFrom=null;}
        SuspendLayout();
        BackColor = Bg; ForeColor = Fore;
        UI.Restyle(this);
        foreach (Form f in Application.OpenForms) { if (f != this) { f.BackColor = Side; f.ForeColor = Fore; UI.Restyle(f); } UI.TitleBar(f); f.Invalidate(true); }
        var old = Icon; Icon = UI.AppIcon();
        foreach(Form child in Application.OpenForms) if(child!=this && child.Icon==old) child.Icon=Icon;
        if(tray!=null) tray.Icon=Icon;
        if (old != null) old.Dispose();
        ResumeLayout();
        SaveSettings();
        Rebuild();
        Invalidate(true);
    }

    // ── Menú ☰ ──
    void ShowMenu()
    {
        var m = new ContextMenuStrip { Renderer = new MenuRenderer(), Font = Font, ShowImageMargin = true };
        m.Padding = new Padding(S(4));
        var themes = new ToolStripMenuItem(L.T("Tema"), Swatch(Theme.Cur, S(16)));
        themes.DropDown.Renderer = m.Renderer; themes.DropDown.Font = Font;
        foreach (var t in Theme.All.OrderByDescending(t=>t.Lit))
        {
            var th = t;
            var it = new ToolStripMenuItem(t == Theme.Cur ? t.Name + "  ✓" : t.Name, Swatch(t, S(16)));
            if (t == Theme.Cur) it.Font = new Font(Font, FontStyle.Bold);
            it.Click += delegate { SetTheme(th); };
            themes.DropDownItems.Add(it);
        }
        themes.DropDown.Opened += delegate { UI.RoundCorners(themes.DropDown); };
        m.Items.Add(themes);
        m.Items.Add(LanguageMenu());
        m.Items.Add(L.T("Hardware y modelos de IA…"),UI.IconBmp(UI.Ico.Spark),delegate { ShowModels(); });
        m.Items.Add(L.T("Automatización…"), UI.IconBmp(UI.Ico.Bookmark), delegate { ShowRotation(); });
        m.Items.Add(L.T("Minimizar a la bandeja"),null,delegate { HideStudio(); });
        m.Items.Add(L.T("Configuración…"), UI.IconBmp(UI.Ico.Sliders), delegate { ShowSettings(); });
        m.Items.Add(L.T("Abrir carpeta de guardados"), UI.IconBmp(UI.Ico.Folder), delegate { OpenFolder(OutDir); });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(L.T("♥  Donar"),null,delegate { Support(); });
        m.Items.Add(L.T("Acerca de Duo fondos  ·  versión ") + Version, UI.IconBmp(UI.Ico.Info), delegate { ShowAbout(); });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(L.T("Salir"), UI.IconBmp(UI.Ico.Exit), delegate { Close(); });
        foreach (ToolStripItem it in m.Items) it.Padding = new Padding(S(4), S(4), S(4), S(4));
        m.Opened += delegate { UI.RoundCorners(m); };
        m.Closed += delegate { BeginInvoke((Action)m.Dispose); };
        m.Show(bMenu, new Point(bMenu.Width - S(4), bMenu.Height - S(2)), ToolStripDropDownDirection.BelowLeft);
    }

    static Bitmap Swatch(Theme t, int size)
    {
        var b = new Bitmap(size, size);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(t.Bg)) g.FillEllipse(bg, 0, 0, size - 1, size - 1);
            using (var br = new LinearGradientBrush(new Rectangle(0, 0, size, size), t.A1, t.A2, 45f)) g.FillEllipse(br, size * 0.22f, size * 0.22f, size * 0.56f, size * 0.56f);
            using (var p = new Pen(t.Border)) g.DrawEllipse(p, 0, 0, size - 1, size - 1);
        }
        return b;
    }

    void OpenFolder(string dir)
    {
        try { Directory.CreateDirectory(dir); System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); }
        catch (Exception ex) { status.Text = L.T("No se pudo abrir la carpeta: ") + ex.Message; }
    }

    Form Dialog(string title)
    {
        var d = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent, Font = Font, ShowInTaskbar = false, Icon = Icon,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(S(22), S(18), S(22), S(18)) };
        UI.Style(d);
        return d;
    }

    static Label Title(string text, float size)
    {
        return new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI Semibold", size), Margin = new Padding(0, S(14), 0, S(6)) };
    }

    // Configuración: tema con vista en miniatura, comportamiento y carpetas.
    void ShowSettings()
    {
        using (var d = Dialog(L.T("Configuración")))
        {
            var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var t0 = Title(L.T("Apariencia"), 12f); t0.Margin = new Padding(0, 0, 0, S(8));
            flow.Controls.Add(t0);
            var cards = new FlowLayoutPanel { Width=S(640), Height=S(210), WrapContents=true, Margin=Padding.Empty };
            foreach (var t in Theme.All.OrderByDescending(t=>t.Lit))
            {
                var th = t;
                var c = new ThemeCard(th) { Margin = new Padding(0, 0, S(10), 0) };
                c.Click += delegate { SetTheme(th); foreach (Control x in cards.Controls) x.Invalidate(); };
                cards.Controls.Add(c);
            }
            flow.Controls.Add(cards);

            flow.Controls.Add(Title(L.T("Comportamiento"), 12f));
            var cSmooth = new Check(L.T("Transiciones suaves al cambiar de imagen")) { Checked = smooth };
            cSmooth.CheckedChanged += delegate { smooth = cSmooth.Checked; SaveSettings(); };
            var cAsk = new Check(L.T("Preguntar antes de enviar una imagen a la papelera")) { Checked = !noAsk };
            cAsk.CheckedChanged += delegate { noAsk = !cAsk.Checked; SaveSettings(); };
            flow.Controls.Add(cSmooth); flow.Controls.Add(cAsk);

            flow.Controls.Add(Title(L.T("Carpetas"), 12f));
            var lSaved = UI.Muted(""); lSaved.MaximumSize = new Size(S(560), 0);
            Action upd = () => { lSaved.Text = L.T("Fotos subidas: ") + OutDir + L.T("\nMejoradas: ") + Path.Combine(OutDir, "mejoras"); };
            upd();
            flow.Controls.Add(lSaved);
            var rowF = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(-S(4), S(8), 0, 0) };
            var bCh = MakeButton(L.T("Cambiar carpeta…")); bCh.Ico = UI.Ico.Bookmark;
            bCh.Click += delegate { ChooseSaved(); upd(); };
            var bOpen = MakeButton(L.T("Abrir")); bOpen.Ico = UI.Ico.Folder;
            bOpen.Click += delegate { OpenFolder(OutDir); };
            var bCfg = MakeButton(L.T("Abrir carpeta de ajustes")); bCfg.Ico = UI.Ico.Folder;
            bCfg.Click += delegate { OpenFolder(Path.GetDirectoryName(cfg)); };
            rowF.Controls.AddRange(new Control[] { bCh, bOpen, bCfg });
            flow.Controls.Add(rowF);

            var ok = MakeButton(L.T("Listo")); ok.Kind = Fancy.Kinds.Primary; ok.DialogResult = DialogResult.OK;
            ok.AutoSize = false; ok.Width = S(130); ok.Size = new Size(S(130), ok.Height);
            ok.Margin = new Padding(S(470), S(18), 0, 0);
            flow.Controls.Add(ok);
            flow.Location = new Point(S(22), S(18)); flow.Margin = new Padding(0, 0, S(22), S(18));
            d.Controls.Add(flow);
            d.AcceptButton = ok; d.CancelButton = ok;
            UI.Restyle(d);
            d.ShowDialog(this);
        }
    }

    // Acerca de: versión, fecha de compilación, pantallas detectadas y componentes.
    void ShowAbout()
    {
        using (var d = Dialog(L.T("Acerca de Duo fondos")))
        {
            var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var head = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            head.Controls.Add(new PictureBox { Image = UI.Logo(S(56)), Size = new Size(S(56), S(56)), Margin = new Padding(0, 0, S(14), 0) });
            var names = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, S(4), 0, 0) };
            names.Controls.Add(new Label { Text = "Duo fondos", AutoSize = true, Font = new Font("Segoe UI Semibold", 16f), Margin = Padding.Empty });
            string built = File.GetLastWriteTime(Application.ExecutablePath).ToString("D", new System.Globalization.CultureInfo(L.T("es-ES")));
            var lv = UI.Muted(L.T("Versión ") + Version + L.T(" · compilada el ") + built); lv.Margin = Padding.Empty;
            names.Controls.Add(lv);
            head.Controls.Add(names);
            flow.Controls.Add(head);

            var txt = new Label { AutoSize = true, MaximumSize = new Size(S(520), 0), Margin = new Padding(0, S(16), 0, 0),
                Text = L.T("Fondos de escritorio para varias pantallas: uno por pantalla o una imagen extendida, corrigiendo la altura, el escalado, el color y el marco entre pantallas. La mejora con IA es opcional.") };
            flow.Controls.Add(txt);
            flow.Controls.Add(Title(L.T("Este equipo"), 11f));
            var lm = UI.Muted(string.Join("\n", mons.Select(m => m.Name + L.T(" · escalado ") + Math.Round(m.Scale * 100) + " %")));
            flow.Controls.Add(lm);
            flow.Controls.Add(Title(L.T("Componentes"), 11f));
            var lc = UI.Muted(L.T("Motor de IA: ncnn (Tencent, licencia BSD-3) con Vulkan") +
                (Upscaler.Available ? L.T("\nModelos: ") + cModel.Items.Count + L.T(" en la carpeta «modelos» (de Upscayl; algunos solo para uso no comercial)") : L.T("\nIA no disponible: falta ncnn.dll o la carpeta «modelos»")) +
                L.T("\nProcesamiento local · donaciones en el navegador"));
            lc.MaximumSize = new Size(S(520), 0);
            flow.Controls.Add(lc);
            var ok = MakeButton(L.T("Cerrar")); ok.DialogResult = DialogResult.OK; ok.Margin = new Padding(S(400), S(18), 0, 0);
            flow.Controls.Add(ok);
            flow.Location = new Point(S(22), S(18)); flow.Margin = new Padding(0, 0, S(22), S(18));
            d.Controls.Add(flow);
            d.AcceptButton = ok; d.CancelButton = ok;
            UI.Restyle(d);
            d.ShowDialog(this);
        }
    }

    // Escalado real de cada pantalla (la app es "system aware", así que se pregunta en modo por monitor).
    static float ScaleOf(Rectangle r)
    {
        IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2
        try
        {
            uint dx, dy;
            var pt = new PT { X = r.X + r.Width / 2, Y = r.Y + r.Height / 2 };
            return GetDpiForMonitor(MonitorFromPoint(pt, 2), 0, out dx, out dy) == 0 ? dx / 96f : 1f;
        }
        finally { SetThreadDpiAwarenessContext(old); }
    }

    void LoadMonitors()
    {
        uint n = wp.GetMonitorDevicePathCount();
        for (uint i = 0; i < n; i++)
        {
            string id = wp.GetMonitorDevicePathAt(i);
            try
            {
                RECT r = wp.GetMonitorRECT(id); // falla en monitores desconectados: se omiten
                if (r.Right > r.Left) mons.Add(new Mon { Id = id, R = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) });
            }
            catch (COMException) { }
        }
        mons.Sort((a, b) => a.R.X != b.R.X ? a.R.X.CompareTo(b.R.X) : a.R.Y.CompareTo(b.R.Y));
        int x = 0;
        for (int i = 0; i < mons.Count; i++)
        {
            var m = mons[i];
            m.Scale = ScaleOf(m.R);
            // Disposición lógica: pantallas en fila, cada una a su tamaño físico (píxeles / escalado).
            m.L = new Rectangle(x, (int)Math.Round(m.R.Y / m.Scale), (int)Math.Round(m.R.Width / m.Scale), (int)Math.Round(m.R.Height / m.Scale));
            x += m.L.Width;
            // Nombres por posición: los números de Windows no siempre siguen el orden físico.
            string nm = mons.Count == 2 ? (i == 0 ? L.T("Izquierda") : L.T("Derecha")) : L.T("Pantalla ") + (i + 1);
            if (m.R.X == 0 && m.R.Y == 0) nm += L.T(" · principal");
            m.Name = nm + " · " + m.R.Width + "×" + m.R.Height;
        }
        LoadSettings();
        ApplyGap();
        currentWall = new string[mons.Count];
        perPath = new string[mons.Count];
        prevPer = new Bitmap[mons.Count];
        for (int i = 0; i < mons.Count; i++)
        {
            // El fondo actual sirve de punto de partida, salvo si es un trozo que ya hizo esta app (recortado y con color):
            // usarlo como original lo recortaba y coloreaba otra vez.
            try { string p = wp.GetWallpaper(mons[i].Id); if (File.Exists(p)) { if (!IsApplied(p)) perPath[i] = p; else currentWall[i] = p; } } catch (COMException) { }
        }
    }

    // Trozos que esta app ya recortó y coloreó para cada pantalla (Fondos\_aplicados): resultado, no original.
    public static bool IsApplied(string p)
    {
        try { return string.Equals(Path.GetFileName(Path.GetDirectoryName(p)), "_aplicados", StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; }
    }

    string Target() { return span ? spanPath : (mons.Count > 0 ? perPath[sel] : null); }

    void Rebuild()
    {
        if(syncing) return;
        SyncPhoto();
        RefreshLibrary();
        bPer.Selected = !span; bSpan.Selected = span;
        foreach (var n in yBox) n.Enabled = span;
        if (gapBox != null) gapBox.Enabled = span;
        if (mons.Count == 0) { hint.Text = L.T("No se encontraron pantallas."); return; }
        hint.Text = span ? L.T("Una imagen repartida entre todas, a escala real en cada pantalla") : L.T("Haz clic en una pantalla para elegirla");
        // Aviso de resolución: si la imagen tiene que ampliarse más de un 15 % para cubrir, se verá blanda.
        bool busy = enhancing;
        bEnh.Kind = Fancy.Kinds.Primary;
        bEnh.Text = busy ? L.T("Mejorando…") : L.T("Mejorar");
        if (Target() != null && bEnh.Visible)
        {
            var img = Core.SizeOf(Target()); // vacío mientras se prepara: el aviso llega con la vista previa
            Size need;
            float f = img.IsEmpty ? 0 : Wanted(img, out need);
            if (f > 1.15f)
            {
                hint.Text = L.T("Imagen de ") + img.Width + "×" + img.Height + L.T(": tus pantallas piden ×") + f.ToString("0.0") +
                    " (" + Math.Round(img.Width * f) + "×" + Math.Round(img.Height * f) + L.T("). Usa «Mejorar».");
                if (!busy) { bEnh.Text = L.T("Mejorar ×") + Math.Min(f, MaxAi).ToString("0.0"); bEnh.Kind = Fancy.Kinds.Primary; }
            }
        }
        bApply.Text = span ? (mons.Count == 2 ? L.T("Aplicar a las dos") : L.T("Aplicar a todas")) : string.Format(L.T("Aplicar a {0}"), mons.Count==2 ? mons[sel].Name.Split(' ')[0].ToLowerInvariant() : mons[sel].Name.Split('·')[0].Trim());
        bEnh.Busy = busy;
        if (status.Text.Length == 0 || status.Text.StartsWith(L.T("Vista actual")) || status.Text.StartsWith(L.T("Imagen seleccionada")))
        {
            var size = Target()==null ? Size.Empty : Core.SizeOf(Target());
            status.Text = !size.IsEmpty ? L.T("Imagen seleccionada · ") + size.Width + " × " + size.Height + " px  ·  " + (100+CurrentEdit.ExtraZoom)+" %" :
                !span && currentWall[sel]!=null && Target()==null ? L.T("Vista actual de Windows. Elige una imagen para editarla.") : "";
        }

        int left = S(366), pad = S(48), top = S(58), bottom = DeskY() - S(58);
        sc = Math.Min((preview.Width - left - pad) / (float)box.Width, (bottom - top) / (float)box.Height);
        if (sc <= 0) return;
        org = new Point(left + (int)((preview.Width - left - pad - box.Width * sc) / 2), top + (int)((bottom - top - box.Height * sc) / 2));

        // Se dibuja desde la copia liviana. Si aún no está lista, se pide y se deja lo que había hasta que llegue.
        if (span)
        {
            using (var src = spanPath == null ? null : Small(spanPath))
            if (spanPath == null || src != null)
            {
                if (prevSpan != null) prevSpan.Dispose();
                prevSpan = src == null ? null : Core.Render(src, (int)(box.Width * sc), (int)(box.Height * sc), fit, v, sc * Ratio(spanPath, src), hs,CurrentEdit);
            }
        }
        else
            for (int i = 0; i < mons.Count; i++)
            using (var src = perPath[i] == null ? (currentWall[i] == null ? null : Small(currentWall[i])) : Small(perPath[i]))
            {
                if (perPath[i] != null && src == null) continue;
                if (prevPer[i] != null) prevPer[i].Dispose();
                var photo=EditFor(KeyFor(perPath[i],i));
                prevPer[i] = src == null ? null : perPath[i] == null ? new Bitmap(src, Math.Max(1,(int)(mons[i].L.Width * sc)), Math.Max(1,(int)(mons[i].L.Height * sc))) : Core.Render(src, (int)(mons[i].L.Width * sc), (int)(mons[i].L.Height * sc), photo.Fit, photo.Y, sc / mons[i].Scale * Ratio(perPath[i], src), photo.X,photo);
            }
        preview.Invalidate();
    }

    readonly HashSet<string> pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // Copia liviana de la imagen; si falta, se prepara en otro hilo y al llegar se redibuja con fundido.
    void ClearUnreadable(string path)
    {
        bool changed=false;
        if(string.Equals(path,spanPath,StringComparison.OrdinalIgnoreCase)) { spanPath=null;changed=true; }
        for(int i=0;i<perPath.Length;i++) {
            if(string.Equals(path,perPath[i],StringComparison.OrdinalIgnoreCase)) {perPath[i]=null;changed=true;}
            if(string.Equals(path,currentWall[i],StringComparison.OrdinalIgnoreCase)) {currentWall[i]=null;changed=true;}
        }
        if(changed) {
            Rebuild();
            status.Text=string.Format(L.T("No se pudo leer {0}. Elige otra imagen."),Path.GetFileName(path));
        }
    }
    Bitmap Small(string path)
    {
        var b = Core.PreviewOf(path);
        if (b != null || !pending.Add(path)) return b;
        var t = new Thread(delegate ()
        {
            string err = null;
            Bitmap fresh = null;
            try { fresh = Core.Prepare(path, ThumbSize); }
            catch (Exception ex) { err = ex.Message; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    pending.Remove(path);
                    var button = thumbs.Controls.OfType<LibraryItem>().FirstOrDefault(item => string.Equals((string)item.Tag, path, StringComparison.OrdinalIgnoreCase));
                    if (button != null)
                    {
                        var oldImage = button.BackgroundImage;
                        button.BackgroundImage = fresh;
                        button.Pixels = Core.SizeOf(path);
                        button.Dual = IsDual(path,button.Pixels);
                        if (libraryFilter==1 || libraryFilter==2) FilterLibrary();
                        if (oldImage != null) oldImage.Dispose();
                    }
                    else if (fresh != null) fresh.Dispose();
                    if (err != null) {ClearUnreadable(path);return;}
                    StartFade(); Rebuild();
                });
            }
            catch (InvalidOperationException) { if (fresh != null) fresh.Dispose(); } // ventana cerrada
        });
        t.IsBackground = true; t.Start();
        return null;
    }

    // «Centrar» va píxel a píxel del original: la copia liviana es más pequeña, así que se compensa.
    static float Ratio(string path, Bitmap small)
    {
        var s = Core.SizeOf(path);
        return s.IsEmpty ? 1f : s.Width / (float)small.Width;
    }

    // Fundido de ~180 ms: se fotografía la vista previa actual y se desvanece sobre la nueva.
    Bitmap fadeFrom; float fadeA; readonly System.Windows.Forms.Timer fadeT = new System.Windows.Forms.Timer { Interval = 15 };
    DateTime fadeStart;

    void StartFade()
    {
        if (!smooth || preview.Width <= 0 || preview.Height <= 0) return;
        var snap = new Bitmap(preview.Width, preview.Height);
        using (var gfx = Graphics.FromImage(snap)) PaintStudio(gfx);
        if (fadeFrom != null) fadeFrom.Dispose();
        fadeFrom = snap; fadeA = 1f; fadeStart = DateTime.Now;
        fadeT.Start();
    }

    void FadeTick()
    {
        fadeA = 1f - (float)(DateTime.Now - fadeStart).TotalMilliseconds / 180f;
        if (fadeA <= 0) { fadeT.Stop(); fadeA = 0; if (fadeFrom != null) { fadeFrom.Dispose(); fadeFrom = null; } }
        preview.Invalidate();
    }

    Rectangle Scaled(Rectangle r)
    {
        return new Rectangle(org.X + (int)((r.X - box.X) * sc), org.Y + (int)((r.Y - box.Y) * sc), (int)(r.Width * sc), (int)(r.Height * sc));
    }

    // Etiqueta «Mejorando…» en la esquina superior derecha de la pantalla cuya imagen se mejora.
    Rectangle BadgeRect(int i)
    {
        var rr = Scaled(mons[i].L);
        var ts = TextRenderer.MeasureText(L.T("Mejorando…"), Font);
        int w = ts.Width + S(40), h = ts.Height + S(10);
        return new Rectangle(rr.Right - w - S(10), rr.Y + S(10), w, h);
    }

    void PaintPreview(object s, PaintEventArgs e)
    {
        var T = Theme.Cur; var g = e.Graphics;
        PaintStudio(g);
        if (fadeFrom != null && fadeA > 0)
        {
            // curva suave: empieza rápido y se asienta
            float a = fadeA * fadeA;
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = a });
                g.DrawImage(fadeFrom, new Rectangle(0, 0, fadeFrom.Width, fadeFrom.Height), 0, 0, fadeFrom.Width, fadeFrom.Height, GraphicsUnit.Pixel, ia);
            }
        }
    }

    void ClickPreview(object s, MouseEventArgs e)
    {
        if (span) return;
        for (int i = 0; i < mons.Count; i++)
            if (Scaled(mons[i].L).Contains(e.Location)) { sel = i; Rebuild(); return; }
    }

    IEnumerable<string> LibraryFiles(string dir)
    {
        try {
            if(!Directory.Exists(dir)) return new string[0];
            return new DirectoryInfo(dir).GetFiles()
                .Where(f=>ImageExtensions.Contains(f.Extension))
                .OrderByDescending(f=>f.LastWriteTimeUtc).Select(f=>f.FullName).ToArray();
        }
        catch(Exception ex) {
            if(!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)) throw;
            status.Text=L.T("No se pudo leer la carpeta ")+dir+". "+ex.Message;
            return new string[0];
        }
    }
    static readonly HashSet<string> ImageExtensions=new HashSet<string>(new[]{".jpg",".jpeg",".png",".bmp"},StringComparer.OrdinalIgnoreCase);

    // Agrupar cambios para evitar recorrer miles de elementos por cada miniatura.
    readonly System.Windows.Forms.Timer filterTimer=new System.Windows.Forms.Timer {Interval=160};

    void LoadThumbs()
    {
        filterTimer.Stop();
        int gen = ++thumbGen;
        var bases = OutDir == lib ? new[] { lib } : new[] { OutDir, lib };
        var dirs = bases.Select(b => Path.Combine(b, "mejoras")).Concat(bases);
        var files=dirs.SelectMany(LibraryFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var keep=new HashSet<string>(files,StringComparer.OrdinalIgnoreCase);
        var existing=thumbs.Controls.OfType<LibraryItem>().ToDictionary(c=>(string)c.Tag,StringComparer.OrdinalIgnoreCase);
        librarySelection = null;
        thumbs.SuspendLayout();
        thumbs.Controls.Remove(libraryEmpty);
        foreach(var pair in existing)
        {
            if(keep.Contains(pair.Key)) continue;
            var c=pair.Value;
            savedTip.SetToolTip(c,null);
            if(c.BackgroundImage!=null)c.BackgroundImage.Dispose();
            c.Dispose();
            Core.Forget(pair.Key);
        }
        var todo = new List<LibraryItem>();
        int index=0;
        foreach (var f in files)
        {
            LibraryItem old;
            if(existing.TryGetValue(f,out old))
            {
                if(old.BackgroundImage==null || old.Stamp==null || old.Stamp!=Versions.Stamp(f))
                    todo.Add(old);
                if(thumbs.Controls[index]!=old) thumbs.Controls.SetChildIndex(old,index);
                index++;
                continue;
            }
            // La miniatura llega en segundo plano (Core.Prepare); mientras, un recuadro del tema.
            var b = new LibraryItem { Size = new Size(S(168), S(102)), Favorite = favorites.Contains(f), Tag = f, Text = Path.GetFileName(f), Margin = new Padding(0, 0, S(10), 0), Tip = savedTip,
                TipFile = Path.GetFileName(f) + L.T("\nClic derecho para elegir 1 o 2 pantallas"), AccessibleName = Path.GetFileNameWithoutExtension(f) + L.T(" (F para favorito, Supr para eliminar)") };
            ConfigureTag(b,f);
            todo.Add(b);
            savedTip.SetToolTip(b, b.TipFile);
            b.Click += delegate (object s, EventArgs e) { Assign((string)((Button)s).Tag); };
            string file = f;
            var thumb = b;
            b.ToggleFavorite = delegate { SetFavorite(thumb, !thumb.Favorite); };
            b.DeleteClicked += delegate { DeleteImage(file, thumb); };
            thumbs.Controls.Add(b);
            if(index!=thumbs.Controls.Count-1) thumbs.Controls.SetChildIndex(b,index);
            index++;
        }
        thumbs.Controls.Add(libraryEmpty);
        thumbs.ResumeLayout(true);
        FilterLibrary();

        // Un solo hilo lee cada archivo una vez (miniatura + copia liviana), la imagen elegida primero.
        // Así abrir la app es inmediato y elegir cualquier fondo ya no espera a leer el disco.
        if(todo.Count==0) return;
        string first = Target();
        var order = todo.OrderBy(b => string.Equals((string)b.Tag, first, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
        var size = new Size(S(168), S(102));
        var t = new Thread(delegate ()
        {
            foreach (var b in order)
            {
                if (gen != thumbGen) return; // la biblioteca se recargó: este hilo ya no sirve
                string f = (string)b.Tag;
                string stamp=Versions.Stamp(f);
                Bitmap th = null; Size pixels = Size.Empty;
                try { th = Core.Prepare(f, size); pixels = Core.SizeOf(f); } catch (Exception) { } // archivo dañado: se quita
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (gen != thumbGen || b.IsDisposed) { if (th != null) th.Dispose(); return; }
                        if (th == null)
                        {
                            savedTip.SetToolTip(b,null);
                            if(b.BackgroundImage!=null) b.BackgroundImage.Dispose();
                            b.Dispose();
                            Core.Forget(f);
                            filterTimer.Start();
                            ClearUnreadable(f);
                            return;
                        }
                        var previous = b.BackgroundImage;
                        b.Stamp=stamp;
                        b.Pixels = pixels;
                        b.Dual = IsDual(f,pixels);
                        b.BackgroundImage = th;
                        if (previous != null) previous.Dispose();
                        if (libraryFilter == 1 || libraryFilter == 2) filterTimer.Start();
                        if (string.Equals(f, Target(), StringComparison.OrdinalIgnoreCase) || perPath.Contains(f, StringComparer.OrdinalIgnoreCase)) { StartFade(); Rebuild(); }
                    });
                }
                catch (InvalidOperationException) { if (th != null) th.Dispose(); return; } // ventana cerrada
            }
        });
        t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
    }

    volatile int thumbGen;
    static Size ThumbSize { get { return new Size(S(168), S(102)); } }

    bool noAsk; // «Estoy de acuerdo, no volver a preguntar» (ajustes.txt: borrar_sin_preguntar=1)

    void DeleteImage(string path, Button thumb)
    {
        if (!noAsk)
        {
            bool dontAsk;
            if (!ConfirmDelete(Path.GetFileName(path), out dontAsk)) return;
            if (dontAsk) { noAsk = true; SaveSettings(); }
        }
        try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); } // a la papelera: se puede recuperar
        catch (Exception ex) { status.Text = L.T("No se pudo eliminar: ") + ex.Message; return; }
        bool tagRemoved=SaveScreen(path,null);
        Core.Forget(path);
        // Solo se quita esta miniatura: recargar todas decodificaba cada imagen entera y congelaba la ventana.
        savedTip.SetToolTip(thumb, null);
        if (thumb is LibraryItem) SetFavorite((LibraryItem)thumb, false);
        thumbs.Controls.Remove(thumb);
        if (thumb.BackgroundImage != null) thumb.BackgroundImage.Dispose();
        thumb.Dispose();
        FilterLibrary();
        bool shown = false;
        if (string.Equals(spanPath, path, StringComparison.OrdinalIgnoreCase)) { spanPath = null; shown = true; }
        for (int i = 0; i < perPath.Length; i++)
            if (string.Equals(perPath[i], path, StringComparison.OrdinalIgnoreCase)) { perPath[i] = null; shown = true; }
        if (shown) Rebuild();
        if (tagRemoved) status.Text = L.T("Enviada a la papelera: ") + Path.GetFileName(path);
    }

    bool ConfirmDelete(string name, out bool dontAsk)
    {
        using (var d = Dialog(L.T("Eliminar imagen")))
        {
            var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            flow.Controls.Add(new Label { Text = string.Format(L.T("¿Eliminar «{0}»?"),name), AutoSize = true, MaximumSize = new Size(S(420), 0), Font = new Font(Font, FontStyle.Bold) });
            flow.Controls.Add(new Label { Text = L.T("Irá a la papelera de reciclaje; desde ahí puedes recuperarla."), AutoSize = true, ForeColor = Muted, Tag = "muted", Margin = new Padding(0, S(6), 0, S(10)) });
            var chk = new Check(L.T("Estoy de acuerdo, no volver a preguntar")) { Margin = new Padding(0, 0, 0, S(12)) };
            flow.Controls.Add(chk);
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right };
            var yes = MakeButton(L.T("Eliminar")); yes.Kind = Fancy.Kinds.Danger; yes.DialogResult = DialogResult.OK;
            var no = MakeButton(L.T("Cancelar")); no.DialogResult = DialogResult.Cancel;
            row.Controls.AddRange(new Control[] { no, yes });
            flow.Controls.Add(row);
            flow.Location = new Point(S(22), S(18)); flow.Margin = new Padding(0, 0, S(22), S(18));
            d.Controls.Add(flow);
            d.AcceptButton = yes; d.CancelButton = no;
            bool ok = d.ShowDialog(this) == DialogResult.OK;
            dontAsk = ok && chk.Checked;
            return ok;
        }
    }

    void Assign(string path)
    {
        if (mons.Count == 0) return;
        if (string.Equals(Target(), path, StringComparison.OrdinalIgnoreCase)) { Rebuild(); return; }
        StartFade();
        if (span) spanPath = path; else perPath[sel] = path;
        status.Text = "";
        Rebuild();
    }

    void Upload()
    {
        using (var d = new OpenFileDialog { Filter = L.T("Imágenes")+"|*.jpg;*.jpeg;*.png;*.bmp", Multiselect = true, Title = L.T("Subir fondos") })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            string first = null;
            foreach (var f in d.FileNames)
            {
                try
                {
                    using (var fs = File.OpenRead(f)) using (Image.FromStream(fs)) { } // valida que sea una imagen
                    string to = OutDir; // la carpeta de Guardados si hay una; si no, Fondos
                    string dest = Path.Combine(to, Path.GetFileName(f));
                    if (!string.Equals(Path.GetFullPath(f), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                    {
                        string name = Path.GetFileNameWithoutExtension(f), ext = Path.GetExtension(f);
                        for (int n = 2; File.Exists(dest); n++) dest = Path.Combine(to, name + " (" + n + ")" + ext);
                        File.Copy(f, dest);
                    }
                    if (first == null) first = dest;
                }
                catch (Exception ex) { status.Text = L.T("No se pudo abrir ") + Path.GetFileName(f) + ": " + ex.Message; }
            }
            LoadThumbs();
            if (first != null) Assign(first);
        }
    }

    // Consultar también las pantallas desconectadas. Ante cualquier duda se conservan los JPG.
    Dictionary<string, string> Wallpapers()
    {
        try
        {
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            uint count = wp.GetMonitorDevicePathCount();
            for (uint i = 0; i < count; ++i)
            {
                string id = wp.GetMonitorDevicePathAt(i);
                if (string.IsNullOrEmpty(id)) return null;
                paths[id] = wp.GetWallpaper(id);
            }
            return paths.Count == count && mons.All(m => paths.ContainsKey(m.Id)) ? paths : null;
        }
        catch (COMException) { return null; }
    }

    internal static string Fingerprint(string path)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        using (var file = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
    }

    void CleanReplaced(string dir, Dictionary<string, string> before, Dictionary<string, string> written)
    {
        if (before == null) return;
        var after = Wallpapers();
        if (after == null || after.Count != before.Count || !before.Keys.All(after.ContainsKey)
            || after.Values.Any(string.IsNullOrWhiteSpace)
            || written.Any(pair => !string.Equals(after[pair.Key], pair.Value, StringComparison.OrdinalIgnoreCase))) return;

        // Solo candidatos sustituidos en esta operación, nunca recorrer y borrar el directorio.
        foreach (string id in written.Keys)
        {
            string old = before[id];
            if (string.IsNullOrEmpty(old) || after.Values.Contains(old, StringComparer.OrdinalIgnoreCase)) continue;
            try
            {
                if (!string.Equals(Path.GetDirectoryName(old), dir, StringComparison.OrdinalIgnoreCase)) continue;
                var match = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(old),
                    @"^DuoFondos-[a-f0-9]{32}-([A-F0-9]{64})\.jpg$");
                if (match.Success && File.Exists(old) && Fingerprint(old) == match.Groups[1].Value)
                    File.Delete(old);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
        }
    }

    void Apply()
    {
        if (mons.Count == 0) return;
        string target = Target();
        if (target == null) { status.Text = L.T("Elige un fondo primero."); return; }
        Cursor = Cursors.WaitCursor;
        try
        {
            WriteWallpaper(target,span?-1:sel,CurrentEdit);
            status.Text = span ? L.T("✓ Fondo extendido aplicado.") : L.T("✓ Fondo aplicado.");
        }
        catch (Exception ex) { status.Text = L.T("No se pudo aplicar: ") + ex.Message; }
        finally { Cursor = Cursors.Default; }
    }

    // El programador no cambia la selección ni el historial del editor.
    void WriteWallpaper(string target,int monitor,PhotoEdit edit)
    {
        foreach(var m in mons) {
            var r=wp.GetMonitorRECT(m.Id);
            if(Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom)!=m.R)
                throw new IOException(L.T("Cambió la disposición de las pantallas. Vuelve a abrir Duo fondos."));
        }
        string dir=Path.Combine(lib,"_aplicados");
        Directory.CreateDirectory(dir);
        var before = Wallpapers();
        var written = new Dictionary<string, string>();
        using (var src = Core.Load(target))
        {
            if (monitor<0)
            {
                var parts = Core.SpanParts(src, mons.Select(m => m.L).ToArray(), mons.Select(m => m.R.Size).ToArray(), edit.Fit, edit.Y, edit.X,edit);
                try
                {
                    wp.SetPosition(4); // La posición es global. Solo cambiarla al aplicar a todas.
                    for (int i = 0; i < mons.Count; i++) written[mons[i].Id] = SetOne(i, parts[i], dir);
                }
                finally { foreach (var part in parts) part.Dispose(); }
            }
            else
            {
                var m = mons[monitor];
                using (var img = Core.Render(src, m.R.Width, m.R.Height, edit.Fit, edit.Y, 1f, edit.X,edit))
                    written[m.Id] = SetOne(monitor, img, dir);
            }
        }
        CleanReplaced(dir, before, written);
    }

    string SetOne(int i, Bitmap img, string dir)
    {
        var m = mons[i];
        string prefix = Path.Combine(dir, "DuoFondos-" + Guid.NewGuid().ToString("N"));
        string temp = prefix + ".tmp";
        string path;
        try
        {
            using (var fixedImage = Core.ColorFix(img, m.B, m.Sat, m.T, m.M)) Core.SaveJpg(fixedImage, temp);
            path = prefix + "-" + Fingerprint(temp) + ".jpg";
            File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        wp.SetWallpaper(m.Id, path);
        currentWall[i] = path;
        return path;
    }

    static readonly Dictionary<string, string> ModelInfo = new Dictionary<string, string>
    {
        { "remacri-4x", L.T("Uso general · recomendado para tus fondos\nNatural: conserva texturas, polvo de estrellas y nebulosas.\nPoco suavizado, sin exagerar bordes.\n33 MB") },
        { "ultrasharp-4x", L.T("Fotos y renders realistas\nEl más nítido y contrastado.\nEn imágenes con ruido o JPEG puede marcar defectos o crear halos.\n33 MB · velocidad parecida a remacri") },
        { "digital-art-4x", L.T("Anime, ilustración y colores planos\nLíneas limpias y colores lisos.\nSuaviza texturas finas: grano y estrellas pequeñas pueden perderse.\n9 MB · más rápido que remacri") },
        { "upscayl-lite-4x", L.T("Pruebas rápidas o imágenes muy grandes\nPara equipos con recursos limitados.\nMenos detalle que los demás.\n2,4 MB") },
    };

    // Ventanita con la explicación del modelo: al pasar por las opciones de la lista y sobre el selector cerrado.
    void SetupModelTips()
    {
        var tip = new ToolTip { OwnerDraw = true, InitialDelay = 300, AutoPopDelay = 20000, ReshowDelay = 100 };
        Func<object, string> info = it =>
        {
            string d;
            return it!=null && ModelInfo.TryGetValue((string)it, out d) ? d : L.T("Modelo de IA ×4 de la carpeta «modelos».");
        };
        var tipFont = new Font(Font.FontFamily, 9.5f);
        var tipBold = new Font(tipFont, FontStyle.Bold);
        tip.Popup += (s, e) =>
        {
            var sz = TextRenderer.MeasureText(tip.GetToolTip(e.AssociatedControl).Length > 0 ? tip.GetToolTip(e.AssociatedControl) : lastTip, tipBold);
            e.ToolTipSize = new Size(sz.Width + S(20), sz.Height + S(14));
        };
        tip.Draw += (s, e) =>
        {
            using (var bg = new SolidBrush(Theme.Cur.Surface)) e.Graphics.FillRectangle(bg, e.Bounds);
            using (var br = new Pen(Accent)) e.Graphics.DrawRectangle(br, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            var lines = e.ToolTipText.Split('\n');
            var r = Rectangle.Inflate(e.Bounds, -S(10), -S(7));
            TextRenderer.DrawText(e.Graphics, lines[0], tipBold, r, Fore, TextFormatFlags.Left | TextFormatFlags.Top);
            r.Y += TextRenderer.MeasureText(lines[0], tipBold).Height;
            TextRenderer.DrawText(e.Graphics, string.Join("\n", lines.Skip(1)), tipFont, r, Muted, TextFormatFlags.Left | TextFormatFlags.Top);
        };

        // Opción bajo el ratón en la lista abierta: su explicación a la derecha, a su altura.
        cModel.ItemHover += (i, r) =>
        {
            lastTip = info(cModel.Items[i]);
            tip.Show(lastTip, cModel, cModel.Width + S(10), cModel.Height + S(2) + r.Y);
        };
        cModel.DropDownClosed += delegate { tip.Hide(cModel); tip.SetToolTip(cModel, info(cModel.SelectedItem)); };
        cModel.DropDown += delegate { tip.SetToolTip(cModel, ""); }; // con la lista abierta manda la de cada opción
        if (cModel.SelectedItem != null) tip.SetToolTip(cModel, info(cModel.SelectedItem));
        cModel.SelectedIndexChanged += delegate { if (!cModel.DroppedDown) tip.SetToolTip(cModel, info(cModel.SelectedItem)); };
    }
    string lastTip = "";

    const float MaxAi = 4f; // los modelos incluidos escalan ×4; más allá la IA no aporta detalle

    // Cuánto tiene que crecer la imagen para verse a resolución real en lo que se va a aplicar:
    // todo el lienzo extendido (a la densidad de la pantalla más fina) o la pantalla elegida, según el ajuste.
    float Wanted(Size img, out Size need)
    {
        float hi = mons.Max(m => m.Scale);
        need = span ? new Size((int)Math.Round(box.Width * hi), (int)Math.Round(box.Height * hi)) : mons[sel].R.Size;
        return Core.PhotoScale(img,need.Width,need.Height,fit,1f,hs,CurrentEdit.Zoom);
    }

    // Mejora la imagen elegida con IA justo hasta la resolución que piden tus pantallas (máx. ×4),
    // en segundo plano, y la añade a la biblioteca.
    static void DiscardTemp(string path)
    {
        if (path == null) return;
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Enhance()
    {
        string path = Target();
        if (path == null) { status.Text = L.T("Elige una imagen primero."); return; }
        if (enhancing || closing) return;
        bool originalSpan = span;
        int originalMonitor = sel;
        string model = (string)cModel.SelectedItem;
        LocalModel selectedModel=models.FirstOrDefault(m=>m.Name==model);
        if(selectedModel==null || !EnginePresent) {status.Text=L.T("Revisa Hardware y modelos de IA en el menú.");return;}
        string sourceStamp=Versions.Stamp(path);
        string startKey=KeyFor(path,originalSpan?-1:originalMonitor);
        Bitmap src;
        try { src = Core.Load(path); }
        catch (Exception ex) { status.Text = L.T("No se pudo leer la imagen: ") + ex.Message; return; }
        Size need;
        float want = Wanted(src.Size, out need), f = Math.Min(want, MaxAi);
        if (want <= 1.02f)
        {
            status.Text = fit == Core.Centrar ? L.T("En «Centrar» la imagen va píxel a píxel: no hace falta mejorarla.")
                : L.T("Tu imagen (") + src.Width + "×" + src.Height + L.T(") ya cubre tus pantallas: no hace falta mejorarla.");
            src.Dispose(); return;
        }
        // shortcut: el resultado se crea entero en memoria; por encima de ~250 MP no cabe con holgura.
        if ((double)src.Width * f * src.Height * f > 250000000d)
        {
            status.Text = L.T("El resultado sería demasiado grande (") + Math.Round(src.Width * f) + "×" + Math.Round(src.Height * f) + ").";
            src.Dispose(); return;
        }
        string outDir = OutDir;
        string limitNote = want > MaxAi ? L.T(" (la IA llega hasta ×4; el resto lo estira al aplicar)") : "";
        bApply.Enabled = false;
        cancelUp = false;
        enhancing = true;
        busyMon = span ? mons.Count - 1 : sel;
        spinT.Start();
        var t0 = DateTime.Now;
        string what = L.T("Mejorando ×") + f.ToString("0.0") + L.T(" con ") + model;
        card.Begin(model, src.Size, new Size((int)Math.Round(src.Width*f),(int)Math.Round(src.Height*f)), src);
        card.Set(L.T("Preparando el modelo…"), 0, "");
        card.Visible = true; card.BringToFront();
        Rebuild();
        upThread = new System.Threading.Thread(() =>
        {
            string msg = null; string outPath = null; string temp = null;
            Bitmap r = null;
            try
            {
                if(selectedModel.Inspect(Upscaler.Folder)!="") throw new IOException(L.T("Revisa el modelo en el menú de IA."));
                bool gpu = CanAccelerate(cpuOnly);
                using (var up = new Upscaler(Path.Combine(Upscaler.Folder, model + ".param"), gpu))
                {
                    r = up.Upscale(src, gpu ? 256 : 128, f,
                    (d, n) => BeginInvoke(new Action(() =>
                    {
                        if (cancelUp) return;
                        double left = d > 0 ? (DateTime.Now - t0).TotalSeconds * (n - d) / d : 0;
                        card.Set(what + (gpu ? " (GPU)" : " (CPU)") + "… " + (100 * d / n) + " %", 100 * d / n,
                            d == 0 ? "" : left < 60 ? L.T("Quedan ~") + Math.Max(1, (int)Math.Round(left)) + " s" : L.T("Quedan ~") + (int)Math.Round(left / 60) + " min");
                    })),
                    () => cancelUp);
                    if (r == null || cancelUp) msg = L.T("Mejora cancelada."); // por «Cancelar» o al cerrar
                    else
                    {
                    string name = Path.GetFileNameWithoutExtension(path), tag = " (IA " + model + " " + r.Width + "x" + r.Height;
                    string dir = Path.Combine(outDir, "mejoras"); // originales fuera, mejoradas dentro
                    Directory.CreateDirectory(dir);
                    outPath = Path.Combine(dir, name + tag + ").png");
                    for (int k = 2; File.Exists(outPath); k++) outPath = Path.Combine(dir, name + tag + " " + k + ").png");
                    temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
                    BeginInvoke(new Action(() => { if (!cancelUp) card.Set(L.T("Guardando PNG…"), 100, ""); }));
                    r.Save(temp, ImageFormat.Png);
                    msg = L.T("✓ Listo: ") + r.Width + "×" + r.Height + L.T(" en ") + (int)(DateTime.Now - t0).TotalSeconds + " s" + limitNote + L.T(". Guardado en ") + dir;
                    }
                }
            }
            catch (Exception ex) { msg = L.T("No se pudo mejorar: ") + ex.Message; outPath = null; }

            try
            {
                BeginInvoke(new Action(() =>
                {
                    using (src)
                    using (r)
                    {
                        // Publicar en el hilo de interfaz para ordenar la operación respecto de Cancelar.
                        try
                        {
                            if (cancelUp) { outPath = null; msg = L.T("Mejora cancelada."); }
                            else if (outPath != null) { File.Move(temp, outPath); temp = null; }
                        }
                        catch (Exception ex) { outPath = null; msg = L.T("No se pudo guardar: ") + ex.Message; }
                        finally { DiscardTemp(temp); }
                        enhancing = false;
                        if (closing) { Close(); return; }
                        busyMon = -1; spinT.Stop();
                        card.Visible = false;
                        bApply.Enabled = true;
                        status.Text = msg;
                        Rebuild();
                        if (outPath != null)
                        {
                            var inherited=EditFor(startKey);
                            if(!inherited.Equals(new PhotoEdit())) {
                                if(inherited.Fit==Core.Centrar) {
                                    inherited.ExtraZoom=0;
                                    inherited.Horizontal=Math.Max(-50,Math.Min(50,inherited.Horizontal));
                                }
                                edits[KeyFor(outPath,originalSpan?-1:originalMonitor)]=inherited;
                                dirty=true; FlushEdits();
                            }
                            try { if(versions!=null) versions.Record(outPath,path,sourceStamp); }
                            catch(Exception ex) { msg=L.T("PNG guardado. No se pudo registrar el original: ")+ex.Message; }
                            if (!SaveScreen(outPath,originalSpan)) msg = status.Text;
                            LoadThumbs();
                            if (span == originalSpan && sel == originalMonitor &&
                                string.Equals(Target(), path, StringComparison.OrdinalIgnoreCase))
                                Assign(outPath);
                            status.Text = msg;
                            if (Visible)
                            {
                                try
                                {
                                    using (var compare = new Comparison(src,r,model,Screen.FromControl(this).WorkingArea))
                                        compare.ShowDialog(this);
                                }
                                catch (Exception ex) { status.Text=L.T("PNG guardado. No se pudo comparar: ")+ex.Message; }
                            }
                        }
                    }
                }));
            }
            catch (InvalidOperationException) { src.Dispose(); if (r!=null) r.Dispose(); DiscardTemp(temp); } // ventana cerrada
        });
        upThread.IsBackground = true;
        upThread.Start();
    }

    // ajustes.txt: "y=<id de pantalla>|altura" y "color=<id de pantalla>|brillo|saturación|temperatura|tono".
    void LoadSettings()
    {
        if (!File.Exists(cfg)) return;
        try
        {
            foreach (var line in File.ReadAllLines(cfg))
            {
                int d;
                // formato anterior: un solo desnivel de la derecha respecto de la izquierda
                if (line.StartsWith("dy=") && mons.Count == 2 && int.TryParse(line.Substring(3), out d))
                    SetY(mons, 1, mons[0].L.Y + Math.Max(-1440, Math.Min(1440, d)));
                if (line.StartsWith("y="))
                {
                    var py = line.Substring(2).Split('|');
                    int k = mons.FindIndex(x => py.Length == 2 && x.Id == py[0]);
                    if (k >= 0 && int.TryParse(py[1], out d)) SetY(mons, k, Math.Max(-1440, Math.Min(1440, d)));
                }
                if (line.StartsWith("guardados=") && line.Length > 10) savedDir = line.Substring(10);
                if (line == "borrar_sin_preguntar=1") noAsk = true;
                if (line.StartsWith("separacion=") && int.TryParse(line.Substring(11), out d)) gap = Math.Max(0, Math.Min(400, d));
                if (!line.StartsWith("color=")) continue;
                var p = line.Substring(6).Split('|');
                var m = mons.FirstOrDefault(x => p.Length == 5 && x.Id == p[0]);
                if (m == null) continue;
                var v4 = p.Skip(1).Select(x => { int n; return int.TryParse(x, out n) ? Math.Max(-50, Math.Min(50, n)) : 0; }).ToArray();
                m.B = v4[0]; m.Sat = v4[1]; m.T = v4[2]; m.M = v4[3];
            }
        }
        catch (IOException) { } // ajustes ilegibles: se usan los de Windows
    }

    void SaveSettings()
    {
        var lines = new List<string>();
        foreach (var m in mons) lines.Add("y=" + m.Id + "|" + m.L.Y);
        if (savedDir != null) lines.Add("guardados=" + savedDir);
        if (noAsk) lines.Add("borrar_sin_preguntar=1");
        lines.Add("tema=" + Theme.Cur.Id);
        if (!smooth) lines.Add("transiciones=0");
        if(cpuOnly) lines.Add("solo_cpu=1");
        if (lastModel != null) lines.Add("modelo=" + lastModel);
        lines.Add("separacion=" + gap);
        foreach (var m in mons) lines.Add("color=" + m.Id + "|" + m.B + "|" + m.Sat + "|" + m.T + "|" + m.M);
        try { File.WriteAllLines(cfg, lines); }
        catch (Exception ex) { status.Text = L.T("No se pudo guardar la calibración: ") + ex.Message; }
    }

    // Calibración: la imagen a pantalla completa en todas las pantallas, con líneas guía a la misma
    // altura física. Se mueve el desnivel hasta que las líneas crucen sin saltos y se igualan los colores.
    void Calibrate()
    {
        if(mons.Count==0) {status.Text=L.T("Conecta una pantalla y vuelve a abrir Duo fondos.");return;}
        // La calibración reparte una imagen original entre las pantallas: nunca un trozo de «_aplicados».
        string path = new[] { spanPath, Target(), perPath[sel] }.Concat(perPath)
            .Concat(thumbs.Controls.OfType<Thumb>().Select(b => (string)b.Tag))
            .FirstOrDefault(f => f != null && !IsApplied(f) && File.Exists(f));
        if (path == null) { status.Text = L.T("Sube una imagen primero."); return; }
        // Las pantallas, en el sistema de coordenadas de esta ventana, en el mismo orden que mons.
        var scr = Screen.AllScreens.OrderBy(x => x.Bounds.X).ThenBy(x => x.Bounds.Y).ToArray();
        if (scr.Length != mons.Count) { status.Text = L.T("No se pudieron emparejar las pantallas."); return; }
        int n = mons.Count;
        var calibrationRects = mons.Select(m => m.L).ToArray();
        var adj = mons.Select(m => new[] { m.B, m.Sat, m.T, m.M }).ToArray();
        Image src;
        try { src = Core.Load(path); } catch (Exception ex) { status.Text = L.T("No se pudo leer la imagen: ") + ex.Message; return; }

        Bitmap[] baseP = null;
        var shown = new Bitmap[n];
        var walls = new Preview[n];
        var forms = new List<Form>();
        bool lines = true;

        Action<int> recolor = k =>
        {
            if (shown[k] != null) shown[k].Dispose();
            shown[k] = Core.ColorFix(baseP[k], adj[k][0], adj[k][1], adj[k][2], adj[k][3]);
            walls[k].Invalidate();
        };
        Action rebase = () =>
        {
            if (baseP != null) foreach (var b in baseP) b.Dispose();
            baseP = Core.SpanParts(src, calibrationRects, calibrationRects.Select(r => r.Size).ToArray(), fit, v, hs,CurrentEdit);
            for (int k = 0; k < n; k++) recolor(k);
        };

        for (int i = 0; i < n; i++)
        {
            int k = i;
            var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                Bounds = scr[i].Bounds, BackColor = Color.Black, ShowInTaskbar = false, TopMost = true };
            var w = new Preview { Dock = DockStyle.Fill };
            w.Paint += (s, e) =>
            {
                if (shown[k] == null) return;
                var g = e.Graphics;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(shown[k], w.ClientRectangle);
                if (!lines) return;
                float f2 = w.Height / (float)calibrationRects[k].Height; // píxeles de la ventana por píxel lógico
                using (var thin = new Pen(Color.FromArgb(230, 0, 255, 255), 2))
                using (var thick = new Pen(Color.FromArgb(230, 255, 220, 0), 4))
                    for (int j = -40; j <= 40; j++)
                    {
                        float y = (calibrationRects[0].Y + j * 80 - calibrationRects[k].Y) * f2;
                        if (y >= 0 && y <= w.Height) g.DrawLine(j % 4 == 0 ? thick : thin, 0, y, w.Width, y);
                    }
                // Diagonales a 45° en coordenadas físicas: con el «Marco» correcto siguen rectas al cruzar de pantalla.
                using (var diag = new Pen(Color.FromArgb(230, 255, 60, 200), 3))
                    for (int c = -6000; c <= 6000; c += 240)
                    {
                        float x0 = calibrationRects[k].X, x1 = calibrationRects[k].Right;
                        g.DrawLine(diag, 0, (x0 - c - calibrationRects[k].Y) * f2, w.Width, (x1 - c - calibrationRects[k].Y) * f2);
                    }
            };
            f.Controls.Add(w);
            walls[i] = w;
            forms.Add(f);
        }

        var panel = new Form { Text = L.T("Calibrar pantallas"), FormBorderStyle = FormBorderStyle.FixedToolWindow, TopMost = true,
            StartPosition = FormStartPosition.CenterScreen, BackColor = Bg, ForeColor = Fore, Font = Font,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, KeyPreview = true, ShowInTaskbar = false, Icon = Icon };
        UI.Style(panel);
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(S(18)), WrapContents = false };
        flow.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(S(560), 0), Margin = new Padding(0, 0, 0, S(10)),
            Text = L.T("1. Sube o baja cada pantalla con «Altura» hasta que cada línea guía cruce de una a otra sin saltar.\n2. Ajusta «Marco» hasta que las diagonales rosas sigan en línea recta al pasar el borde negro.\n3. Iguala los colores de las pantallas.\n4. Pulsa «Guardar» y luego «Aplicar» en la ventana principal.") });
        flow.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(S(560), 0), ForeColor = Muted, Tag = "muted", Margin = new Padding(0, 0, 0, S(8)),
            Text = L.T("Imagen: ") + Path.GetFileName(path) + L.T(" (extendida en las dos pantallas)") });

        var chk = new Check(L.T("Líneas guía")) { Checked = true };
        chk.CheckedChanged += delegate { lines = chk.Checked; foreach (var w in walls) w.Invalidate(); };
        flow.Controls.Add(chk);

        int cgap = gap;
        var rowG = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(6), 0, 0) };
        var gb = MakeGap();
        gb.ValueChanged += delegate { cgap = (int)gb.Value; SetGap(calibrationRects, cgap); rebase(); };
        rowG.Controls.Add(new Label { Text = L.T("Marco entre pantallas (mm × 4,3)"), AutoSize = true, ForeColor = Muted, Tag = "muted", Margin = new Padding(0, S(10), 0, 0) });
        rowG.Controls.Add(new SpinHost(gb, S(120)) { Margin = new Padding(S(10), 0, 0, 0) });
        if (n > 1) flow.Controls.Add(rowG);

        string[] names = { L.T("Brillo"), L.T("Saturación"), L.T("Temperatura (frío ↔ cálido)"), L.T("Tono (verde ↔ magenta)") };
        var bars = new List<Slider>();
        var cols = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(10), 0, 0) };
        for (int i = 0; i < n; i++)
        {
            int k = i;
            var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, S(18), 0) };
            col.Controls.Add(new Label { Text = mons[i].Name, AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
            var rowY = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(6), 0, 0) };
            var yb = MakeY(calibrationRects[k].Y, mons[i].Name);
            yb.Margin = new Padding(S(8), 0, 0, 0);
            yb.ValueChanged += delegate { calibrationRects[k] = new Rectangle(calibrationRects[k].X, (int)yb.Value, calibrationRects[k].Width, calibrationRects[k].Height); rebase(); };
            rowY.Controls.Add(new Label { Text = L.T("Altura (+ baja, − sube)"), AutoSize = true, ForeColor = Muted, Tag = "muted", Margin = new Padding(0, S(10), 0, 0) });
            rowY.Controls.Add(new SpinHost(yb, S(120)) { Margin = new Padding(S(10), 0, 0, 0) });
            col.Controls.Add(rowY);
            for (int q = 0; q < 4; q++)
            {
                int qq = q;
                col.Controls.Add(new Label { Text = names[q], AutoSize = true, ForeColor = Muted, Tag = "muted", Margin = new Padding(0, S(8), 0, 0) });
                var tb = new Slider { Minimum = -50, Maximum = 50, Value = adj[k][q], Width = S(240),
                    AccessibleName = names[q] + L.T(" de ") + mons[i].Name };
                tb.ValueChanged += delegate { adj[k][qq] = tb.Value; recolor(k); };
                col.Controls.Add(tb);
                bars.Add(tb);
            }
            cols.Controls.Add(col);
        }
        flow.Controls.Add(cols);

        var rowB = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(8), 0, 0) };
        var bReset = MakeButton(L.T("Restablecer colores"));
        bReset.Click += delegate { foreach (var tb in bars) tb.Value = 0; };
        var bSave = MakeButton(L.T("Guardar"));
        bSave.Kind = Fancy.Kinds.Primary;
        var bCancel = MakeButton(L.T("Cancelar"));
        bCancel.Click += delegate { panel.Close(); };
        bSave.Click += delegate
        {
            for (int i = 0; i < n; i++)
            {
                mons[i].L = calibrationRects[i];
                mons[i].B = adj[i][0]; mons[i].Sat = adj[i][1]; mons[i].T = adj[i][2]; mons[i].M = adj[i][3];
            }
            gap = cgap;
            box = Core.Bounds(mons.Select(m => m.L));
            for (int i = 0; i < n; i++) yBox[i].Value = Math.Max(-1440, Math.Min(1440, calibrationRects[i].Y));
            if (gapBox != null) gapBox.Value = gap;
            SaveSettings();
            status.Text = L.T("Calibración guardada. Pulsa «Aplicar» para usarla.");
            panel.Close();
        };
        rowB.Controls.AddRange(new Control[] { bReset, bSave, bCancel });
        flow.Controls.Add(rowB);
        panel.Controls.Add(flow);
        UI.Restyle(panel);
        panel.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) panel.Close(); };
        panel.FormClosed += delegate
        {
            src.Dispose();
            foreach (var f in forms) f.Close();
            foreach (var b in shown) if (b != null) b.Dispose();
            if (baseP != null) foreach (var b in baseP) b.Dispose();
            Rebuild();
        };

        Cursor = Cursors.WaitCursor;
        try
        {
            rebase();
            foreach (var f in forms) f.Show();
            panel.Show();
        }
        catch
        {
            src.Dispose();
            foreach (var f in forms) f.Dispose();
            panel.Dispose();
            throw;
        }
        finally { Cursor = Cursors.Default; }
    }
}

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest")
        {
            int r = Core.SelfTest();
            if (r == 0) r = Upscaler.SelfTest();
            FreeGpu();
            return r;
        }
        Application.ApplicationExit += delegate { FreeGpu(); };
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool restart=false;
        bool first;
        using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DuoFondos.Rust.Restore",out first))
        {
            if(!first) { if(!args.Contains("--bandeja")) wake.Set(); return 0; }
            L.RememberDefault();
            using(var form=new MainForm())
            using(var poll=new System.Windows.Forms.Timer {Interval=500})
            {
                poll.Tick+=delegate { if(wake.WaitOne(0)) form.RestoreStudio(); };
                poll.Start();
                Application.Run(form);
                restart=form.RestartForLanguage;
            }
        }
        if(restart)
        {
            try { System.Diagnostics.Process.Start(Application.ExecutablePath); }
            catch(System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(L.T("Vuelve a abrir Duo fondos para terminar el cambio."),"Duo fondos");
            }
        }
        return 0;
    }

    // ncnn pide liberar Vulkan antes de salir; si no, el proceso puede colgarse al cerrar.
    static void FreeGpu()
    {
        if (!Upscaler.Used) return;
        try { Ncnn.destroy_gpu_instance(); } catch (Exception) { }
    }
}


