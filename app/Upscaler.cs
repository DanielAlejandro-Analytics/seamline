// Escalado ×4 con IA, nativo: la misma receta que Upscayl (Real-ESRGAN sobre ncnn + Vulkan),
// llamando a ncnn.dll (Tencent, BSD-3) directamente. Modelos ncnn (.param + .bin) en la carpeta "modelos".
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

static class Ncnn
{
    const string D = "ncnn.dll";
    const CallingConvention C = CallingConvention.Cdecl;
    public const int BGR2RGB = 2 | (1 << 16), RGB2BGR = 1 | (2 << 16); // PIXEL_BGR2RGB, PIXEL_RGB2BGR

    [DllImport(D, CallingConvention = C)] public static extern IntPtr ncnn_option_create();
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_option_destroy(IntPtr opt);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_option_set_num_threads(IntPtr opt, int n);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_option_set_use_vulkan_compute(IntPtr opt, int enable);
    [DllImport(D, CallingConvention = C)] public static extern IntPtr ncnn_net_create();
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_net_destroy(IntPtr net);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_net_set_option(IntPtr net, IntPtr opt);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_net_set_vulkan_device(IntPtr net, int device);
    [DllImport(D, CallingConvention = C, CharSet = CharSet.Unicode)] public static extern int ncnn_net_load_param_w(IntPtr net, string path);
    [DllImport(D, CallingConvention = C, CharSet = CharSet.Unicode)] public static extern int ncnn_net_load_model_w(IntPtr net, string path);
    [DllImport(D, CallingConvention = C)] public static extern IntPtr ncnn_extractor_create(IntPtr net);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_extractor_destroy(IntPtr ex);
    [DllImport(D, CallingConvention = C, CharSet = CharSet.Ansi)] public static extern int ncnn_extractor_input(IntPtr ex, string name, IntPtr mat);
    [DllImport(D, CallingConvention = C, CharSet = CharSet.Ansi)] public static extern int ncnn_extractor_extract(IntPtr ex, string name, out IntPtr mat);
    [DllImport(D, CallingConvention = C)] public static extern IntPtr ncnn_mat_from_pixels(IntPtr pixels, int type, int w, int h, int stride, IntPtr allocator);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_mat_to_pixels(IntPtr mat, IntPtr pixels, int type, int stride);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_mat_substract_mean_normalize(IntPtr mat, float[] mean, float[] norm);
    [DllImport(D, CallingConvention = C)] public static extern int ncnn_mat_get_w(IntPtr mat);
    [DllImport(D, CallingConvention = C)] public static extern int ncnn_mat_get_h(IntPtr mat);
    [DllImport(D, CallingConvention = C)] public static extern void ncnn_mat_destroy(IntPtr mat);
    // Funciones C++ de ncnn sin equivalente en la interfaz C (nombres decorados de MSVC x64).
    [DllImport(D, CallingConvention = C, EntryPoint = "?get_gpu_count@ncnn@@YAHXZ")] public static extern int get_gpu_count();
    [DllImport(D, CallingConvention = C, EntryPoint = "?destroy_gpu_instance@ncnn@@YAXXZ")] public static extern void destroy_gpu_instance();
    [DllImport(D, CallingConvention = C, EntryPoint = "?get_default_gpu_index@ncnn@@YAHXZ")] public static extern int get_default_gpu_index();
}

sealed class Upscaler : IDisposable
{
    public const int Pad = 10; // margen por bloque para que no se noten las uniones (igual que Real-ESRGAN)
    static readonly float[] ToUnit = { 1 / 255f, 1 / 255f, 1 / 255f }, To255 = { 255f, 255f, 255f };
    public static bool Used; // se usó la GPU: liberar al salir

    IntPtr opt, net;
    readonly string inBlob, outBlob;
    public readonly bool Gpu;

