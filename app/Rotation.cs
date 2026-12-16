using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

sealed class Rotation
{
    public bool Enabled, Clock, OnlyFavorites=true, Tray=true;
    public string TargetId="", DayPhoto="", NightPhoto="";
    public int Minutes=30, Day=480, Night=1200;
    public static readonly int[] Intervals={5,15,30,60,120,240,720,1440};

    public bool IsDay(DateTime now)
    {
        int minute=now.Hour*60+now.Minute;
        return Day<Night ? minute>=Day && minute<Night : minute>=Day || minute<Night;
    }
    public DateTime Boundary(DateTime now)
    {
        var time=now.Date.AddMinutes(IsDay(now)?Night:Day);
        return time>now?time:time.AddDays(1);
    }
    public string Pick(DateTime now,string[] pool,string previous,Random random)
    {
        if(Clock) return IsDay(now)?DayPhoto:NightPhoto;
        var options=pool.Where(p=>!String.Equals(p,previous,StringComparison.OrdinalIgnoreCase)).ToArray();
        return options.Length==0?pool.FirstOrDefault():options[random.Next(options.Length)];
    }
    public void Save(string path)
    {
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllLines(tmp,new[]{"1",Enabled.ToString(),Clock.ToString(),OnlyFavorites.ToString(),
                Tray.ToString(),Minutes.ToString(),Day.ToString(),Night.ToString(),TargetId,DayPhoto,NightPhoto});
            if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    public static Rotation Load(string path)
    {
        var a=File.ReadAllLines(path);
        if(a.Length!=11 || a[0]!="1") throw new FormatException();
        var r=new Rotation {Enabled=bool.Parse(a[1]),Clock=bool.Parse(a[2]),OnlyFavorites=bool.Parse(a[3]),
            Tray=bool.Parse(a[4]),Minutes=int.Parse(a[5]),Day=int.Parse(a[6]),Night=int.Parse(a[7]),
            TargetId=a[8],DayPhoto=a[9],NightPhoto=a[10]};
        if(!Intervals.Contains(r.Minutes)||r.Day<0||r.Day>=1440||r.Night<0||r.Night>=1440||
            (r.Enabled && r.Clock && r.Day==r.Night)) throw new FormatException();
        return r;
    }
}

partial class MainForm
{
    readonly string rotationFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"rotacion.txt");
    readonly Random random=new Random();
    readonly Timer scheduler=new Timer { Interval=5000 };
    Rotation plan=new Rotation();
    DateTime nextChange;
    string previousPhoto,rotationError;
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    ToolStripItem pauseItem,nextItem;
    bool scheduling;
    const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string runName="DuoFondosRustAlpha";
    static string LoginCommand { get { return "\""+Application.ExecutablePath+"\" --bandeja"; } }
    static bool AtLogin()
    {
        using(var key=Registry.CurrentUser.OpenSubKey(runKey))
            return key!=null && String.Equals(key.GetValue(runName) as string,LoginCommand,StringComparison.OrdinalIgnoreCase);
    }
    static void Login(bool enable)
    {
        using(var key=Registry.CurrentUser.CreateSubKey(runKey)) {
            if(key.GetValue(runName)!=null && !String.Equals(key.GetValue(runName) as string,LoginCommand,StringComparison.OrdinalIgnoreCase))
                throw new IOException(L.T("Ya hay otra instalación configurada al iniciar sesión."));
            if(enable) key.SetValue(runName,LoginCommand); else key.DeleteValue(runName,false);
        }
    }

