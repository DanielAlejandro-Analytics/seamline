using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

partial class MainForm
{
    readonly HashSet<string> favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly string favoriteFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "favoritos.txt");
    readonly List<LibraryButton> libraryTabs = new List<LibraryButton>();
    readonly Label libraryEmpty = new Label { AutoSize = true, Tag = "muted", Margin = new Padding(S(8), S(38), 0, 0) };
    int libraryFilter;
    string librarySelection;
    Panel libraryRoot;

    // Una decisión explícita tiene prioridad incluso para imágenes panorámicas.
    readonly string screenFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pantallas.txt");
    readonly Dictionary<string,bool> screenTags = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);

    void ReadScreens()
    {
        if (!File.Exists(screenFile)) return;
        foreach (string line in File.ReadAllLines(screenFile))
            if (line.Length > 2 && line[1] == '\t' && (line[0]=='1' || line[0]=='2'))
                screenTags[line.Substring(2)] = line[0]=='2';
    }

    bool SaveScreen(string path, bool? dual)
    {
        bool previous;
        bool known = screenTags.TryGetValue(path,out previous);
        if (known ? dual == previous : !dual.HasValue) return true;
        if (dual.HasValue) screenTags[path]=dual.Value;
        else screenTags.Remove(path);
        string tmp=screenFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllLines(tmp,screenTags.Select(kv => (kv.Value ? "2\t" : "1\t")+kv.Key));
            if (File.Exists(screenFile)) File.Replace(tmp,screenFile,null);
            else File.Move(tmp,screenFile);
            return true;
        }
        catch (Exception ex)
        {
            if (known) screenTags[path]=previous;
            else screenTags.Remove(path);
            status.Text=L.T("No se pudo guardar la etiqueta: ")+ex.Message;
            return false;
        }
        finally { DiscardTemp(tmp); }
    }

    bool IsDual(string path, Size pixels)
    {
        bool dual;
        if (screenTags.TryGetValue(path,out dual)) return dual;
        if (pixels.IsEmpty) return false;
        // Compatibilidad con 2.1.0, que guardaba resolución y modelo pero no el modo.
        string name=Path.GetFileNameWithoutExtension(path);
        return pixels.Width >= 2.4 * pixels.Height ||
            name.EndsWith(" - Extendido",StringComparison.OrdinalIgnoreCase) ||
            (pixels.Width >= 7680 && name.IndexOf(" (IA ",StringComparison.OrdinalIgnoreCase)>=0 && name.EndsWith(")"));
    }

    void ConfigureTag(LibraryItem item, string path)
    {
        var menu = new ContextMenuStrip { Renderer=new MenuRenderer(), Font=Font };
        var single = new ToolStripMenuItem(L.T("1 pantalla"));
        var dual = new ToolStripMenuItem(L.T("2 pantallas"));
        single.Click += delegate { if (SaveScreen(path,false)) FilterLibrary(); };
        dual.Click += delegate { if (SaveScreen(path,true)) FilterLibrary(); };
        if(Versions.Model(path)!="") {
            menu.Items.Add(L.T("Comparar con original…"),null,delegate { CompareAgain(this,path); });
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Items.Add(single); menu.Items.Add(dual);
        menu.Opening += delegate { dual.Checked=item.Dual; single.Checked=!item.Dual; };
        item.ContextMenuStrip=menu;
        item.Disposed += delegate { menu.Dispose(); };
    }

    Control BuildLibrary()
    {
        try { versions=new Versions(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"versiones.tsv")); }
        catch(Exception ex) { status.Text=L.T("No se pudieron cargar las versiones: ")+ex.Message; }
        try { ReadScreens(); } catch (Exception ex) { status.Text=L.T("No se pudieron leer las etiquetas: ")+ex.Message; }
        try { if (File.Exists(favoriteFile)) favorites.UnionWith(File.ReadAllLines(favoriteFile)); }
        catch (Exception ex) { status.Text = L.T("No se pudieron leer los favoritos: ") + ex.Message; }
        var root = libraryRoot = new Panel { Dock = DockStyle.Bottom, Height = S(166), BackColor = Side, Tag = "side" };
        root.Paint += delegate(object sender, PaintEventArgs e) {
            using (var p = new Pen(Theme.Cur.Border)) e.Graphics.DrawLine(p, 0, 0, root.Width, 0);
        };
        var title = new Label { Text = L.T("Biblioteca de imágenes"), Font = new Font("Segoe UI Semibold", 11f),
            TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(S(20), S(9), S(190), S(32)) };
        root.Controls.Add(title);
        int x = 212;
        string[] names = { L.T("Todas"), L.T("1 pantalla"), L.T("2 pantallas"), L.T("Favoritos") };
        int[] widths = { 64, 86, 92, 84 };
        string[] tips = { L.T("Ver toda la biblioteca"), L.T("Imágenes individuales. Clic derecho para cambiar la etiqueta."),
            L.T("Imágenes preparadas para Extendido y panorámicas. Clic derecho para cambiar la etiqueta."), L.T("Pulsa el corazón o la tecla F para marcar una imagen") };
        for (int i = 0; i < names.Length; i++)
        {
            int filter = i;
            var tab = new LibraryButton { Text = names[i], Bounds = new Rectangle(S(x), S(10), S(widths[i]), S(30)) };
            tab.Click += delegate { libraryFilter = filter; thumbs.AutoScrollPosition = Point.Empty; FilterLibrary(); };
            savedTip.SetToolTip(tab, tips[i]);
            libraryTabs.Add(tab); root.Controls.Add(tab);
            x += widths[i] + 3;
        }
        var gallery=new LibraryButton { Text=L.T("Galería"), Active=true, Bounds=new Rectangle(S(565),S(10),S(86),S(30)) };
        gallery.Click+=delegate { OpenGallery(); };
        savedTip.SetToolTip(gallery,L.T("Explorar versiones y comparar mejoras"));
        root.Controls.Add(gallery);
        var upload = new LibraryButton { IsUpload = true, Text = L.T("Subir imagen…"), Bounds = new Rectangle(S(18), S(49), S(148), S(102)) };
        upload.Click += delegate { Upload(); };
        root.Controls.Add(upload);
        var left = new LibraryButton { Arrow = -1, AccessibleName = L.T("Imágenes anteriores") };
        var right = new LibraryButton { Arrow = 1, AccessibleName = L.T("Imágenes siguientes") };
        left.Click += delegate { MoveLibrary(-1); };
        right.Click += delegate { MoveLibrary(1); };
        root.Controls.Add(left); root.Controls.Add(right);
        // El contenedor recorta la barra nativa. Las flechas y la rueda desplazan la misma fila.
        var clip = new Panel();
        thumbs.WrapContents = false; thumbs.AutoScroll = true; thumbs.Padding = Padding.Empty;
        thumbs.MouseEnter += delegate { if (!thumbs.ContainsFocus) thumbs.Focus(); };
        clip.Controls.Add(thumbs); root.Controls.Add(clip);
        Action resize = delegate {
            left.Bounds = new Rectangle(root.Width - S(88), S(10), S(32), S(30));
            right.Bounds = new Rectangle(root.Width - S(52), S(10), S(32), S(30));
            clip.Bounds = new Rectangle(S(176), S(49), Math.Max(1, root.Width - S(194)), S(104));
            thumbs.Size = new Size(clip.Width, clip.Height + SystemInformation.HorizontalScrollBarHeight);
        };
        root.Resize += delegate { resize(); };
        resize();
        return root;
    }

    void MoveLibrary(int direction)
    {
        thumbs.AutoScrollPosition = new Point(Math.Max(0, -thumbs.AutoScrollPosition.X + direction * S(178)), 0);
    }

    void SetFavorite(LibraryItem item, bool value)
    {
        string path = (string)item.Tag;
        if (value == favorites.Contains(path)) return;
        if (value) favorites.Add(path); else favorites.Remove(path);
        string temp = favoriteFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(temp, favorites);
            if (File.Exists(favoriteFile)) File.Replace(temp, favoriteFile, null);
            else File.Move(temp, favoriteFile);
        }
        catch (Exception ex)
        {
            if (value) favorites.Remove(path); else favorites.Add(path);
            status.Text = L.T("No se pudieron guardar los favoritos: ") + ex.Message;
            return;
        }
        finally { try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        item.Favorite = value;
        item.Invalidate();
        if (libraryFilter == 3) FilterLibrary();
    }

    void FilterLibrary()
    {
        thumbs.SuspendLayout();
        for (int i = 0; i < libraryTabs.Count; i++)
        {
            libraryTabs[i].Active = libraryFilter == i;
            libraryTabs[i].Invalidate();
        }
        int count = 0;
        foreach (var item in thumbs.Controls.OfType<LibraryItem>())
        {
            string path=(string)item.Tag;
            item.Dual=IsDual(path,item.Pixels);
            bool show = libraryFilter == 0 || (libraryFilter == 3 ? item.Favorite :
                (!item.Pixels.IsEmpty || screenTags.ContainsKey(path)) && item.Dual == (libraryFilter == 2));
            item.Visible = show;
            if (show) count++;
        }
        libraryEmpty.Text = libraryFilter == 3 ? L.T("Marca una imagen con el corazón para guardarla aquí.") :
            libraryFilter == 2 ? L.T("Mejora en Extendido o usa clic derecho en una foto de Todas.") :
            libraryFilter == 0 ? L.T("Sube una imagen para empezar.") : L.T("No hay imágenes en esta categoría.");
        libraryEmpty.ForeColor = Muted;
        libraryEmpty.Visible = count == 0;
        thumbs.ResumeLayout(true);
        RefreshLibrary();
    }

    void RefreshLibrary()
    {
        if (libraryRoot == null) return;
        string selected = Target();
        foreach (var item in thumbs.Controls.OfType<LibraryItem>())
        {
            string path = (string)item.Tag;
            item.Selected = string.Equals(path, selected, StringComparison.OrdinalIgnoreCase);
            string assignment = "";
            if (span && string.Equals(path, spanPath, StringComparison.OrdinalIgnoreCase)) assignment = L.T("Extendido");
            else if (!span && perPath != null)
            {
                var indices = Enumerable.Range(0, perPath.Length).Where(i => string.Equals(path, perPath[i], StringComparison.OrdinalIgnoreCase)).ToArray();
                if (indices.Length > 0) assignment = string.Join(" + ", indices.Select(i => mons[i].Name.Split('·')[0].Trim()));
            }
            if (item.Assignment != assignment) { item.Assignment = assignment; item.Invalidate(); }
            if (item.Selected && item.Visible && selected != librarySelection) thumbs.ScrollControlIntoView(item);
        }
        librarySelection = selected;
    }
}

