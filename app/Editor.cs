using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// Valores enteros para que guardar, deshacer y restaurar sean exactos.
struct PhotoEdit
{
    public int Fit, Horizontal, Vertical, ExtraZoom, Brightness, Contrast, Saturation, Warmth;
    public float Zoom { get { return 1+ExtraZoom/100f; } }
    public float X { get { return Horizontal/200f; } }
    public float Y { get { return .5f+Vertical/100f; } }

    public override string ToString()
    {
        return String.Join(",",new[]{Fit,Horizontal,Vertical,ExtraZoom,Brightness,Contrast,Saturation,Warmth});
    }
    public static PhotoEdit Parse(string s)
    {
        var a=s.Split(',').Select(Int32.Parse).ToArray();
        if(a.Length!=8 || a[0]<0 || a[0]>2 || Math.Abs(a[1])>Math.Max(50,a[3]) || Math.Abs(a[2])>50 ||
           a[3]<0 || a[3]>300 || a.Skip(4).Any(n=>n< -100||n>100)) throw new FormatException();
        return new PhotoEdit {Fit=a[0],Horizontal=a[1],Vertical=a[2],ExtraZoom=a[3],
            Brightness=a[4],Contrast=a[5],Saturation=a[6],Warmth=a[7]};
    }
}

partial class MainForm
{
    readonly Dictionary<string,PhotoEdit> edits=new Dictionary<string,PhotoEdit>(StringComparer.OrdinalIgnoreCase);
    readonly string editFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ediciones.tsv");
    readonly Timer editTimer=new Timer { Interval=500 };
    readonly List<PhotoEdit> undo=new List<PhotoEdit>(),redo=new List<PhotoEdit>();
    readonly Slider[] adjustments=new Slider[5];
    readonly Fancy undoButton=new Fancy { Text=L.T("Deshacer") },redoButton=new Fancy { Text=L.T("Rehacer") };
    readonly LibraryButton editButton=new LibraryButton {Text=L.T("Editar"),Active=true};
    string editKey;
    bool syncing,dirty,dragPhoto,editing;
    Point dragStart;
    PhotoEdit dragInitial;
    float dragWidth,dragOverflow;
    string lastAction;
    DateTime lastChange;

    string KeyFor(string path,int monitor)
    {
        return path==null?null:(monitor<0?"extendido":mons[monitor].Id)+"|"+path;
    }
    PhotoEdit EditFor(string key)
    {
        PhotoEdit value;
        return key!=null && edits.TryGetValue(key,out value)?value:new PhotoEdit();
    }
    PhotoEdit CurrentEdit { get { return EditFor(editKey); } }