    public void RestoreStudio()
    {
        if(closing) return;
        Show();
        if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal;
        Activate(); UpdateTray();
    }
    void HideStudio()
    {
        if(enhancing || !Enabled || closing) return;
        tray.Visible=true; Hide(); UpdateTray();
    }
    void UpdateTray()
    {
        tray.Visible=plan.Enabled || !Visible;
        tray.Text="Duo fondos · "+(!plan.Enabled?L.T("En pausa"):rotationError!=null?L.T("Revisar automatización"):
            L.T("Próximo cambio ")+nextChange.ToString("HH:mm"));
        pauseItem.Text=plan.Enabled?L.T("Pausar"):L.T("Reanudar");
        pauseItem.Enabled=Enabled && (plan.Enabled || File.Exists(rotationFile));
        nextItem.Enabled=plan.Enabled && Enabled && !enhancing;
        nextItem.Text=plan.Clock?L.T("Aplicar franja actual"):L.T("Siguiente fondo");
    }
    void SetupRotation()
    {
        if(File.Exists(rotationFile)) try { plan=Rotation.Load(rotationFile); }
        catch(Exception) { status.Text=L.T("Revisa la programación. La rotación está desactivada."); }
        trayMenu=new ContextMenuStrip {Renderer=new MenuRenderer(),Font=Font};
        tray=new NotifyIcon {Icon=Icon,ContextMenuStrip=trayMenu};
        tray.DoubleClick+=delegate { RestoreStudio(); };
        trayMenu.Items.Add(L.T("Abrir Duo fondos"),null,delegate { RestoreStudio(); });
        trayMenu.Items.Add(L.T("Automatización…"),null,delegate { RestoreStudio(); if(Enabled) ShowRotation(); });
        nextItem=trayMenu.Items.Add(L.T("Siguiente fondo"),null,delegate { RunRotation(DateTime.Now,true); });
        pauseItem=trayMenu.Items.Add(L.T("Pausar"),null,delegate {
            if(!Enabled) return;
            if(!plan.Enabled && (plan.Clock ? plan.Day==plan.Night || plan.DayPhoto=="" || plan.NightPhoto=="" : RotationPool(plan.OnlyFavorites).Length<2))
            { RestoreStudio(); ShowRotation(); return; }
            plan.Enabled=!plan.Enabled;
            try { plan.Save(rotationFile); ResetRotation(); }
            catch(Exception ex) { plan.Enabled=!plan.Enabled; MessageBox.Show(ex.Message,"Duo fondos"); }
        });
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add(L.T("Salir"),null,delegate { if(Enabled) Close(); });
        trayMenu.Opening+=delegate {UpdateTray();};
        Resize+=delegate {
            if(plan.Enabled && plan.Tray && WindowState==FormWindowState.Minimized && Visible) HideStudio();
        };
        Shown+=delegate {
            ResetRotation();
            if(Environment.GetCommandLineArgs().Contains("--bandeja")) BeginInvoke((Action)HideStudio);
        };
        scheduler.Tick+=delegate { RunRotation(DateTime.Now,false); };
        Disposed+=delegate { scheduler.Dispose();tray.Visible=false;tray.Dispose();trayMenu.Dispose(); };
    }
    void ResetRotation()
    {
        previousPhoto=null;rotationError=null;
        nextChange=plan.Clock?DateTime.Now:DateTime.Now.AddMinutes(plan.Minutes);
        scheduler.Enabled=plan.Enabled;
        UpdateTray();
    }
    string[] RotationPool(bool onlyFavorites)
    {
        return LibraryPaths().Where(p=>(!onlyFavorites||favorites.Contains(p)) && File.Exists(p)).ToArray();
    }
    void RunRotation(DateTime now,bool force)
    {
        if(!plan.Enabled || Application.OpenForms.Cast<Form>().Any(f=>f.Modal) || closing || enhancing || scheduling || !Enabled || dragPhoto || (!force && now<nextChange)) return;
        scheduling=true;
        try {
            int monitor=plan.TargetId==""?-1:mons.FindIndex(m=>m.Id==plan.TargetId);
            if(mons.Count==0 || (monitor<0 && plan.TargetId!="") || Wallpapers()==null)
                throw new IOException(L.T("Revisa las pantallas conectadas y vuelve a abrir la aplicación."));
            var pool=RotationPool(!plan.Clock && plan.OnlyFavorites);
            string path=plan.Pick(now,pool,previousPhoto,random);
            if(path==null || !pool.Contains(path,StringComparer.OrdinalIgnoreCase))
                throw new IOException(plan.Clock?L.T("Falta la foto de esta franja."):L.T("No hay imágenes disponibles para rotar."));
            if(force || previousPhoto!=path || rotationError!=null)
                WriteWallpaper(path,monitor,EditFor(KeyFor(path,monitor)));
            previousPhoto=path;
            nextChange=plan.Clock?plan.Boundary(now):now.AddMinutes(plan.Minutes);
            rotationError=null;
            status.Text=L.T("Fondo automático · ")+Path.GetFileName(path);
        } catch(Exception ex) {
            nextChange=now.AddMinutes(1);
            status.Text=L.T("Automatización · ")+ex.Message;
            if(rotationError!=ex.Message && tray.Visible) tray.ShowBalloonTip(3500,"Duo fondos",ex.Message,ToolTipIcon.Warning);
            rotationError=ex.Message;
        } finally { scheduling=false; UpdateTray(); }
    }