    public static string Folder { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "modelos"); } }
    public static bool Available
    {
        get { return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ncnn.dll")) && Directory.Exists(Folder); }
    }

    public static int GpuCount()
    {
        try { Used = true; return Ncnn.get_gpu_count(); }
        catch (Exception) { return 0; } // sin Vulkan: se usa la CPU
    }

    public Upscaler(string paramPath, bool gpu)
    {
        // Entrada = salida de la capa Input; salida = primera salida de la última capa.
        var lines = File.ReadAllLines(paramPath).Where(l => l.Trim().Length > 0).ToArray();
        var inp = lines.Select(l => Split(l)).First(t => t[0] == "Input");
        inBlob = inp[4];
        var last = Split(lines[lines.Length - 1]);
        outBlob = last[4 + int.Parse(last[2])];

        Gpu = gpu;
        opt = Ncnn.ncnn_option_create();
        Ncnn.ncnn_option_set_num_threads(opt, Environment.ProcessorCount);
        Ncnn.ncnn_option_set_use_vulkan_compute(opt, gpu ? 1 : 0);
        net = Ncnn.ncnn_net_create();
        Ncnn.ncnn_net_set_option(net, opt);
        if (gpu) Ncnn.ncnn_net_set_vulkan_device(net, Ncnn.get_default_gpu_index()); // ncnn elige la dedicada antes que la integrada
        Used = true;
        if (Ncnn.ncnn_net_load_param_w(net, paramPath) != 0 || Ncnn.ncnn_net_load_model_w(net, Path.ChangeExtension(paramPath, ".bin")) != 0)
        {
            Dispose();
            throw new InvalidDataException(string.Format(L.T("No se pudo cargar el modelo {0}."), Path.GetFileNameWithoutExtension(paramPath)));
        }
    }

    static string[] Split(string l) { return l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); }

    // Escala por bloques de tile×tile con margen replicado del borde, hasta el factor f (≤ escala del
    // modelo; 0 = la del modelo). Devuelve null si se cancela.
    public Bitmap Upscale(Bitmap src, int tile, float f, Action<int, int> progress, Func<bool> cancel)
    {
        if (cancel()) return null;
        int W = src.Width, H = src.Height;
        byte[] sb; int ss;
        using (var s24 = src.Clone(new Rectangle(0, 0, W, H), PixelFormat.Format24bppRgb))
        {
            var sd = s24.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            ss = sd.Stride; sb = new byte[ss * H];
            Marshal.Copy(sd.Scan0, sb, 0, sb.Length);
            s24.UnlockBits(sd);
        }

        int nx = (W + tile - 1) / tile, ny = (H + tile - 1) / tile, total = nx * ny, done = 0, S = 0;
        Bitmap dst = null; Graphics g = null;
        var attr = new ImageAttributes();
        attr.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
        try
        {
            for (int ty = 0; ty < ny; ty++)
                for (int tx = 0; tx < nx; tx++)
                {
                    if (cancel()) return null;
                    int x0 = tx * tile, y0 = ty * tile, w = Math.Min(tile, W - x0), h = Math.Min(tile, H - y0);
                    int pw = w + 2 * Pad, ph = h + 2 * Pad;
                    var tb = new byte[pw * ph * 3];
                    for (int yy = 0; yy < ph; yy++)
                    {
                        int sy = Math.Max(0, Math.Min(H - 1, y0 - Pad + yy));
                        for (int xx = 0; xx < pw; xx++)
                        {
                            int sx = Math.Max(0, Math.Min(W - 1, x0 - Pad + xx));
                            Buffer.BlockCopy(sb, sy * ss + sx * 3, tb, (yy * pw + xx) * 3, 3);
                        }
                    }

                    byte[] ob = Run(tb, pw, ph, ref S);
                    if (cancel()) return null;
                    if (dst == null)
                    {
                        if (f <= 0 || f > S) f = S; // la IA no inventa más allá de la escala del modelo
                        dst = new Bitmap((int)Math.Round(W * f), (int)Math.Round(H * f), PixelFormat.Format24bppRgb);
                        g = Graphics.FromImage(dst);
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    }
                    // Bloque ×S (con su margen) reducido al factor pedido y recortado a su sitio:
                    // la calidad de escalar ×S y bajar, sin tener nunca la imagen ×S entera en memoria.
                    using (var tbmp = ToBitmap(ob, pw * S, ph * S))
                    {
                        g.SetClip(Rectangle.FromLTRB((int)Math.Round(x0 * f), (int)Math.Round(y0 * f),
                            (int)Math.Round((x0 + w) * f), (int)Math.Round((y0 + h) * f)));
                        float lx = (x0 - Pad) * f, ly = (y0 - Pad) * f;
                        g.DrawImage(tbmp, new[] { new PointF(lx, ly), new PointF(lx + pw * f, ly), new PointF(lx, ly + ph * f) },
                            new RectangleF(0, 0, tbmp.Width, tbmp.Height), GraphicsUnit.Pixel, attr);
                    }
                    progress(++done, total);
                    if (cancel()) return null;
                }
            g.Dispose(); g = null;
            var r = dst; dst = null;
            return r;
        }
        finally
        {
            attr.Dispose();
            if (g != null) g.Dispose();
            if (dst != null) dst.Dispose();
        }
    }

    static Bitmap ToBitmap(byte[] bgr, int w, int h)
    {
        var b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        for (int y = 0; y < h; y++) Marshal.Copy(bgr, y * w * 3, d.Scan0 + y * d.Stride, w * 3);
        b.UnlockBits(d);
        return b;
    }

    // Un bloque por la red: BGR 0..255 -> RGB 0..1 -> modelo -> ×255 -> BGR. S = escala del modelo.
    byte[] Run(byte[] tb, int pw, int ph, ref int S)
    {
        var pin = GCHandle.Alloc(tb, GCHandleType.Pinned);
        IntPtr m = IntPtr.Zero, o = IntPtr.Zero, ex = IntPtr.Zero;
        try
        {
            m = Ncnn.ncnn_mat_from_pixels(pin.AddrOfPinnedObject(), Ncnn.BGR2RGB, pw, ph, pw * 3, IntPtr.Zero);
            Ncnn.ncnn_mat_substract_mean_normalize(m, null, ToUnit);
            ex = Ncnn.ncnn_extractor_create(net);
            if (Ncnn.ncnn_extractor_input(ex, inBlob, m) != 0 || Ncnn.ncnn_extractor_extract(ex, outBlob, out o) != 0 || o == IntPtr.Zero)
                throw new InvalidOperationException(L.T("El modelo no devolvió resultado."));
            Ncnn.ncnn_mat_substract_mean_normalize(o, null, To255);
            int ow = Ncnn.ncnn_mat_get_w(o), oh = Ncnn.ncnn_mat_get_h(o);
            if (S == 0) S = ow / pw;
            if (S < 1 || ow != pw * S || oh != ph * S) throw new InvalidOperationException(L.T("Tamaño de salida inesperado: ") + ow + "×" + oh);
            var ob = new byte[ow * oh * 3];
            var po = GCHandle.Alloc(ob, GCHandleType.Pinned);
            try { Ncnn.ncnn_mat_to_pixels(o, po.AddrOfPinnedObject(), Ncnn.RGB2BGR, ow * 3); }
            finally { po.Free(); }
            return ob;
        }
        finally
        {
            if (o != IntPtr.Zero) Ncnn.ncnn_mat_destroy(o);
            if (m != IntPtr.Zero) Ncnn.ncnn_mat_destroy(m);
            if (ex != IntPtr.Zero) Ncnn.ncnn_extractor_destroy(ex);
            pin.Free();
        }
    }

    public void Dispose()
    {
        if (net != IntPtr.Zero) { Ncnn.ncnn_net_destroy(net); net = IntPtr.Zero; }
        if (opt != IntPtr.Zero) { Ncnn.ncnn_option_destroy(opt); opt = IntPtr.Zero; }
    }

    // Autoprueba: imagen pequeña con 9 bloques de 16 px; comprueba tamaño, colores y uniones a varios factores.
    public static int SelfTest()
    {
        string p = Path.Combine(Folder, "upscayl-lite-4x.param");
        if (!Available || LocalModel.Catalog().First(m=>m.Name=="upscayl-lite-4x").Inspect(Folder)!="") return 0; // sin motor instalado no hay nada que probar
        using (var src = new Bitmap(40, 36, PixelFormat.Format24bppRgb))
        {
            for (int y = 0; y < 36; y++)
                for (int x = 0; x < 40; x++)
                    src.SetPixel(x, y, x < 20 ? Color.FromArgb(200, 60, 40) : Color.FromArgb(40, 90, 210));
            using (var up = new Upscaler(p, GpuCount() > 0))
                foreach (float f in new[] { 4f, 2.5f, 9f }) // ×4 nativo, intermedio, y pedir de más (se limita a ×4)
                    using (var r = up.Upscale(src, 16, f, (a, b) => { }, () => false))
                    {
                        float k = Math.Min(f, 4f);
                        if (r.Width != (int)Math.Round(40 * k) || r.Height != (int)Math.Round(36 * k)) return 10;
                        var a1 = r.GetPixel((int)(8 * k), (int)(18 * k)); var b1 = r.GetPixel((int)(32 * k), (int)(18 * k));
                        if (Math.Abs(a1.R - 200) > 40 || Math.Abs(a1.B - 40) > 40) return 11; // rojo sigue rojo
                        if (Math.Abs(b1.B - 210) > 40 || Math.Abs(b1.R - 40) > 40) return 12; // azul sigue azul
                        var seam = r.GetPixel((int)(16 * k), (int)(16 * k)); // justo en una unión entre bloques
                        if (Math.Abs(seam.R - 200) > 40 || Math.Abs(seam.B - 40) > 40) return 13;
                    }
        }
        return 0;
    }
}