class LibraryItem : Thumb
{
    bool dual;
    public bool Dual { get { return dual; } set { if (dual!=value) { dual=value; Invalidate(); } } }
    public string Stamp;
    public bool Favorite;
    public Size Pixels { get; set; }
    public string Assignment = "";
    public Action ToggleFavorite;
    bool downHeart, overHeart;
    Rectangle Heart { get { return new Rectangle(UI.S(6), UI.S(6), UI.S(24), UI.S(24)); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        downHeart = e.Button == MouseButtons.Left && Heart.Contains(e.Location);
        base.OnMouseDown(e);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool h = Heart.Contains(e.Location);
        if (overHeart == h) return;
        overHeart = h;
        Tip.SetToolTip(this, h ? L.T("Alternar favorito (F)") : e.X >= Width - UI.S(26) && e.Y <= UI.S(26) ? TipX : TipFile);
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        downHeart = overHeart = false;
        Tip.SetToolTip(this, TipFile);
        base.OnMouseLeave(e);
    }
    protected override void OnClick(EventArgs e)
    {
        if (downHeart) { downHeart = false; ToggleFavorite(); return; }
        base.OnClick(e);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F && e.Modifiers == Keys.None) { ToggleFavorite(); e.SuppressKeyPress = true; return; }
        base.OnKeyDown(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var r = new Rectangle(UI.S(3), UI.S(3), Width - UI.S(6) - 1, Height - UI.S(6) - 1);
        using (var p = UI.RR(r, UI.S(8)))
        using (var shade = new LinearGradientBrush(new Rectangle(0, Height - UI.S(62), Width, UI.S(64)),
            Color.Transparent, Color.FromArgb(238, 4, 7, 13), 90f))
        {
            var state = g.Save();
            g.SetClip(p);
            g.FillRectangle(shade, 0, Height - UI.S(62), Width, UI.S(62));
            g.Restore(state);
        }
        var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        string detail = Pixels.IsEmpty ? "" : Pixels.Width + " × " + Pixels.Height;
        string name=Path.GetFileNameWithoutExtension(Text);
        int model=name.LastIndexOf(" (IA ",StringComparison.Ordinal);
        if(model>=0) name=name.Substring(model+5).Split(' ')[0];
        else if(name.StartsWith("Gemini_Generated_Image_")) name=L.T("Original");
        if(Assignment.Length>0) name=Assignment;
        using (var title = new Font("Segoe UI Semibold", 9.5f))
        using (var small = new Font("Segoe UI", 8f))
        {
            TextRenderer.DrawText(g, name, title, new Rectangle(UI.S(8), Height - UI.S(45), Width - UI.S(16), UI.S(20)), Color.White, flags);
            TextRenderer.DrawText(g, detail, small, new Rectangle(UI.S(8), Height - UI.S(25), Width - UI.S(16), UI.S(17)), Color.Gainsboro, flags);
        }
        if (Dual)
        {
            var badge = new Rectangle(UI.S(38),UI.S(7),Width-UI.S(76),UI.S(21));
            using(var shape=UI.RR(badge,UI.S(6)))
            using(var ink=new SolidBrush(Theme.Cur.Lit ? Color.FromArgb(234,Theme.Cur.Bg) : Color.FromArgb(226,16,57,82)))
            using(var font=new Font("Segoe UI Semibold",8.5f))
            {
                g.FillPath(ink,shape);
                TextRenderer.DrawText(g,L.T("2 pantallas"),font,badge,Theme.Cur.Lit ? Theme.Cur.Highlight : Color.FromArgb(162,234,255),
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
        using (var bg = new SolidBrush(Color.FromArgb(210, 19, 23, 33))) g.FillEllipse(bg, Heart);
        using (var font = new Font("Segoe UI Symbol", 11f))
            TextRenderer.DrawText(g, Favorite ? "♥" : "♡", font, Heart, Favorite || overHeart ? (Theme.Cur.Lit ? Theme.Cur.Highlight : Color.FromArgb(255, 98, 128)) : Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}

class LibraryButton : Button
{
    public int Arrow;
    public bool IsUpload, Active;
    bool hover;
    public LibraryButton()
    {
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand; DoubleBuffered = true;
        Font = new Font("Segoe UI Semibold", 9f);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var t = Theme.Cur; var g = e.Graphics;
        g.Clear(t.Side); g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(UI.S(2), UI.S(2), Width - UI.S(4) - 1, Height - UI.S(4) - 1);
        bool focus = Focused && ShowFocusCues;
        var accent = t.Dark ? t.Highlight : t.A1;
        var color = IsUpload || Active ? accent : hover ? t.Fore : t.Muted;
        using (var p = UI.RR(r, UI.S(IsUpload ? 11 : 8)))
        using (var b = new SolidBrush(Active || IsUpload ? UI.Mix(t.Side, t.A1, hover ? .22f : .12f) : hover ? t.SurfaceHi : Arrow != 0 ? t.Surface : t.Side))
        {
            g.FillPath(b, p);
            if (IsUpload || focus || Arrow != 0)
                using (var pen = new Pen(IsUpload || focus ? accent : t.Border, IsUpload ? UI.S(1.5f) : 1)) { if(IsUpload && t.Lit) pen.DashStyle=DashStyle.Dash; g.DrawPath(pen, p); }
        }
        if (Arrow != 0)
        {
            int x = Width / 2, y = Height / 2, dx = Arrow * UI.S(2);
            using (var pen = new Pen(color, UI.S(1.8f))) g.DrawLines(pen, new[] { new Point(x - dx, y - UI.S(4)), new Point(x + dx, y), new Point(x - dx, y + UI.S(4)) });
            return;
        }
        if (IsUpload)
        {
            UI.Icon(g, UI.Ico.Plus, new RectangleF(Width / 2 - UI.S(13), UI.S(22), UI.S(26), UI.S(26)), color, null);
            r.Y = UI.S(51); r.Height = UI.S(27);
        }
        TextRenderer.DrawText(g, Text, Font, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