    void FlushEdits()
    {
        editTimer.Stop();
        if(!dirty) return;
        var tmp=editFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllLines(tmp,edits.Select(p=>p.Value+"\t"+p.Key));
            if(File.Exists(editFile)) File.Replace(tmp,editFile,null);
            else File.Move(tmp,editFile);
            dirty=false;
        } catch(Exception ex) { status.Text=L.T("No se guardaron los ajustes: ")+ex.Message; }
        finally { DiscardTemp(tmp); }
    }

    void SyncPhoto()
    {
        string next=KeyFor(Target(),span?-1:sel);
        if(!String.Equals(next,editKey,StringComparison.OrdinalIgnoreCase))
        {
            dragPhoto=false;
            editKey=next; undo.Clear(); redo.Clear(); lastAction=null;
            SyncControls();
        }
        undoButton.Enabled=undo.Count>0; redoButton.Enabled=redo.Count>0;
        editButton.Enabled=editing || next!=null;
        cFit.Enabled=tV.Enabled=tH.Enabled=next!=null;
        foreach(var slider in adjustments) slider.Enabled=next!=null;
    }
    void SyncControls()
    {
        var a=CurrentEdit;
        syncing=true;
        try {
            fit=a.Fit; v=a.Y; hs=a.X;
            cFit.SelectedIndex=fit;tV.Value=a.Vertical+50;
            tH.Maximum=Math.Max(50,a.ExtraZoom);tH.Minimum=-tH.Maximum;tH.Value=a.Horizontal;
            int[] values={a.ExtraZoom+100,a.Brightness,a.Contrast,a.Saturation,a.Warmth};
            for(int i=0;i<5;i++) adjustments[i].Value=values[i];
        } finally { syncing=false; }
    }
    void ChangePhoto(string action)
    {
        if(syncing || editKey==null) return;
        var a=CurrentEdit;
        a.Fit=cFit.SelectedIndex;a.Vertical=tV.Value-50;a.Horizontal=tH.Value;
        a.ExtraZoom=adjustments[0].Value-100;
        int limit=Math.Max(50,a.ExtraZoom);
        a.Horizontal=Math.Max(-limit,Math.Min(limit,a.Horizontal));
        a.Brightness=adjustments[1].Value;
        a.Contrast=adjustments[2].Value;a.Saturation=adjustments[3].Value;a.Warmth=adjustments[4].Value;
        SetEdit(a,action);
    }
    void SetEdit(PhotoEdit a,string action)
    {
        if(editKey==null || a.Equals(CurrentEdit)) return;
        if(action!=null) {
            if(lastAction!=action || (action!="drag" && (DateTime.UtcNow-lastChange).TotalMilliseconds>450))
            {
                if(undo.Count>=80) undo.RemoveAt(0);
                undo.Add(CurrentEdit);
            }
            redo.Clear();
        }
        lastChange=DateTime.UtcNow;lastAction=action;
        if(a.Equals(new PhotoEdit())) edits.Remove(editKey); else edits[editKey]=a;
        dirty=true;editTimer.Stop();editTimer.Start();
        status.Text=""; SyncControls(); Rebuild();
    }
    void History(bool back)
    {
        var from=back?undo:redo;
        if(from.Count==0) return;
        (back?redo:undo).Add(CurrentEdit);
        var a=from[from.Count-1];from.RemoveAt(from.Count-1);
        SetEdit(a,null);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys)
    {
        if(editKey!=null && (keys==(Keys.Control|Keys.Z)||keys==(Keys.Control|Keys.Y))) {
            History(keys==(Keys.Control|Keys.Z));return true;
        }
        return base.ProcessCmdKey(ref msg,keys);
    }
    void SetupEditor(Panel side,FlowLayoutPanel stack,int width)
    {
        try {
            if(File.Exists(editFile)) foreach(string line in File.ReadAllLines(editFile)) {
                int tab=line.IndexOf('\t');
                if(tab>0) try { edits[line.Substring(tab+1)]=PhotoEdit.Parse(line.Substring(0,tab)); }
                catch(FormatException) {} catch(OverflowException) {}
            }
        } catch(Exception ex) { status.Text=L.T("No se leyeron los ajustes: ")+ex.Message; }
        editTimer.Tick+=delegate { FlushEdits(); };
        FormClosing+=delegate { FlushEdits(); };
        Disposed+=delegate { editTimer.Dispose(); };
        var heading=(Label)stack.Controls[0];
        var head=new Panel { Width=width,Height=S(38),Margin=Padding.Empty };
        heading.Location=new Point(0,S(5));
        editButton.Bounds=new Rectangle(width-S(82),0,S(82),S(30));
        head.Controls.AddRange(new Control[]{heading,editButton});
        var regular=stack.Controls.Cast<Control>().Where(c=>c!=status && c!=bApply).ToArray();
        stack.Controls.Add(head); stack.Controls.SetChildIndex(head,0);
        var tools=new FlowLayoutPanel { Width=width,Height=S(423),FlowDirection=FlowDirection.TopDown,
            WrapContents=false,Margin=Padding.Empty,Visible=false };
        var tip=UI.Muted(L.T("Arrastra la foto en el monitor. Usa la rueda para acercar o alejar."));
        tip.AutoSize=false; tip.Size=new Size(width,S(49));tip.Margin=Padding.Empty;
        tools.Controls.Add(tip);
        string[] names={L.T("Zoom"),L.T("Brillo"),L.T("Contraste"),L.T("Saturación"),L.T("Temperatura")};
        for(int i=0;i<5;i++)
        {
            int k=i;
            var value=UI.Muted(i==0?"100 %":"0");
            value.AutoSize=false;value.Size=new Size(S(70),S(20));value.TextAlign=ContentAlignment.MiddleRight;
            var slider=adjustments[i]=new Slider { Minimum=i==0?100:-100,Maximum=i==0?400:100,
                Value=i==0?100:0,Width=width,Height=S(28),Margin=new Padding(0,0,0,S(2)),AccessibleName=names[i] };
            slider.ValueChanged+=delegate {value.Text=slider.Value+(k==0?" %":"");ChangePhoto(names[k]);};
            tools.Controls.Add(Row(width,names[i],value,null));tools.Controls.Add(slider);
        }
        var row=new Panel {Width=width,Height=S(40),Margin=Padding.Empty};
        undoButton.Bounds=new Rectangle(0,0,width/2,S(39));
        redoButton.Bounds=new Rectangle(width/2,0,width/2,S(39));
        undoButton.Click+=delegate {History(true);};redoButton.Click+=delegate {History(false);};
        row.Controls.AddRange(new Control[]{undoButton,redoButton});tools.Controls.Add(row);
        var reset=new Fancy {Text=L.T("Restablecer foto"),Width=width,Height=S(39),Margin=Padding.Empty};
        reset.Click+=delegate { SetEdit(new PhotoEdit(),"reset"); };
        tools.Controls.Add(reset);
        stack.Controls.Add(tools);stack.Controls.SetChildIndex(tools,1);
        editButton.Click+=delegate {
            editing=!editing;editButton.Text=editing?L.T("Listo"):L.T("Editar");
            heading.Text=editing?L.T("EDICIÓN"):L.T("CONFIGURACIÓN");
            stack.SuspendLayout();
            foreach(var c in regular) c.Visible=!editing;
            tools.Visible=editing;stack.ResumeLayout(true);
            if(!editing) FlushEdits();
            StudioLayout(side,stack,libraryRoot);
            SyncPhoto();
        };
        preview.MouseDown+=BeginDrag;
        preview.MouseMove+=MovePhoto;
        preview.MouseCaptureChanged+=delegate { if(!preview.Capture) dragPhoto=false; };
        preview.MouseUp+=delegate {dragPhoto=false;preview.Capture=false;};
        preview.MouseWheel+=ZoomPhoto;
    }

    int HitPhoto(Point point)
    {
        for(int i=0;i<mons.Count;i++) if(Scaled(mons[i].L).Contains(point)) return i;
        return -1;
    }
    void ZoomPhoto(object sender,MouseEventArgs e)
    {
        int i=HitPhoto(e.Location);
        if(i<0 || e.Delta==0) return;
        if(!span && sel!=i) {sel=i;Rebuild();}
        if(editKey==null) return;
        adjustments[0].Value+=10*Math.Sign(e.Delta);

    }
    void BeginDrag(object sender,MouseEventArgs e)
    {
        int i=HitPhoto(e.Location);
        if(i<0 || e.Button!=MouseButtons.Left || editKey==null) return;
        var size=Core.SizeOf(Target());
        if(size.IsEmpty) return;
        var rect=span?box:mons[i].L;
        dragWidth=rect.Width*sc;
        float height=rect.Height*sc;
        dragStart=e.Location;dragInitial=CurrentEdit;
        float scale=Core.PhotoScale(size,dragWidth,height,fit,sc/(span?1:mons[i].Scale),hs,dragInitial.Zoom);
        dragOverflow=Math.Max(0,size.Height*scale-height);
        dragPhoto=true;lastAction=null;preview.Capture=true;
    }
    void MovePhoto(object sender,MouseEventArgs e)
    {
        preview.Cursor=dragPhoto?Cursors.SizeAll:HitPhoto(e.Location)>=0?Cursors.Hand:Cursors.Default;
        if(!dragPhoto || dragWidth<=0) return;
        var a=dragInitial;
        a.Horizontal=Math.Max(tH.Minimum,Math.Min(tH.Maximum,a.Horizontal+(int)Math.Round(200*(e.X-dragStart.X)/dragWidth)));
        if(dragOverflow>1) a.Vertical=Math.Max(-50,Math.Min(50,a.Vertical-(int)Math.Round(100*(e.Y-dragStart.Y)/dragOverflow)));
        SetEdit(a,"drag");
    }
}

