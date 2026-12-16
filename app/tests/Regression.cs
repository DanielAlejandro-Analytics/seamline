using System.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;

class FakeWallpaper
{
    public string calls = "";
    public int positions;
    public bool failAfterWrite, disconnected;
    public string[] paths = { "", "" };
    public uint GetMonitorDevicePathCount() { return 2; }
    public string GetMonitorDevicePathAt(uint i) { return i.ToString(); }
    public RECT GetMonitorRECT(string id)
    {
        if(disconnected && id=="1")return new RECT();
        int x = int.Parse(id) * 320;
        return new RECT { Left=x, Right=x+320, Bottom=180 };
    }
    public void SetPosition(int p) { positions++; }
    public void SetWallpaper(string id, string path) { calls += id; paths[int.Parse(id)] = path; }
    public string GetWallpaper(string id)
    {
        if (failAfterWrite && calls.Length > 0) throw new COMException();
        return paths[int.Parse(id)];
    }
}

partial class MainForm
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("OK " + name);
    }

    void WaitForUI()
    {
        var end = DateTime.UtcNow.AddSeconds(45);
        while (enhancing && DateTime.UtcNow < end) { Application.DoEvents(); Thread.Sleep(5); }
        if (enhancing) throw new TimeoutException();
    }

    public void Test()
    {
        var handle = Handle;
        Check(L.DefaultCode("hi",true)=="es" && L.DefaultCode("de",false)=="en" &&
            L.DefaultCode("pt",false)=="pt","idioma de Windows y actualizaciones");
        using(var menu=LanguageMenu())
        {
            int i=Array.IndexOf(L.Codes,L.Current);
            Check(menu.Text==new[]{"Idioma","Language","Idioma","भाषा"}[i] &&
                menu.DropDownItems.Count==4 && ((ToolStripMenuItem)menu.DropDownItems[i]).Checked,
                "selector de idioma "+L.Current);
            Check(bSpan.Text==L.T("Extendido") && Theme.Find("oscuro").Name==L.T("Oscuro"),"botón y tema traducidos");
        }
        foreach(string lang in L.Codes)
        {
            L.Save(lang);
            Check(L.Read()==lang && L.Selected==lang,"persistencia "+lang);
        }
        File.WriteAllText("idioma.txt","???");
        File.WriteAllText("ajustes.txt","");
        Check(L.Read()=="es","idioma dañado al actualizar");
        File.Delete("ajustes.txt");
        L.Save(L.Current);
        string a = Path.GetFullPath("a.png"), b = Path.GetFullPath("b.png");
        using (var src = new Bitmap(40,36))
        {
            using (var g = Graphics.FromImage(src))
            {
                g.Clear(Color.Red); src.Save(a, ImageFormat.Png);
                g.Clear(Color.Blue); src.Save(b, ImageFormat.Png);
            }
            TestModels();
            if(cModel.Items.Count>0)
            {
                bool gpu = Upscaler.GpuCount() > 0;
                Console.WriteLine("GPU " + gpu);
                foreach (string name in cModel.Items)
                {
                string p=Path.Combine(Upscaler.Folder,name+".param");
                using (var u = new Upscaler(p,gpu))
                {
                    using (var r = u.Upscale(src,64,4,(i,n)=>{},()=>false))
                        Check(r.Size == new Size(160,144), Path.GetFileName(p));
                    bool stop = false;
                    using (var r = u.Upscale(src,64,4,(i,n)=>stop=true,()=>stop))
                        Check(stop && r == null, "cancelar al final");
                    stop = false;
                    using (var r = u.Upscale(src,16,4,(i,n)=>stop=true,()=>stop))
                        Check(stop && r == null, "cancelar entre bloques");
                }
                }
            }
            else Check(!Upscaler.Used,"editor sin cargar el motor de IA");
        }
        using (var baseline=ExportFrame(a))
        foreach (var t in Theme.All)
        {
            SetTheme(t);
            Check(Theme.Cur == t && Theme.Find(t.Id)==t && (litStudio!=null)==t.Lit, t.Id);
            Check(Array.IndexOf(File.ReadAllLines(cfg),"tema="+t.Id)>=0,"persistencia "+t.Id);
            using(var frame=ExportFrame(a))
                Check(frame.GetPixel(50,50)==baseline.GetPixel(50,50),"color exportado "+t.Id);
        }
        span=false; sel=0; perPath[0]=a; perPath[1]=b; Rebuild();
        using (var frame=ExportFrame(a)) Check(frame.Size==mons[0].R.Size, "exportar una pantalla");
        span=true; Rebuild();
        using (var frame=ExportFrame(a)) Check(frame.Width>mons[0].R.Width, "exportar lienzo extendido");
        span=false; Rebuild();
        adjustments[3].Value=-100;
        using(var frame=ExportFrame(a)) {
            var px=frame.GetPixel(100,80);
            Check(Math.Abs(px.R-px.B)<2 && px.R>40,"desaturar en exportacion");
        }
        adjustments[1].Value=30;
        using(var frame=ExportFrame(a)) Check(frame.GetPixel(100,80).R>85,"brillo en exportacion");
        adjustments[2].Value=50;
        using(var frame=ExportFrame(a)) Check(frame.GetPixel(100,80).R<85,"contraste en exportacion");
        adjustments[4].Value=50;
        using(var frame=ExportFrame(a)) Check(frame.GetPixel(100,80).R>frame.GetPixel(100,80).B+50,"temperatura en exportacion");
        adjustments[0].Value=180;
        tH.Value=60; tV.Value=12;
        Check(CurrentEdit.Horizontal==60 && CurrentEdit.Vertical==-38,"encuadre ampliado");
        History(true);Check(tV.Value==50 && tH.Value==60,"deshacer posicion");
        History(false);Check(tV.Value==12,"rehacer posicion");
        FlushEdits();
        Check(PhotoEdit.Parse(File.ReadAllText(editFile).Split('\t')[0]).Equals(CurrentEdit),"serializacion de ajustes");
        sel=1; perPath[1]=a;Rebuild();
        Check(CurrentEdit.Equals(new PhotoEdit()),"misma foto en otro monitor");
        span=true;spanPath=a;Rebuild();
        Check(CurrentEdit.Equals(new PhotoEdit()),"perfil extendido independiente");
        adjustments[3].Value=-100;
        using(var frame=ExportFrame(a)) Check(frame.GetPixel(130,80).B>40,"editar lienzo extendido");
        SetEdit(new PhotoEdit(),"reset");
        span=false;sel=0;perPath[1]=b; Rebuild();
        Check(CurrentEdit.ExtraZoom==80 && tV.Value==12,"restaurar perfil");
        SetEdit(new PhotoEdit(),"reset"); FlushEdits();
        Check(File.ReadAllText(editFile).Length==0 && hs==0 && v==.5f,"restablecer perfil");
        using(var frame=Core.Load(a)) Check(frame.GetPixel(10,10).B==0,"original intacto");
        using (var item=new LibraryItem { Tag=a })
        {
            SetFavorite(item,true);
            Check(item.Favorite && File.ReadAllText(favoriteFile).Contains(a),"guardar favorito");
            SetFavorite(item,false);
            Check(!item.Favorite && !File.ReadAllText(favoriteFile).Contains(a),"quitar favorito");
        }
        string legacyAI="Foto (IA remacri-4x 7680x4320).png";
        var wide=new Size(7680,4320);
        Check(IsDual(legacyAI,wide) && !IsDual(a,wide),"mejora anterior frente a original 8K");
        Check(IsDual(a,new Size(3840,1080)),"panoramica anterior");
        Check(SaveScreen(legacyAI,false) && SaveScreen(a,true),"cambiar etiquetas");
        screenTags.Clear(); ReadScreens();
        Check(!IsDual(legacyAI,wide) && IsDual(a,new Size(40,36)),"persistencia y prioridad manual");
        Check(SaveScreen(a,null) && !IsDual(a,new Size(40,36)),"quitar etiqueta");
        string dir=Path.Combine(lib,"_aplicados");
        Directory.CreateDirectory(dir);
        string other=Path.Combine(dir,"nota.txt"), legacy=Path.Combine(dir,"20261215-202047_0.jpg");
        File.WriteAllText(other,"dummy"); File.Copy(a,legacy);
        wp.paths[0]=legacy;
        wp.disconnected=true;Apply();
        Check(wp.calls=="" && wp.positions==0 && wp.paths[0]==legacy,"pantalla desconectada antes de aplicar");
        wp.disconnected=false;
        Apply();
        Check(wp.calls=="0" && wp.positions==0 && File.Exists(wp.paths[0]), "solo izquierda");
        wp.calls=""; perPath[0]=null; Apply();
        Check(wp.calls=="" && wp.positions==0,"seleccion vacia");
        sel=1; Apply();
        Check(wp.calls=="1" && wp.positions==0,"solo derecha");
        string old=wp.paths[0];
        wp.calls=""; span=true; spanPath=a; Rebuild(); Apply();
        Check(wp.calls=="01" && wp.positions==1 && !File.Exists(old),"extendido y limpieza");
        Check(File.Exists(other) && File.Exists(legacy),"archivos ajenos y heredados");
        adjustments[3].Value=-100;Apply();
        foreach(string wall in wp.paths) using(var image=Core.Load(wall))
            Check(image.GetPixel(100,80).B>35,"retoque en escritorio extendido simulado");
        SetEdit(new PhotoEdit(),"reset");
        wp.paths[1]=wp.paths[0]; old=wp.paths[0];
        span=false; sel=0; perPath[0]=a; Apply();
        Check(File.Exists(old) && wp.paths[0]!=old,"fondo compartido y nombre unico");
        old=wp.paths[0]; File.WriteAllText(old,"modificado"); Apply();
        Check(File.Exists(old),"archivo sustituido externamente");
        old=wp.paths[0]; wp.calls=""; wp.failAfterWrite=true; Apply();
        Check(File.Exists(old) && File.Exists(wp.paths[0]) && wp.paths[0]!=old,"error COM conserva anterior y nuevo");
        wp.failAfterWrite=false;
        string output=Path.Combine(OutDir,"mejoras");
        Directory.CreateDirectory(output);
        if(cModel.Items.Count>0)
        {
            Rebuild(); Enhance(); sel=1; Rebuild(); WaitForUI();
            Check(perPath[1]==b && perPath[0]==a && Directory.GetFiles(output,"*.png").Length==1,"cambio de monitor");
            sel=0; Enhance(); span=true; Rebuild(); WaitForUI();
            Check(spanPath==a && Directory.GetFiles(output,"*.png").Length==2,"cambio de modo");
            span=false; Enhance(); Assign(b); WaitForUI();
            Check(perPath[0]==b && Directory.GetFiles(output,"*.png").Length==3,"cambio de foto");
            adjustments[4].Value=17;
            Enhance(); WaitForUI();
            Check(CurrentEdit.Warmth==17,"heredar retoque tras mejorar");
            Check(perPath[0]!=b && File.Exists(perPath[0]),"asignacion normal");
            Assign(a); Enhance();
            Check(upThread.Join(45000) && Directory.GetFiles(output,"*.tmp").Length==1,"temporal antes de publicar");
            cancelUp=true; WaitForUI();
            Check(Directory.GetFiles(output).Length==4 && perPath[0]==a,"cancelacion tardia sin residuos");
            Check(screenTags.Count==5 && !screenTags.ContainsKey(a),"solo resultados guardados");
            span=true; spanPath=a; Rebuild(); Enhance(); span=false; Rebuild(); WaitForUI();
            Check(screenTags.ContainsValue(true) && Directory.GetFiles(output,"*.png").Length==5,"marca modo de inicio extendido");
            var saved=new Versions(Path.GetFullPath("versiones.tsv"));
            Check(File.ReadAllLines("versiones.tsv").Length==5,"solo se indexan mejoras publicadas");
            Check(saved.Source(spanPath==a?Directory.GetFiles(output,"a*.png")[0]:spanPath,new string[0])==a,"origen tras reiniciar");
            var oldIndex=new Versions("sin-registro.tsv");
            string older=Path.GetFullPath("a (IA modelo-4x 160x144 2).png");
            File.Copy(a,older);
            Check(Versions.Model(older)=="modelo-4x" && oldIndex.Source(older,new[]{a,b})==a,"version anterior numerada");
            Check(oldIndex.Source(older,new[]{a,"a.jpg"})==null,"origen ambiguo");
            Check(oldIndex.Source(older,new[]{b})==null,"original ausente");
            oldIndex.Record(older,a,Versions.Stamp(a));
            File.SetLastWriteTimeUtc(older,DateTime.UtcNow.AddDays(-2));
            Check(oldIndex.Source(older,new[]{a})==null,"mejora cambiada");
            oldIndex.Record(older,a,Versions.Stamp(a));
            File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddDays(-2));
            Check(oldIndex.Source(older,new[]{a})==null,"original cambiado");
        }
        Check(DonationUrl("")==null && DonationUrl("file:///x")==null && DonationUrl("http://ko-fi.com/test")==null,"destino ausente o no seguro");
        Check(DonationUrl("https://ko-fi.com.example.org/test")==null && DonationUrl("https://x@paypal.me/test")==null,"rechazar dominio ajeno y credenciales");
        Check(DonationUrl("https://github.com/a/b")==null && DonationUrl("https://github.com/sponsors/test")!=null,"solo GitHub Sponsors");
        foreach(string host in new[]{"ko-fi.com","paypal.me","www.buymeacoffee.com"})
            Check(DonationUrl("https://"+host+"/test")!=null,"enlace de apoyo "+host);
        TestDisplays();
        TestLibraryReload(a);
        TestRotation(a,b);
        TestComparison();
        TestCache(a,b);
        if(cModel.Items.Count==0) { Close();Check(IsDisposed,"cierre sin IA");return; }
        Enhance(); Close(); WaitForUI();
        Check(IsDisposed && Directory.GetFiles(output).Length==5,"cierre durante mejora");
    }

    sealed class Probe : SplitPhoto
    {
        public Probe(Bitmap a,Bitmap b):base(a,b){ Size=new Size(400,200); }
        public void Drag(MouseButtons button,int from,int to)
        {
            OnMouseDown(new MouseEventArgs(button,1,from,100,0));
            OnMouseMove(new MouseEventArgs(button,0,to,100,0));
            OnMouseUp(new MouseEventArgs(button,1,to,100,0));
        }
        public void Press(Keys key){ OnKeyDown(new KeyEventArgs(key)); }
        public Color Sample(int x)
        {
            using(var frame=new Bitmap(Width,Height))
            {
                DrawToBitmap(frame,ClientRectangle);
                return frame.GetPixel(x,135);
            }
        }
    }

    void TestComparison()
    {
        using(var before=new Bitmap(200,100))
        using(var after=new Bitmap(800,400))
        using(var view=new Probe(before,after))
        {
            using(var g=Graphics.FromImage(before)) g.Clear(Color.Red);
            using(var g=Graphics.FromImage(after))
            {
                g.Clear(Color.Blue);
                g.FillRectangle(Brushes.Lime,400,0,40,400);
            }
            Check(view.Sample(100).R==255 && view.Sample(300).B==255,"original izquierda y mejora derecha");
            view.Drag(MouseButtons.Left,200,340);
            Check(view.Sample(300).R==255,"deslizar derecha");
            view.Drag(MouseButtons.Left,340,20);
            Check(view.Sample(100).B==255,"deslizar izquierda");
            view.Press(Keys.End);
            Check(view.Sample(300).R==255,"fin muestra original");
            view.Press(Keys.Home);view.SetZoom(1);
            Check(view.Sample(230).G==255 && view.Sample(250).B==255,"100 por ciento real");
            view.SetZoom(2);
            Check(view.Sample(250).G==255,"zoom al doble");
            view.Drag(MouseButtons.Right,200,100);
            Check(view.Sample(250).B==255,"desplazamiento ampliado");
            view.SetZoom(0);
            Check(view.Sample(210).G==255,"reajuste al centro");
        }
    }

    void TestModels()
    {
        Check(!CanAccelerate(true),"CPU forzada sin inicializar Vulkan");
        cpuOnly=true; SaveSettings(); cpuOnly=false;LoadTheme();
        Check(cpuOnly,"persistencia del modo CPU");cpuOnly=false;SaveSettings();
        var model=LocalModel.Catalog()[3];
        string folder=Path.GetFullPath("import-test");
        Directory.CreateDirectory(folder);
        string prefix=Path.Combine(folder,model.Name);
        Check(model.Inspect(folder)=="Sin instalar","estado sin instalar");
        File.WriteAllText(prefix+".param","test");
        Check(model.Inspect(folder)=="Falta .bin","modelo sin pesos");
        File.WriteAllText(prefix+".bin","test");
        Check(model.Inspect(folder)=="Versión no verificada","modelo dañado");
        bool rejected=false;
        try { model.Import(folder,"unused"); } catch(IOException){ rejected=true; }
        Check(rejected && !Directory.Exists("unused"),"omitir importacion no verificada");
        if(!cModel.Items.Contains(model.Name))return;
        rejected=false;
        try { model.Import(Upscaler.Folder,folder); } catch(IOException){ rejected=true; }
        Check(rejected && File.ReadAllText(prefix+".bin")=="test","no reemplazar archivos existentes");
        string target=Path.GetFullPath("verified");
        model.Import(Upscaler.Folder,target);
        Check(model.Inspect(target)=="" && model.Bytes>0,"importacion con verificacion");
        File.Delete(Path.Combine(target,model.Name+".param"));
        Check(model.Inspect(target)=="Falta .param","faltan parametros");
        model.Import(Upscaler.Folder,target);
        Check(model.Inspect(target)=="","reparar pareja incompleta");
        Check(ProbeModel(model,true).Contains("CPU"),"prueba real CPU");
        Check(ProbeModel(model,false).Contains("96"),"prueba real automatica");
    }

    void TestLibraryReload(string sample)
    {
        string previous=savedDir;
        savedDir=Path.GetFullPath("Fotos de prueba");
        Directory.CreateDirectory(savedDir);
        string good=Path.Combine(savedDir,"Árbol_日本_🌙.PNG");
        string bad=Path.Combine(savedDir,"dañada.png");
        File.Copy(sample,good); File.WriteAllText(bad,"no es una foto");
        LoadThumbs();
        var end=DateTime.Now.AddSeconds(10);
        while(DateTime.Now<end && (LibraryPaths().Contains(bad)||Core.SizeOf(good).IsEmpty)) {Application.DoEvents();Thread.Sleep(10);}
        Application.DoEvents();
        Check(!LibraryPaths().Contains(bad) && LibraryPaths().Contains(good),"nombre Unicode y foto dañada");
        var item=thumbs.Controls.OfType<LibraryItem>().First(x=>(string)x.Tag==good);
        Check(item.BackgroundImage!=null,"miniatura cargada");
        LoadThumbs();
        Check(!item.IsDisposed && item.BackgroundImage!=null,"reutilizar miniatura");
        string prior=Target();
        Assign(good);
        File.WriteAllText(good,"roto");LoadThumbs();
        while(DateTime.Now<end && !item.IsDisposed) {Application.DoEvents();Thread.Sleep(10);}
        Check(item.IsDisposed && !LibraryPaths().Contains(good),"descartar miniatura dañada tras reemplazo");
        Check(Target()==null,"no aplicar una seleccion dañada");
        Assign(prior);
        savedDir=previous;LoadThumbs();
    }

    void TestRotation(string a,string b)
    {
        var morning=new DateTime(2026,12,15,8,0,0);
        var evening=morning.AddHours(12);
        Check(!plan.Enabled && !scheduler.Enabled && !File.Exists(rotationFile),"rotacion desactivada inicialmente");
        var r=new Rotation {Enabled=true,Clock=true,DayPhoto=a,NightPhoto=b,TargetId=mons[1].Id};
        Check(!r.IsDay(morning.AddSeconds(-1)) && r.IsDay(morning) && !r.IsDay(evening),"limites de franjas");
        Check(r.Boundary(evening)==morning.AddDays(1) && r.Boundary(morning)==evening,"proxima franja tras medianoche");
        r.Day=1200;r.Night=480;
        Check(r.IsDay(evening.AddHours(5)) && !r.IsDay(morning),"franja invertida");
        r.Day=480;r.Night=1200;
        r.Save(rotationFile);plan=Rotation.Load(rotationFile);
        Check(plan.TargetId==mons[1].Id && plan.DayPhoto==a && plan.Enabled,"persistencia del horario");
        string original=Target();
        thumbs.Controls.Add(new LibraryItem {Tag=a});thumbs.Controls.Add(new LibraryItem {Tag=b});
        wp.calls="";nextChange=morning;
        RunRotation(morning.AddSeconds(-1),false);
        Check(wp.calls=="","no anticipar el cambio");
        RunRotation(morning,false);
        Check(wp.calls=="1" && previousPhoto==a && Target()==original && nextChange==evening,"solo pantalla programada sin cambiar seleccion");
        RunRotation(morning.AddHours(1),false);
        Check(wp.calls=="1","sin duplicar el cambio");
        RunRotation(evening,false);
        Check(wp.calls=="11" && previousPhoto==b,"aplicar franja de noche");
        plan.Enabled=false;RunRotation(morning.AddDays(1),true);
        Check(wp.calls=="11","pausa bloquea cambios");
        plan.Enabled=true;plan.Clock=false;plan.TargetId="";plan.Minutes=15;
        favorites.Add(a);favorites.Add(b);
        RunRotation(morning,true);
        Check(wp.calls=="1101" && previousPhoto==a && nextChange==morning.AddMinutes(15),"favoritos sin repeticion en extendido");
        RunRotation(nextChange,false);
        Check(previousPhoto==b,"alternar favoritos");
        favorites.Clear();wp.calls="";
        RunRotation(nextChange,false);
        Check(wp.calls=="" && rotationError!=null,"sin favoritos conserva fondo");
        plan.OnlyFavorites=false;plan.TargetId="missing";RunRotation(morning,true);
        Check(wp.calls=="" && rotationError!=null,"pantalla ausente no usa otra");
        plan.Clock=true;plan.TargetId="";plan.DayPhoto="missing";RunRotation(morning,true);
        Check(wp.calls=="" && rotationError!=null,"ausencia de archivo sin sustitucion");
        plan=new Rotation();
    }

    void TestCache(string a,string b)
    {
        using (var thumb=Core.Prepare(a,ThumbSize))
            Check(thumb.GetPixel(30,20).R>200,"miniatura inicial");
        File.Copy(b,a,true);
        File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddSeconds(-15));
        using (var full=Core.Load(a))
        using (var thumb=Core.Prepare(a,ThumbSize))
        using (var small=Core.PreviewOf(a))
            Check(full.GetPixel(10,10).B>200 && thumb.GetPixel(30,20).B>200 && small.GetPixel(10,10).B>200,"reemplazo con la misma ruta");
        using (var big=new Bitmap(2400,1600))
        {
            for(int i=0;i<16;i++)
            {
                string file="big"+i+".png";
                big.Save(file,ImageFormat.Png);
                using(var thumb=Core.Prepare(file,ThumbSize))
                    if(Core.CacheBytes>Core.CacheLimit) throw new Exception("cache");
            }
            using(var first=Core.PreviewOf("big0.png"))
                Check(first==null && Core.CacheBytes>0,"expulsion LRU, bytes "+Core.CacheBytes);
        }
    }
}

static class Regression
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (File.Exists("ajustes.txt") || Directory.Exists("Fondos")) throw new Exception("Se requiere carpeta limpia");
            string code=args.Length==0 ? "es" : args[0];
            File.WriteAllText("idioma.txt",code);
            if(L.Current!=code) throw new Exception("idioma.txt");
            Application.EnableVisualStyles();
            using(var form=new MainForm()) form.Test();
            return 0;
        }
        catch(Exception ex) { Console.WriteLine(ex); return 1; }
        finally { if(Upscaler.Used) Ncnn.destroy_gpu_instance(); }
    }
}