    static DateTimePicker ClockField(int minute)
    {
        return new DateTimePicker { Format=DateTimePickerFormat.Custom,CustomFormat="HH:mm",
            ShowUpDown=true,Value=DateTime.Today.AddMinutes(minute),Width=S(88) };
    }
    void ShowRotation()
    {
        using(var d=Dialog(L.T("Automatización")))
        {
            var body=new Panel { Size=new Size(S(570),S(498)),Location=new Point(S(22),S(18)) };
            d.Controls.Add(body);
            Action<Control,int,int,int,int> add=(control,x,y,w,h)=>{
                control.Bounds=new Rectangle(S(x),S(y),S(w),S(h));body.Controls.Add(control);
            };
            var title=Title(L.T("Fondos automáticos"),15);
            title.Tag="heading";add(title,0,0,350,36);
            var enabled=new Check(L.T("Activar rotación")) {Checked=plan.Enabled};
            add(enabled,386,2,180,32);
            var target=new Picker {AccessibleName=L.T("Pantallas")};
            target.Items.Add(L.T("Extendido · todas las pantallas"));
            target.Items.AddRange(mons.Select(m=>m.Name));
            target.SelectedIndex=plan.TargetId==""?0:mons.FindIndex(m=>m.Id==plan.TargetId)+1;
            if(plan.TargetId!="" && target.SelectedIndex==0) target.SelectedIndex=-1;
            var mode=new Picker {AccessibleName=L.T("Programación")};
            mode.Items.AddRange(new[]{L.T("Aleatorio por intervalo"),L.T("Día y noche")});
            mode.SelectedIndex=plan.Clock?1:0;
            if(target.SelectedIndex<0) target.Text=L.T("Pantalla desconectada");
            add(UI.Muted(L.T("Destino")),0,56,200,23);add(target,0,80,309,40);
            add(UI.Muted(L.T("Programación")),326,56,220,23);add(mode,326,80,240,40);
            var interval=new Picker {AccessibleName=L.T("Frecuencia")};
            interval.Items.AddRange(Rotation.Intervals.Select(i=>i<60?string.Format(L.T("Cada {0} minutos"),i):i==60?L.T("Cada hora"):string.Format(L.T("Cada {0} horas"),i/60)));
            interval.SelectedIndex=Array.IndexOf(Rotation.Intervals,plan.Minutes);
            var source=new Picker {AccessibleName=L.T("Origen")};
            source.Items.AddRange(new[]{L.T("Solo favoritos"),L.T("Toda la biblioteca")});source.SelectedIndex=plan.OnlyFavorites?0:1;
            var sourceLabel=UI.Muted(L.T("Elegir imágenes de"));
            var timeLabel=UI.Muted(L.T("Frecuencia"));
            add(sourceLabel,0,146,240,22);add(source,0,170,309,40);
            add(timeLabel,326,146,200,22);add(interval,326,170,240,40);
            var paths=RotationPool(false);
            var day=ClockField(plan.Day);var night=ClockField(plan.Night);
            var photos=new Picker[2];
            var images=new PictureBox[2];
            var periods=new Label[2];
            for(int i=0;i<2;i++) {
                int k=i;
                var pick=photos[i]=new Picker {AccessibleName=i==0?L.T("Foto de día"):L.T("Foto de noche")};
                var thumb=images[i]=new PictureBox {SizeMode=PictureBoxSizeMode.Zoom,BackColor=Bg};
                pick.Items.AddRange(paths.Select((p,j)=>(j+1)+" · "+Path.GetFileName(p)));
                pick.SelectedIndex=Array.FindIndex(paths,p=>String.Equals(p,k==0?plan.DayPhoto:plan.NightPhoto,StringComparison.OrdinalIgnoreCase));
                if(pick.SelectedIndex<0) pick.Text=L.T("Elegir imagen…");
                Action sample=delegate {
                    var item=thumbs.Controls.OfType<LibraryItem>().FirstOrDefault(t=>pick.SelectedIndex>=0 && (string)t.Tag==paths[pick.SelectedIndex]);
                    thumb.Image=item==null?null:item.BackgroundImage;
                };
                pick.SelectedIndexChanged+=delegate { sample(); };sample();
                periods[i]=UI.Muted(i==0?L.T("Día"):L.T("Noche"));
                add(periods[i],0,159+58*i,52,24);
                add(i==0?day:night,57,154+58*i,80,30);add(thumb,149,145+58*i,80,48);add(pick,242,149+58*i,324,40);
            }
            var summary=UI.Muted("");summary.AutoSize=false;
            add(summary,0,260,565,44);
            Action refresh=delegate {
                bool clock=mode.SelectedIndex==1;
                foreach(var c in new Control[]{source,sourceLabel,timeLabel,interval}) c.Visible=!clock;
                foreach(var c in new Control[]{day,night,periods[0],periods[1],images[0],images[1],photos[0],photos[1]}) c.Visible=clock;
                int count=source.SelectedIndex==0?paths.Count(p=>favorites.Contains(p)):paths.Length;
                summary.Text=clock?L.T("Al activar se aplica la imagen de la franja actual. Los horarios se repiten a diario."):
                    count+L.T(" imágenes disponibles. El primer cambio se hará al terminar el intervalo. El orden es aleatorio, sin repetir la última foto si hay otra disponible.");
            };
            mode.SelectedIndexChanged+=delegate {refresh();};source.SelectedIndexChanged+=delegate {refresh();};refresh();
            add(UI.Sep(S(566)),0,308,566,1);
            var minimize=new Check(L.T("Minimizar a la bandeja mientras la rotación esté activa")) {Checked=plan.Tray};
            bool originalLogin=false,accessible=true;
            try { originalLogin=AtLogin(); } catch(Exception) { accessible=false; }
            var login=new Check(L.T("Iniciar en la bandeja al entrar en Windows")) {Checked=originalLogin,Enabled=accessible};
            add(minimize,0,321,550,32);add(login,0,356,550,32);
            var state=UI.Muted(rotationError??(plan.Enabled?L.T("Próximo cambio · ")+nextChange.ToString("dd/MM HH:mm"):L.T("La rotación está desactivada. Cerrar la aplicación detiene los cambios.")));
            state.AutoSize=false;add(state,0,398,565,42);
            var cancel=new Fancy {Text=L.T("Cancelar"),DialogResult=DialogResult.Cancel};
            var save=new Fancy {Text=L.T("Guardar"),Kind=Fancy.Kinds.Primary};
            add(cancel,288,449,130,46);add(save,423,449,143,46);
            d.CancelButton=cancel;d.AcceptButton=save;
            save.Click+=delegate {
                var r=new Rotation {Enabled=enabled.Checked,Clock=mode.SelectedIndex==1,OnlyFavorites=source.SelectedIndex==0,
                    Tray=minimize.Checked,Minutes=Rotation.Intervals[interval.SelectedIndex],
                    TargetId=target.SelectedIndex>0?mons[target.SelectedIndex-1].Id:target.SelectedIndex<0?plan.TargetId:"",
                    Day=day.Value.Hour*60+day.Value.Minute,Night=night.Value.Hour*60+night.Value.Minute,
                    DayPhoto=photos[0].SelectedIndex<0?"":paths[photos[0].SelectedIndex],
                    NightPhoto=photos[1].SelectedIndex<0?"":paths[photos[1].SelectedIndex]};
                if(r.Enabled && target.SelectedIndex<0) {state.Text=L.T("Elige una pantalla conectada.");return;}
                if(r.Enabled && r.Clock && r.Day==r.Night) {state.Text=L.T("Elige horas distintas.");return;}
                if(r.Enabled && r.Clock && (r.DayPhoto==""||r.NightPhoto=="")) {state.Text=L.T("Elige las dos fotos.");return;}
                if(r.Enabled && !r.Clock && RotationPool(r.OnlyFavorites).Length<2) {state.Text=L.T("Necesitas al menos dos imágenes para la rotación.");return;}
                try {
                    if(login.Checked!=originalLogin) Login(login.Checked);
                    try { r.Save(rotationFile); }
                    catch { if(login.Checked!=originalLogin) Login(originalLogin);throw; }
                    plan=r;ResetRotation();d.DialogResult=DialogResult.OK;
                } catch(Exception ex) {state.Text=ex.Message;}
            };
            UI.Restyle(d);d.ShowDialog(this);
        }
    }
}

