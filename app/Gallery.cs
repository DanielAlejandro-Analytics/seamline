using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

sealed class Versions
{
    readonly string file;
    readonly Dictionary<string,string[]> links=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    static readonly Regex suffix=new Regex(@" \(IA ([^()]+?) \d+x\d+(?: \d+)?\)\.png$",RegexOptions.IgnoreCase|RegexOptions.RightToLeft);

    public Versions(string path)
    {
        file=path;
        if(File.Exists(file))
            foreach(string line in File.ReadAllLines(file))
            {
                var parts=line.Split('\t');
                if(parts.Length==4) links[parts[0]]=parts;
            }
    }
    public static string Stamp(string path)
    {
        try {
            var f=new FileInfo(path);
            return f.Length+"-"+f.LastWriteTimeUtc.Ticks;
        } catch(Exception) { return null; }
    }
    public void Record(string output,string input,string stamp)
    {
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        var entry=new[]{output,input,stamp,Stamp(output)};
        try {
            File.WriteAllLines(tmp,links.Values.Where(v=>!String.Equals(v[0],output,StringComparison.OrdinalIgnoreCase))
                .Concat(new[]{entry}).Select(v=>String.Join("\t",v)));
            if(File.Exists(file)) File.Replace(tmp,file,null);
            else File.Move(tmp,file);
            links[output]=entry;
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    public static string Model(string path)
    {
        return suffix.Match(Path.GetFileName(path)).Groups[1].Value;
    }
    public string Source(string path,IEnumerable<string> files)
    {
        string[] entry;
        if(links.TryGetValue(path,out entry))
            return entry[2]!=null && entry[3]!=null && entry[2]==Stamp(entry[1]) && entry[3]==Stamp(path) ? entry[1] : null;
        // Versiones anteriores solo registraban el nombre base en el PNG.
        var name=Path.GetFileName(path);
        var m=suffix.Match(name);
        if(!m.Success) return null;
        var stem=name.Substring(0,m.Index);
        var candidates=files.Where(f=>String.Equals(Path.GetFileNameWithoutExtension(f),stem,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return candidates.Length==1 && File.Exists(candidates[0]) && File.Exists(path) ? candidates[0] : null;
    }
}

partial class MainForm
{
    Versions versions;
    string[] LibraryPaths() { return thumbs.Controls.OfType<LibraryItem>().Select(i=>(string)i.Tag).ToArray(); }

    void CompareAgain(Form owner,string path)
    {
        try {
            var input=versions==null ? null : versions.Source(path,LibraryPaths());
            if(input==null) {
                MessageBox.Show(owner,L.T("El archivo cambió, falta el original o hay varios candidatos con el mismo nombre."),L.T("Comparar mejora"));
                return;
            }
            owner.UseWaitCursor=true;
            using(var a=Core.Load(input))
            using(var b=Core.Load(path))
            using(var compare=new Comparison(a,b,Versions.Model(path),Screen.FromControl(owner).WorkingArea))
            {
                owner.UseWaitCursor=false;
                compare.ShowDialog(owner);
            }
        } catch(Exception ex) { MessageBox.Show(owner,ex.Message,L.T("No se pudo comparar")); }
        finally { owner.UseWaitCursor=false; }
    }

    void OpenGallery()
    {
        if(enhancing) { status.Text=L.T("Espera a que termine la mejora para abrir la galería."); return; }
        using(var gallery=new Gallery(thumbs.Controls.OfType<LibraryItem>().ToArray(),versions,Target(),libraryFilter,Screen.FromControl(this).WorkingArea,CompareAgain))
            if(gallery.ShowDialog(this)==DialogResult.OK && gallery.SelectedPath!=null) Assign(gallery.SelectedPath);
    }
}

sealed class Gallery : Form
{
    readonly FlowLayoutPanel grid=new FlowLayoutPanel { Dock=DockStyle.Fill,AutoScroll=true };
    readonly TextBox search=new TextBox { BorderStyle=BorderStyle.FixedSingle,AccessibleName=L.T("Buscar por nombre, modelo, formato o resolución") };
    readonly Picker filter=new Picker { AccessibleName=L.T("Filtrar imágenes") };
    readonly Panel details=new Panel { Dock=DockStyle.Right,Width=UI.S(400) };
    readonly PictureBox previewPhoto=new PictureBox { SizeMode=PictureBoxSizeMode.Zoom };
    readonly Label meta=UI.Muted("");
    readonly Label caption=new Label { AutoEllipsis=true,UseMnemonic=false,Font=new Font("Segoe UI Semibold",11) };
    readonly Label info=UI.Muted("");
    readonly Fancy compare=new Fancy { Text=L.T("Comparar") };
    readonly Fancy choose=new Fancy { Text=L.T("Usar en el estudio"),Kind=Fancy.Kinds.Primary };
    readonly LibraryItem[] items;
    readonly Dictionary<string,string> parents=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly ToolTip tips=new ToolTip();
    int ready;
    public string SelectedPath { get; private set; }
    static int S(int v) { return UI.S(v); }

    public Gallery(LibraryItem[] photos,Versions versions,string current,int category,Rectangle area,Action<Form,string> showComparison)
    {
        items=photos;
        var paths=items.Select(i=>(string)i.Tag).ToArray();
        if(versions!=null)
            foreach(string p in paths) parents[p]=versions.Source(p,paths);
        SelectedPath=current;
        Text=L.T("Duo fondos  ·  Biblioteca");
        StartPosition=FormStartPosition.CenterParent;
        ShowInTaskbar=false;
        Font=new Font("Segoe UI",10);
        MinimumSize=new Size(S(880),S(520));
        ClientSize=new Size(Math.Min(S(1210),area.Width-S(64)),Math.Min(S(780),area.Height-S(90)));
        var top=new Panel { Dock=DockStyle.Top,Height=S(82) };
        var bottom=new Panel { Dock=DockStyle.Bottom,Height=S(72) };
        var title=new Label { Text=L.T("Galería"),AutoSize=true,Location=new Point(S(22),S(22)),Font=new Font("Segoe UI Semibold",17),Tag="heading" };
        var label=UI.Muted(L.T("Buscar"));
        label.Location=new Point(S(183),S(31));
        search.BackColor=filter.BackColor=Theme.Cur.Surface;
        search.ForeColor=filter.ForeColor=Theme.Cur.Fore;
        tips.SetToolTip(search,search.AccessibleName);
        filter.Items.AddRange(new[]{L.T("Todas"),L.T("1 pantalla"),L.T("2 pantallas"),L.T("Favoritos"),L.T("Mejoras con IA"),L.T("Con comparación")});
        filter.SelectedIndex=category;
        top.Controls.AddRange(new Control[]{title,label,search,filter});
        var close=new Fancy { Text=L.T("Cerrar"),DialogResult=DialogResult.Cancel };
        CancelButton=close;
        info.AutoSize=false; info.AutoEllipsis=true; info.TextAlign=ContentAlignment.MiddleLeft;info.UseMnemonic=false;
        bottom.Controls.AddRange(new Control[]{info,compare,choose,close});
        grid.SizeChanged+=delegate {
            foreach(var h in grid.Controls.OfType<Label>()) if(!h.AutoSize) h.Width=Math.Max(1,grid.Width-S(77));
        };
        grid.BackColor=Theme.Cur.Bg;
        grid.Padding=new Padding(S(18),S(8),0,S(14));
        var heading=new Label { Text=L.T("Selección"),Tag="heading",AutoSize=true,Location=new Point(S(20),S(20)),Font=new Font("Segoe UI Semibold",13) };
        previewPhoto.Bounds=new Rectangle(S(20),S(65),S(360),S(203));
        previewPhoto.BackColor=Theme.Cur.Bg;
        caption.Bounds=new Rectangle(S(20),S(288),S(360),S(84));
        meta.Location=new Point(S(20),S(381));
        details.Controls.AddRange(new Control[]{heading,previewPhoto,caption,meta});
        Controls.AddRange(new Control[]{grid,details,top,bottom});
        Action layout=delegate {
            int w=ClientSize.Width;
            details.Visible=w>=S(1170) && ClientSize.Height>=S(680);
            search.Bounds=new Rectangle(S(241),S(28),w-S(475),S(30));
            filter.Bounds=new Rectangle(w-S(216),S(21),S(192),S(40));
            info.Bounds=new Rectangle(S(23),S(10),w-S(463),S(52));
            compare.Bounds=new Rectangle(w-S(425),S(12),S(127),S(48));
            choose.Bounds=new Rectangle(w-S(295),S(12),S(168),S(48));
            close.Bounds=new Rectangle(w-S(124),S(12),S(106),S(48));
        };
        Resize+=delegate { layout(); };
        layout();
        UI.Style(this);
        search.TextChanged+=delegate { Populate(); };
        filter.SelectedIndexChanged+=delegate { Populate(); };
        compare.Click+=delegate { showComparison(this,SelectedPath); };
        choose.Click+=delegate { DialogResult=DialogResult.OK; };
        var timer=new Timer { Interval=350 };
        timer.Tick+=delegate { if(ready!=ReadyCount()) Populate(); if(items.All(i=>i.IsDisposed || i.BackgroundImage!=null)) timer.Stop(); };
        Disposed+=delegate { timer.Dispose(); tips.Dispose(); if(previewPhoto.Image!=null) previewPhoto.Image.Dispose(); };
        Shown+=delegate { Populate(); timer.Start(); search.Focus(); };
    }

    int ReadyCount() { return items.Count(i=>!i.IsDisposed && i.BackgroundImage!=null); }
    string ParentOf(string p) { string result; return parents.TryGetValue(p,out result)?result:null; }
    string RootOf(string path)
    {
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while(seen.Add(path) && ParentOf(path)!=null) path=ParentOf(path);
        return path;
    }
    bool Matches(LibraryItem i)
    {
        if(i.IsDisposed || i.BackgroundImage==null) return false;
        string path=(string)i.Tag;
        switch(filter.SelectedIndex) {
            case 1: if(i.Dual) return false; break;
            case 2: if(!i.Dual) return false; break;
            case 3: if(!i.Favorite) return false; break;
            case 4: if(Versions.Model(path)=="") return false; break;
            case 5: if(ParentOf(path)==null) return false; break;
        }
        string text=i.Text+" "+i.Pixels.Width+"x"+i.Pixels.Height;
        return text.IndexOf(search.Text.Trim().Replace("×","x"),StringComparison.OrdinalIgnoreCase)>=0;
    }

    void Populate()
    {
        ready=ReadyCount();
        grid.SuspendLayout();
        foreach(Control c in grid.Controls.Cast<Control>().ToArray()) { tips.SetToolTip(c,null); c.Dispose(); }
        grid.AutoScrollPosition=Point.Empty;
        var visible=items.Where(Matches).ToArray();
        var groups=visible.GroupBy(i=>RootOf((string)i.Tag),StringComparer.OrdinalIgnoreCase).ToArray();
        var families=groups.Where(group=>group.Count()>1).Concat(groups.Where(group=>group.Count()==1)
            .SelectMany(group=>group).GroupBy(i=>""));
        foreach(var family in families)
        {
            string title=family.Key=="" ? (groups.Length==visible.Length?L.T("Imágenes"):L.T("Otras imágenes")) : Path.GetFileNameWithoutExtension(family.Key);
            var heading=new Label { Text=title+"   ·   "+family.Count(),AutoEllipsis=true,UseMnemonic=false,
                Width=grid.Width-S(77),Height=S(30),Margin=new Padding(S(6),S(14),0,0),ForeColor=Theme.Cur.TitleInk };
            grid.Controls.Add(heading);

            foreach(var photo in family.OrderBy(i=>ParentOf((string)i.Tag)!=null))
            {
                var tile=new Tile(photo);
                tile.Click+=delegate { SelectPhoto(photo); };
                tips.SetToolTip(tile,photo.Text);
                grid.Controls.Add(tile);

            }

        }
        if(visible.Length==0)
            grid.Controls.Add(UI.Muted(items.Any(i=>!i.IsDisposed && i.BackgroundImage==null)?L.T("Cargando imágenes…"):L.T("No hay imágenes que coincidan.")));
        grid.ResumeLayout(true);
        SelectPhoto(visible.FirstOrDefault(i=>String.Equals((string)i.Tag,SelectedPath,StringComparison.OrdinalIgnoreCase))??visible.FirstOrDefault());
        var selected=grid.Controls.OfType<Tile>().FirstOrDefault(t=>t.Active);
        if(selected!=null) grid.ScrollControlIntoView(selected);
    }

    void SelectPhoto(LibraryItem photo)
    {
        SelectedPath=photo==null?null:(string)photo.Tag;
        foreach(var tile in grid.Controls.OfType<Tile>()) {
            tile.Active=tile.Photo==photo;
            tile.Invalidate();
        }
        choose.Enabled=photo!=null;
        compare.Enabled=SelectedPath!=null && ParentOf(SelectedPath)!=null;
        info.Text=photo==null?"":photo.Text;
        tips.SetToolTip(info,SelectedPath??"");
        var previous=previewPhoto.Image;
        previewPhoto.Image=null;
        if(previous!=null) previous.Dispose();
        caption.Text=info.Text;
        meta.Text="";
        if(photo!=null)
        {
            try { previewPhoto.Image=Core.PreviewOf(SelectedPath); } catch(IOException) {}
            if(previewPhoto.Image==null) previewPhoto.Image=new Bitmap(photo.BackgroundImage);
            var model=Versions.Model(SelectedPath);
            meta.Text=photo.Pixels.Width+" × "+photo.Pixels.Height+" px   ·   "+Path.GetExtension(SelectedPath).TrimStart('.').ToUpperInvariant()
                +"   ·   "+(photo.Dual?L.T("2 pantallas"):L.T("1 pantalla"))+"\n\n"
                +(model==""?L.T("Original"):model+(compare.Enabled?"   ·   "+L.T("Comparación disponible"):"   ·   "+L.T("Sin original identificado")));
        }
    }

    sealed class Tile : Button
    {
        public readonly LibraryItem Photo;
        public bool Active;
        public Tile(LibraryItem photo)
        {
            Photo=photo;AccessibleName=photo.Text;DoubleBuffered=true;
            Size=new Size(S(218),S(182));Margin=new Padding(S(4));
            Cursor=Cursors.Hand;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t=Theme.Cur;
            var g=e.Graphics;
            g.Clear(t.Bg);g.SmoothingMode=SmoothingMode.AntiAlias;
            var box=new Rectangle(S(2),S(2),Width-S(5),Height-S(5));
            var accent=t.Dark?t.Highlight:t.A1;
            using(var shape=UI.RR(box,S(12)))
            using(var bg=new SolidBrush(Active?UI.Mix(t.Side,t.A1,.18f):t.Side))
            using(var pen=new Pen(Active?accent:Focused?t.Fore:t.Border,Active?S(3):1))
            {
                g.FillPath(bg,shape);
                var state=g.Save();g.SetClip(shape);
                if(!Photo.IsDisposed && Photo.BackgroundImage!=null)
                    g.DrawImage(Photo.BackgroundImage,new Rectangle(0,0,Width,S(120)));
                g.Restore(state);
                g.DrawPath(pen,shape);
            }
            string model=Versions.Model((string)Photo.Tag);
            var number=Regex.Match(Photo.Text,@" (\d+)\)\.png$",RegexOptions.IgnoreCase);
            if(model!="" && number.Success) model+="  ·  "+number.Groups[1].Value;
            var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g,(Photo.Favorite?"♥  ":"")+(model==""?L.T("Original"):model),Font,
                new Rectangle(S(10),S(124),Width-S(20),S(24)),Active?accent:t.Fore,flags);
            TextRenderer.DrawText(g,Photo.Pixels.Width+" × "+Photo.Pixels.Height+(Photo.Dual?"   ·   "+L.T("2 pantallas"):""),
                Font,new Rectangle(S(10),S(148),Width-S(18),S(24)),t.Muted,flags);
        }
    }
}

