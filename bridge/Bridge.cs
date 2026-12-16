using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

// Reuse the Windows and ncnn integrations from the previous app without
// instantiating a Form, starting timers or loading any user wallpaper library.
partial class MainForm
{
    sealed class Display
    {
        public string id {get;set;}
        public int x {get;set;}
        public int y {get;set;}
        public int w {get;set;}
        public int h {get;set;}
        public float scale {get;set;}
        public bool primary {get;set;}
    }

    static List<Display> ReadDisplays(IDesktopWallpaper desktop)
    {
        var all = new List<Display>();
        uint count = desktop.GetMonitorDevicePathCount();
        for(uint i=0;i<count;i++) {
            string id = desktop.GetMonitorDevicePathAt(i);
            RECT r;
            try { r=desktop.GetMonitorRECT(id); }
            catch(COMException) { continue; }
            var bounds=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
            if(bounds.Width<=0 || bounds.Height<=0) continue;
            all.Add(new Display{id=id,x=r.Left,y=r.Top,w=bounds.Width,h=bounds.Height,
                scale=ScaleOf(bounds),primary=r.Left==0 && r.Top==0});
        }
        return all.OrderBy(d=>d.x).ThenBy(d=>d.y).ToList();
    }

    static void ApplyFiles(IDesktopWallpaper desktop, JavaScriptSerializer json)
    {
        var requests=json.Deserialize<Dictionary<string,object>[]>(Console.In.ReadToEnd());
        if(requests==null || requests.Length==0) throw new InvalidDataException("Missing display list.");
        var all=ReadDisplays(desktop);
        if(requests.Length>1 && requests.Length!=all.Count) throw new IOException("Display layout changed.");
        var pending=new Dictionary<string,string>();
        foreach(var entry in requests){
            string id=(string)entry["id"], file=(string)entry["path"];
            var d=all.SingleOrDefault(m=>m.id==id);
            if(d==null || (int)entry["w"]!=d.w || (int)entry["h"]!=d.h ||
                (int)entry["x"]!=d.x || (int)entry["y"]!=d.y)
                throw new IOException("Display layout changed.");
            if(!File.Exists(file) || !Path.IsPathRooted(file) || Path.GetFullPath(file)!=file)
                throw new IOException("Invalid wallpaper path.");
            using(var image=Image.FromFile(file)) {
                if(image.Width!=d.w || image.Height!=d.h) throw new IOException("Unexpected wallpaper size.");
            }
            pending.Add(id,file);
        }
        // Retire only verified copies made by this build and replaced on these displays.
        string cache=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Aplicados");
        var previous=new List<string>();
        foreach(string id in pending.Keys.ToArray()){
            string file=pending[id];
            if(Path.GetDirectoryName(file)!=cache ||
               !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(file),@"^duo-[0-9]+-[0-9]+[.]png$"))
                throw new IOException("Expected a generated wallpaper.");
            string verified=Path.Combine(cache,"duo-"+Fingerprint(file)+".png");
            if(File.Exists(verified)){
                if(Fingerprint(verified)!=Fingerprint(file)) throw new IOException("Modified cache file.");
                File.Delete(file);
            } else File.Move(file,verified);
            pending[id]=verified;
            try { previous.Add(desktop.GetWallpaper(id)); } catch(COMException) {}
        }
        // SetPosition affects the entire desktop. Leave it untouched in single-display mode.
        if(pending.Count>1) desktop.SetPosition(4);
        foreach(var pair in pending) desktop.SetWallpaper(pair.Key,pair.Value);
        try {
            var active=new HashSet<string>(ReadDisplays(desktop).Select(m=>desktop.GetWallpaper(m.id)),StringComparer.OrdinalIgnoreCase);
            foreach(var old in previous.Distinct()){
                if(!String.IsNullOrEmpty(old) && !active.Contains(old) && Path.GetDirectoryName(old)==cache &&
                   System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(old),@"^duo-[0-9A-F]{64}[.]png$") &&
                   File.Exists(old) && Path.GetFileName(old)=="duo-"+Fingerprint(old)+".png") File.Delete(old);
            }
        } catch(Exception) { /* A locked copy can safely stay in the cache. */ }
        Console.WriteLine("OK");
    }

    static void EnhanceFile(string[] args)
    {
        if(args[4]!="cpu" && args[4]!="auto") throw new ArgumentException("Expected cpu or auto.");
        float factor=args.Length==6?float.Parse(args[5],CultureInfo.InvariantCulture):4f;
        if(!(factor>=1 && factor<=4)) throw new ArgumentException("Invalid scale factor.");
        string dest=Path.GetFullPath(args[2]);
        if(!dest.EndsWith(".png",StringComparison.OrdinalIgnoreCase) || File.Exists(dest))
            throw new IOException("Expected a new PNG path.");
        var model=LocalModel.Catalog().SingleOrDefault(m=>m.Name==args[3]);
        if(model==null || !Upscaler.Available || model.Inspect(Upscaler.Folder)!="")
            throw new InvalidDataException("Missing engine or unverified model.");
        Console.WriteLine(0);
        using(var src=Core.Load(args[1])){
            if(Math.Round(src.Width*factor)*Math.Round(src.Height*factor)>250000000d)
                throw new InvalidDataException("Output exceeds 250 MP.");
            bool gpu=CanAccelerate(args[4]=="cpu");
            using(var up=new Upscaler(Path.Combine(Upscaler.Folder,model.Name+".param"),gpu))
            using(var result=up.Upscale(src,gpu?256:128,factor,(i,n)=>Console.WriteLine(98*i/n),()=>false)){
                string temp=dest+".tmp";
                bool owned=false;
                try {
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        owned=true;
                        result.Save(output,ImageFormat.Png);
                    }
                    File.Move(temp,dest);
                    owned=false;
                } finally {if(owned) File.Delete(temp);}
            }
        }
        Console.WriteLine(100);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        Console.InputEncoding=new UTF8Encoding(false);
        Console.OutputEncoding=new UTF8Encoding(false);
        try {
            if(args.Length==1 && (args[0]=="monitors" || args[0]=="apply")){
                var json=new JavaScriptSerializer();
                var desktop=(IDesktopWallpaper)new DesktopWallpaperClass();
                try {
                    if(args[0]=="monitors") Console.WriteLine(json.Serialize(ReadDisplays(desktop)));
                    else ApplyFiles(desktop,json);
                } finally { Marshal.FinalReleaseComObject(desktop); }
            } else if((args.Length==5 || args.Length==6) && args[0]=="enhance"){
                EnhanceFile(args);
            } else throw new ArgumentException("Expected monitors, apply or enhance.");
            return 0;
        } catch(Exception e){
            Console.Error.WriteLine(e.Message);
            return 1;
        } finally {
            if(Upscaler.Used) {
                try {Ncnn.destroy_gpu_instance();} catch(Exception) {}
            }
        }
    }
}
