using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;

sealed class LocalModel
{
    public readonly string Name, Purpose;
    readonly string paramHash, binHash;
    public string Problem="";
    public long Bytes;

    LocalModel(string name,string purpose,string param,string bin)
    {
        Name=name;Purpose=purpose;paramHash=param;binHash=bin;
    }
    public static LocalModel[] Catalog()
    {
        return new[] {
            new LocalModel("remacri-4x",L.T("Texturas naturales y uso general"),
                "859ECBA5B3592ECF3E76C93BED65E9F627B5236DD696AAE5A84ECF8C93AB65CE",
                "A43BE595C0D743314C30B50FE7EF188BE0C61CC55C46CE81ADB79BA4B3C3FB7A"),
            new LocalModel("ultrasharp-4x",L.T("Fotos y renders con bordes definidos"),
                "0136CA83686809A8F17F7111F11B951E8DB93610E24B7F4137C9FFE4DBC4A806",
                "FB3E279D40D4CDDB44DB4E684D59E68D0AA39852C8CC14DC3F23CCC7E6EEE9C1"),
            new LocalModel("digital-art-4x",L.T("Ilustración y colores planos"),
                "2B8FB6E0AE4D2D85704CA08C119A2F5EA40ADD4F2ECD512EB7F4CD44B6127ED4",
                "FE01C269CFD10CDEF8E018AB66EBE750CF79C7AF4D1F9C16C737E1295229BACC"),
            new LocalModel("upscayl-lite-4x",L.T("Modelo ligero para CPU y pruebas"),
                "22174924330297357434AD21ED0AF7F4B820008D2A502B492754D130D4142714",
                "85EE266B632A765A725425BA6A5620C088C8AA2939A03063B2D83B3462724CC1")
        };
    }
    public string Inspect(string folder)
    {
        string file=Path.Combine(folder,Name);
        Bytes=0;
        try {
            if(!File.Exists(file+".param") && !File.Exists(file+".bin")) return "Sin instalar";
            if(!File.Exists(file+".param")) return "Falta .param";
            if(!File.Exists(file+".bin")) return "Falta .bin";
            if(MainForm.Fingerprint(file+".param")!=paramHash || MainForm.Fingerprint(file+".bin")!=binHash)
                return "Versión no verificada";
            Bytes=new FileInfo(file+".param").Length+new FileInfo(file+".bin").Length;
            return "";
        } catch(Exception) { return "Error de lectura"; }
    }
    public void Import(string folder,string destination)
    {
        string error=Inspect(folder);
        if(error!="") throw new IOException(Name+" · "+L.T(error));
        Directory.CreateDirectory(destination);
        var tmp=Path.Combine(destination,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var added=new List<string>();
        try {
            foreach(string ext in new[]{".param",".bin"})
                File.Copy(Path.Combine(folder,Name+ext),Path.Combine(tmp,Name+ext));
            if(Inspect(tmp)!="") throw new IOException(L.T("La copia no coincide con el modelo."));
            foreach(string ext in new[]{".param",".bin"}) {
                string path=Path.Combine(destination,Name+ext);
                var source=Path.Combine(tmp,Name+ext);
                if(File.Exists(path)) {
                    if(MainForm.Fingerprint(path)!=MainForm.Fingerprint(source))
                        throw new IOException(L.T("Ya existe otra versión. Conserva una copia y muévela antes de importar."));
                } else {
                    File.Move(source,path);added.Add(path);
                }
            }
        } catch { foreach(var path in added) File.Delete(path);throw; }
        finally {
            File.Delete(Path.Combine(tmp,Name+".param"));File.Delete(Path.Combine(tmp,Name+".bin"));
            Directory.Delete(tmp);
        }
    }
}

partial class MainForm
{
    readonly LocalModel[] models=LocalModel.Catalog();
    bool cpuOnly,scanning;
    static bool EnginePresent {get{return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ncnn.dll"));}}
    [DllImport("ncnn.dll",CallingConvention=CallingConvention.Cdecl,EntryPoint="?get_gpu_info@ncnn@@YAAEBVGpuInfo@1@H@Z")]
    static extern IntPtr DeviceInfo(int index);
    [DllImport("ncnn.dll",CallingConvention=CallingConvention.Cdecl,EntryPoint="?device_name@GpuInfo@ncnn@@QEBAPEBDXZ")]
    static extern IntPtr DeviceName(IntPtr info);

    static string DeviceSummary()
    {
        if(!EnginePresent) return L.T("Motor opcional ausente · falta ncnn.dll junto a DuoFondos.exe");
        try {
            int count=Upscaler.GpuCount();
            if(count==0) return L.T("Vulkan no disponible · prueba el modo CPU");
            int index=Ncnn.get_default_gpu_index();
            if(index<0 || index>=count) return L.T("No se encontró una GPU predeterminada");
            return "Vulkan · "+Marshal.PtrToStringAnsi(DeviceName(DeviceInfo(index)))+
                (count>1?"   ·   "+count+L.T(" GPU detectadas"):"");
        } catch(Exception) {return L.T("No se pudo consultar el nombre de la GPU");}
    }

    void ScanModels()
    {
        scanning=true;
        try {
            cModel.SelectedIndex=-1;
            cModel.Items.Clear();
            foreach(var model in models.OrderBy(m=>m.Name)) {
                model.Problem=model.Inspect(Upscaler.Folder);
                if(EnginePresent && model.Problem=="") cModel.Items.Add(model.Name);
            }
            if(cModel.Items.Count!=0)
                cModel.SelectedIndex=Math.Max(0,cModel.Items.IndexOf(lastModel??"remacri-4x"));
            if(bEnh!=null) bEnh.Visible=cModel.Visible=cModel.Items.Count>0;
        } finally {scanning=false;}
    }

    static bool CanAccelerate(bool forceCpu)
    {
        if(forceCpu || Upscaler.GpuCount()==0) return false;
        try {return Ncnn.get_default_gpu_index()>=0;} catch(EntryPointNotFoundException){return false;}
    }

    static string ProbeModel(LocalModel model,bool forceCpu)
    {
        if(model.Inspect(Upscaler.Folder)!="") throw new IOException(L.T("Revisa los archivos del modelo."));
        bool gpu=CanAccelerate(forceCpu);
        using(var sample=new Bitmap(24,20))
        using(var up=new Upscaler(Path.Combine(Upscaler.Folder,model.Name+".param"),gpu))
        {
            using(var g=Graphics.FromImage(sample)) g.Clear(Color.CornflowerBlue);
            using(var output=up.Upscale(sample,64,4,(a,b)=>{},()=>false)) {
                if(output.Width!=96 || output.Height!=80 || output.GetPixel(48,40).B<80)
                    throw new InvalidDataException(L.T("La imagen de prueba no coincide con la salida esperada."));
            }
        }
        return string.Format(L.T("Prueba correcta en {0}"),gpu?"GPU":"CPU")+" · 24 × 20 → 96 × 80 px";
    }

    void ShowModels()
    {
        if(enhancing) {status.Text=L.T("Espera a que termine la mejora.");return;}
        ScanModels();
        using(var d=Dialog(L.T("Hardware y modelos de IA")))
        {
            var body=new Panel {Size=new Size(S(638),S(574)),Location=new Point(S(22),S(18))};
            d.Controls.Add(body);
            Action<Control,int,int,int,int> add=(c,x,y,w,h)=>{
                c.Bounds=new Rectangle(S(x),S(y),S(w),S(h));body.Controls.Add(c);
            };
            var title=Title(L.T("Mejora de imágenes"),15);title.Tag="heading";
            add(title,0,0,340,35);
            var device=UI.Muted(DeviceSummary());add(device,0,44,630,24);
            string cpu="CPU";
            try { cpu=Convert.ToString(Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","CPU")); } catch(Exception) {}
            var processor=UI.Muted(cpu.Trim()+" · "+Environment.ProcessorCount+L.T(" hilos lógicos"));
            processor.AutoSize=false;processor.AutoEllipsis=true;add(processor,0,68,630,24);
            var mode=new Picker {AccessibleName=L.T("Procesamiento")};
            mode.Items.AddRange(new[]{L.T("Automático · GPU o CPU"),L.T("Solo CPU")});
            mode.SelectedIndex=cpuOnly?1:0;
            add(mode,394,0,240,39);
            add(UI.Sep(S(634)),0,108,634,1);
            add(Title(L.T("Modelos locales ×4"),12),0,126,300,28);
            var folder=new Fancy {Text=L.T("Abrir carpeta")};
            folder.Click+=delegate {OpenFolder(Upscaler.Folder);};
            add(folder,326,118,143,42);
            var import=new Fancy {Text=L.T("Importar…")};
            add(import,475,118,155,42);
            var list=new LibraryButton[models.Length];

            var states=new Label[models.Length];
            var result=UI.Muted("");result.AutoSize=false;add(result,0,414,629,52);
            var test=new Fancy {Text=L.T("Probar modelo")};
            var refresh=new Fancy {Text=L.T("Actualizar")};
            var done=new Fancy {Text=L.T("Guardar"),Kind=Fancy.Kinds.Primary};
            var cancel=new Fancy {Text=L.T("Cancelar"),DialogResult=DialogResult.Cancel};
            add(test,0,520,154,46);add(refresh,158,520,126,46);
            add(cancel,365,520,126,46);add(done,494,520,140,46);
            d.CancelButton=cancel;
            var selected=models.FirstOrDefault(m=>m.Name==(string)cModel.SelectedItem);
            Action update=delegate {
                if(selected==null || selected.Problem!="") selected=models.FirstOrDefault(m=>m.Problem=="");
                for(int j=0;j<models.Length;j++) {
                    var model=models[j];
                    bool ready=model.Problem=="";
                    list[j].Active=selected==model;
                    list[j].Enabled=ready;
                    list[j].Invalidate();
                    states[j].Text=ready?(model.Bytes/1000000d).ToString("0.0")+" MB":L.T(model.Problem);
                    states[j].ForeColor=ready?Theme.Cur.TitleInk:Muted;
                }
                test.Enabled=selected!=null && EnginePresent;
                result.Text=!EnginePresent?L.T("La biblioteca y el editor funcionan sin IA. Para mejorar imágenes también necesitas el motor ncnn.dll de 64 bits."):
                    selected==null?L.T("Importa un archivo .param con su .bin en la misma carpeta. Se admiten las cuatro versiones verificadas de esta lista."):
                    L.T("Selecciona un modelo para probarlo. Guardar lo deja activo en el estudio.");
            };
            for(int i=0;i<models.Length;i++)
            {
                int k=i;
                var model=models[i];
                int y=169+i*58;
                var button=list[i]=new LibraryButton {Text=model.Name,AccessibleName=model.Name};
                button.Click+=delegate {selected=models[k];update();};
                add(button,0,y,165,44);
                var label=new Label {Text=model.Purpose,TextAlign=ContentAlignment.MiddleLeft};
                add(label,178,y,283,44);
                var state=states[i]=new Label {TextAlign=ContentAlignment.MiddleRight};
                add(state,464,y,166,44);
                add(UI.Sep(S(630)),0,y+51,630,1);
            }
            var hint=UI.Muted(L.T("La importación es inmediata y conserva los archivos existentes."));
            hint.AutoSize=false;add(hint,0,468,630,46);
            refresh.Click+=delegate {ScanModels();device.Text=DeviceSummary();update();};
            import.Click+=delegate {
                using(var pick=new OpenFileDialog {Title=L.T("Importar un modelo ×4"),Filter=L.T("Modelo ncnn")+"|*.param"}) {
                    if(pick.ShowDialog(d)!=DialogResult.OK)return;
                    try {
                        string name=Path.GetFileNameWithoutExtension(pick.FileName);
                        var m=models.FirstOrDefault(x=>String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
                        if(m==null) throw new IOException(L.T("Selecciona uno de los cuatro modelos de la lista."));
                        m.Import(Path.GetDirectoryName(pick.FileName),Upscaler.Folder);
                        ScanModels();selected=m;update();result.Text=L.T("Modelo verificado · ")+m.Name;
                    } catch(Exception ex) {result.Text=ex.Message;}
                }
            };
            mode.SelectedIndexChanged+=delegate {update();};
            bool busy=false;
            d.FormClosing+=delegate(object s,FormClosingEventArgs e){if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
            test.Click+=async delegate {
                bool cpuMode=mode.SelectedIndex==1;
                busy=true;body.Enabled=false;result.Text=string.Format(L.T("Probando {0} con una imagen de muestra…"),selected.Name);
                try {result.Text=await System.Threading.Tasks.Task.Run(()=>ProbeModel(selected,cpuMode));}
                catch(Exception ex) {result.Text=L.T("No se pudo probar el modelo. ")+ex.Message;}
                finally {busy=false;body.Enabled=true;}
            };
            done.Click+=delegate {
                cpuOnly=mode.SelectedIndex==1;
                if(selected!=null) { lastModel=selected.Name;cModel.SelectedIndex=cModel.Items.IndexOf(selected.Name); }
                SaveSettings();d.DialogResult=DialogResult.OK;
            };
            UI.Restyle(d);update();d.ShowDialog(this);
        }
        Rebuild();
    }
}

