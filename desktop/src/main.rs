#![windows_subsystem = "windows"]
mod render;
use render::{Job, Monitor};
use serde_json::{Value, json};
use std::{
    fs,
    io::{BufRead, BufReader, Write},
    os::windows::process::CommandExt,
    path::{Path, PathBuf},
    process::{Command, Stdio},
    sync::atomic::{AtomicBool, AtomicI32, Ordering::SeqCst},
    time::{Duration, SystemTime, UNIX_EPOCH},
};
use tauri::Manager;
type Res<T> = Result<T, String>;
fn err(e: impl std::fmt::Display) -> String {
    e.to_string()
}
/// Carpeta del programa: el .exe, `ncnn.dll` y los modelos que vengan con él.
fn root() -> PathBuf {
    std::env::current_exe()
        .unwrap()
        .parent()
        .unwrap()
        .to_owned()
}
/// Portable si junto al .exe hay `portable.txt`: entonces todo vive en esa carpeta.
fn portable() -> bool {
    root().join("portable.txt").is_file()
}
/// Datos del usuario. Instalada: `%LOCALAPPDATA%\dev.seamline.desktop` (el identificador de
/// `tauri.conf.json`), porque el programa se instala en `%LOCALAPPDATA%\Wallpaper Align` y su
/// desinstalador borra esa carpeta; la casilla «borrar datos» del desinstalador borra esta.
fn data() -> PathBuf {
    static DATA: std::sync::OnceLock<PathBuf> = std::sync::OnceLock::new();
    DATA.get_or_init(|| {
        if portable() || cfg!(test) {
            return root();
        }
        std::env::var_os("LOCALAPPDATA")
            .map(PathBuf::from)
            .unwrap_or_else(root)
            .join("dev.seamline.desktop")
    })
    .clone()
}
/// Biblioteca. Instalada: `Imágenes\Wallpaper Align`, a la vista del usuario y fuera del desinstalador.
fn library() -> PathBuf {
    static LIB: std::sync::OnceLock<PathBuf> = std::sync::OnceLock::new();
    LIB.get_or_init(|| {
        let lib = if portable() || cfg!(test) {
            root().join("Fondos")
        } else {
            let pics = pictures().unwrap_or_else(data);
            let lib = pics.join("Wallpaper Align");
            // La app se llamaba Seamline: su biblioteca pasa entera al nombre nuevo.
            let old = pics.join("Seamline");
            if !lib.exists() && old.is_dir() {
                let _ = fs::rename(&old, &lib);
            }
            lib
        };
        // Primera vez: la biblioteca nace con los fondos incluidos. Si el usuario los borra, no vuelven.
        if !lib.exists() && fs::create_dir_all(&lib).is_ok() {
            for e in fs::read_dir(root().join("Ejemplos"))
                .into_iter()
                .flatten()
                .flatten()
            {
                let _ = fs::copy(e.path(), lib.join(e.file_name()));
            }
        }
        lib
    })
    .clone()
}
/// Orden de los fondos incluidos en la biblioteca; los demás van después.
const SAMPLES: [&str; 12] = [
    "Ocaso.jpg",
    "Boreal.jpg",
    "Bruma.jpg",
    "Puente.jpg",
    "Fiordo.jpg",
    "Aurora.jpg",
    "Hilo.jpg",
    "Bosque.jpg",
    "Dunas.jpg",
    "Lago.jpg",
    "Horizonte.jpg",
    "Eclipse.jpg",
];
fn pictures() -> Option<PathBuf> {
    use windows::Win32::UI::Shell::{FOLDERID_Pictures, KF_FLAG_DEFAULT, SHGetKnownFolderPath};
    unsafe {
        let p = SHGetKnownFolderPath(&FOLDERID_Pictures, KF_FLAG_DEFAULT, None).ok()?;
        let path = p.to_string().ok().map(PathBuf::from);
        windows::Win32::System::Com::CoTaskMemFree(Some(p.0 as _));
        path
    }
}
fn dir(name: &str) -> Res<PathBuf> {
    let path = match name {
        "Fondos" => library(),
        "Archivadas" => library().join("Archivadas"),
        #[cfg(feature = "store")]
        "Aplicados" => library().join("Aplicados"),
        _ => data().join(name),
    };
    fs::create_dir_all(&path).map_err(err)?;
    Ok(path)
}
/// Mueve `from` a `to`. Si están en discos distintos (Imágenes en D: u OneDrive), copia a un
/// temporal junto a `to` y lo renombra, para que la biblioteca nunca vea un archivo a medias.
fn publish(from: &Path, to: &Path) -> Res<()> {
    if fs::rename(from, to).is_ok() {
        return Ok(());
    }
    let part = to.with_extension("part");
    let copied = fs::copy(from, &part).and_then(|_| fs::rename(&part, to));
    if copied.is_err() {
        let _ = fs::remove_file(&part);
    }
    copied.map_err(err)?;
    let _ = fs::remove_file(from);
    Ok(())
}
/// Carpeta de un modelo: primero los importados (datos) y luego los que trae el programa.
fn models_for(model: &str) -> PathBuf {
    let own = data().join("modelos");
    if own.join(format!("{model}.param")).is_file() {
        own
    } else {
        root().join("modelos")
    }
}
fn time() -> u128 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_nanos()
}
mod ai;
mod startup;
mod wallpaper;
use wallpaper::monitors;
fn fingerprint(p: &Path) -> Res<String> {
    use sha2::{Digest, Sha256};
    let mut hasher = Sha256::new();
    use std::{fmt::Write, io::Read};
    let mut f = fs::File::open(p).map_err(err)?;
    let mut buf = [0; 32768];
    loop {
        let n = f.read(&mut buf).map_err(err)?;
        if n == 0 {
            break;
        }
        hasher.update(&buf[..n]);
    }
    let mut hex = String::with_capacity(64);
    for byte in hasher.finalize() {
        write!(hex, "{byte:02X}").unwrap();
    }
    Ok(hex)
}
fn valid(name: &str) -> bool {
    let p = Path::new(name);
    !name.contains(['/', '\\', ':', '\0'])
        && !name.starts_with('.')
        && p.file_name().and_then(|v| v.to_str()) == Some(name)
        && matches!(
            p.extension()
                .and_then(|s| s.to_str())
                .unwrap_or("")
                .to_lowercase()
                .as_str(),
            "jpg" | "jpeg" | "png" | "bmp" | "webp"
        )
}
/// Nombre reservado para la imagen de diagnóstico: Windows no admite «:» en un nombre de archivo.
const TEST: &str = ":prueba";
fn source(name: &str) -> Res<PathBuf> {
    if name == TEST {
        return test_pattern();
    }
    if !valid(name) {
        return Err("Archivo inválido".into());
    }
    let p = dir("Fondos")?.join(name);
    if !p.symlink_metadata().map_err(err)?.is_file() {
        return Err("Archivo ausente".into());
    }
    Ok(p)
}
/// El primero disponible es el predeterminado.
const MODELS: [&str; 4] = [
    "nomos8ksc-4x",
    "realesrgan-4x",
    "digital-art-4x",
    "upscayl-lite-4x",
];
#[tauri::command]
fn studio() -> Res<Value> {
    let screens = monitors()?;
    let mut list: Vec<String> = fs::read_dir(dir("Fondos")?)
        .map_err(err)?
        .flatten()
        .filter_map(|e| e.file_name().into_string().ok())
        .filter(|v| valid(v))
        .collect();
    list.sort_by_key(|x| SAMPLES.iter().position(|s| s == x).unwrap_or(SAMPLES.len()));
    let models: Vec<_> = MODELS
        .into_iter()
        .filter(|m| {
            root().join("ncnn.dll").is_file()
                && ["param", "bin"]
                    .iter()
                    .all(|ext| models_for(m).join(format!("{m}.{ext}")).is_file())
        })
        .collect();
    let initial = fs::read_to_string(data().join("initial.txt")).unwrap_or_default();
    Ok(
        json!({"monitors":screens,"files":list,"models":models,"initial":initial,"scope":data(),"version":env!("CARGO_PKG_VERSION"),"store":cfg!(feature = "store")}),
    )
}
#[tauri::command]
async fn pick() -> Res<Vec<String>> {
    let paths = rfd::FileDialog::new()
        .add_filter("Images", &["jpg", "jpeg", "png", "webp", "bmp"])
        .pick_files()
        .unwrap_or_default();
    let mut added = vec![];
    for path in paths {
        let name = path
            .file_name()
            .and_then(|s| s.to_str())
            .ok_or("Nombre inválido")?;
        if !valid(name) {
            return Err("Formato inválido".into());
        }
        render::preview(&path, 64)?;
        let mut to = dir("Fondos")?.join(name);
        if to.exists() {
            if fs::canonicalize(&path).ok() == fs::canonicalize(&to).ok() {
                added.push(name.to_owned());
                continue;
            }
            to.set_file_name(format!("{}-{name}", time()));
        }
        let mut input = fs::File::open(&path).map_err(err)?;
        let mut output = fs::File::create_new(&to).map_err(err)?;
        if let Err(e) = std::io::copy(&mut input, &mut output) {
            drop(output);
            let _ = fs::remove_file(to);
            return Err(err(e));
        }
        added.push(to.file_name().unwrap().to_string_lossy().into_owned());
    }
    Ok(added)
}
#[tauri::command]
fn archive(file: String) -> Res<()> {
    if file == TEST {
        return Err("Archivo inválido".into());
    }
    let p = source(&file)?;
    fs::rename(p, dir("Archivadas")?.join(format!("{}-{file}", time()))).map_err(err)
}
/// Envía la foto a la papelera de Windows, de donde se puede recuperar.
#[tauri::command]
fn trash(file: String) -> Res<()> {
    use std::os::windows::ffi::OsStrExt;
    use windows::Win32::UI::Shell::{
        FO_DELETE, FOF_ALLOWUNDO, FOF_NOCONFIRMATION, FOF_NOERRORUI, FOF_SILENT, SHFILEOPSTRUCTW,
        SHFileOperationW,
    };
    if file == TEST {
        return Err("Archivo inválido".into());
    }
    let p = source(&file)?;
    // pFrom es una lista terminada en doble nulo.
    let from: Vec<u16> = p.as_os_str().encode_wide().chain([0, 0]).collect();
    let mut op = SHFILEOPSTRUCTW {
        wFunc: FO_DELETE,
        pFrom: windows::core::PCWSTR(from.as_ptr()),
        fFlags: (FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT).0 as u16,
        ..Default::default()
    };
    let code = unsafe { SHFileOperationW(&mut op) };
    if code != 0 || op.fAnyOperationsAborted.as_bool() || p.exists() {
        return Err(format!("No se pudo enviar a la papelera ({code})"));
    }
    Ok(())
}
/// Diagonales para alinear las pantallas, escala de grises y espectro para comparar brillo, saturación y color.
/// Se genera una vez en Recursos; cambia el número del nombre si cambia el dibujo.
fn test_pattern() -> Res<PathBuf> {
    let p = dir("Recursos")?.join("prueba-1.png");
    if !p.is_file() {
        png(&p, &pattern(7680, 2880))?;
    }
    Ok(p)
}
fn pattern(w: u32, h: u32) -> image::RgbImage {
    const LINES: [(f32, [u8; 3]); 6] = [
        (45.0, [255, 80, 80]),
        (-45.0, [80, 220, 120]),
        (30.0, [90, 160, 255]),
        (-30.0, [255, 210, 60]),
        (60.0, [80, 220, 120]),
        (-60.0, [255, 80, 80]),
    ];
    let dirs = LINES.map(|(a, c)| (a.to_radians().sin_cos(), c));
    image::RgbImage::from_fn(w, h, |x, y| {
        let v = y as f32 / h as f32;
        let u = x as f32 / w as f32;
        if (0.10..0.20).contains(&v) {
            // 16 pasos de gris: con buen brillo se distinguen todos, también los dos más oscuros.
            let g = ((u * 16.0).floor().min(15.0) * 17.0) as u8;
            return image::Rgb([g; 3]);
        }
        if (0.80..0.88).contains(&v) {
            return image::Rgb(hue(u * 360.0));
        }
        if (0.88..0.94).contains(&v) {
            return image::Rgb([(u * 255.0) as u8; 3]);
        }
        if y.abs_diff(h / 2) < 4 {
            return image::Rgb([255; 3]);
        }
        let (fx, fy) = (x as f32, y as f32);
        for ((sin, cos), c) in dirs {
            if (fy * cos - fx * sin).rem_euclid(900.0) < 10.0 {
                return image::Rgb(c);
            }
        }
        if x % 160 < 2 || y % 160 < 2 {
            image::Rgb([45, 50, 65])
        } else {
            image::Rgb([18, 20, 28])
        }
    })
}
fn hue(deg: f32) -> [u8; 3] {
    let f = |n: f32| {
        let k = (n + deg / 60.0) % 6.0;
        ((1.0 - (k.min(4.0 - k).clamp(0.0, 1.0))) * 255.0) as u8
    };
    [f(5.0), f(3.0), f(1.0)]
}
#[tauri::command]
async fn thumb(file: String, width: u32) -> Res<(String, u32, u32)> {
    render::preview(&source(&file)?, width)
}
/// Píxeles que necesita la foto para cubrir el destino sin ampliarse: Mejorar elige la escala con esto.
#[tauri::command]
fn canvas(screens: Vec<Monitor>, job: Job) -> Res<(i32, i32)> {
    render::canvas(&screens, &job)
}
#[tauri::command]
async fn paint(screens: Vec<Monitor>, job: Job, index: usize, width: u32) -> Res<String> {
    let rgb = render::frame(
        &source(&job.file)?,
        &screens,
        &job,
        Some(index),
        Some(width.min(2048)),
    )?;
    render::data_url(&rgb)
}
fn png(out: &Path, img: &image::RgbImage) -> Res<()> {
    let temp = out.with_file_name(format!("seamline-{}.tmp", time()));
    let file = fs::File::create_new(&temp).map_err(err)?;
    let result = (|| {
        let mut writer = std::io::BufWriter::new(file);
        image::ImageEncoder::write_image(
            image::codecs::png::PngEncoder::new(&mut writer),
            img.as_raw(),
            img.width(),
            img.height(),
            image::ExtendedColorType::Rgb8,
        )
        .map_err(err)?;
        writer.flush().map_err(err)?;
        drop(writer);
        fs::rename(&temp, out).map_err(err)
    })();
    if result.is_err() {
        let _ = fs::remove_file(temp);
    }
    result
}
#[tauri::command]
async fn export(screens: Vec<Monitor>, job: Job) -> Res<Option<String>> {
    let path = source(&job.file)?;
    let name = format!(
        "{} - {}.png",
        path.file_stem().unwrap().to_string_lossy(),
        if job.target < 0 {
            "Extendido"
        } else {
            "Wallpaper Align"
        }
    );
    let Some(mut out) = rfd::FileDialog::new()
        .set_file_name(name)
        .add_filter("PNG", &["png"])
        .save_file()
    else {
        return Ok(None);
    };
    if out.extension().is_none() {
        out.set_extension("png");
        if out.exists() {
            return Err("El archivo ya existe.".into());
        }
    }
    if !out
        .extension()
        .is_some_and(|e| e.eq_ignore_ascii_case("png"))
        || (out.exists()
            && fs::canonicalize(&path).map_err(err)? == fs::canonicalize(&out).map_err(err)?)
    {
        return Err("Elige otro nombre PNG.".into());
    }
    let img = render::frame(&path, &screens, &job, None, None)?;
    png(&out, &img)?;
    Ok(Some(format!("{} × {}", img.width(), img.height())))
}
#[tauri::command]
async fn apply(screens: Vec<Monitor>, job: Job) -> Res<()> {
    let actual = monitors()?;
    if actual != screens {
        return Err(
            "Cambió la disposición de las pantallas. Vuelve a abrir Wallpaper Align.".into(),
        );
    }
    let src = source(&job.file)?;
    let mut entries = vec![];
    let folder = dir("Aplicados")?;
    for i in 0..actual.len() {
        if job.target >= 0 && i != job.target as usize {
            continue;
        }
        let img = render::frame(&src, &actual, &job, Some(i), None)?;
        let path = folder.join(format!("seamline-{}-{i}.png", time()));
        png(&path, &img)?;
        let cached = folder.join(format!("seamline-{}.png", fingerprint(&path)?));
        if cached.exists() {
            fs::remove_file(path).map_err(err)?;
        } else {
            fs::rename(path, &cached).map_err(err)?;
        }
        entries.push((i, cached));
    }
    wallpaper::apply(&actual, &entries)
}
static PROGRESS: AtomicI32 = AtomicI32::new(-1);
static CANCEL: AtomicBool = AtomicBool::new(false);
struct Working;
impl Drop for Working {
    fn drop(&mut self) {
        PROGRESS.store(-1, SeqCst);
    }
}
#[tauri::command]
fn progress(cancel: bool) -> i32 {
    if cancel {
        CANCEL.store(true, SeqCst)
    }
    PROGRESS.load(SeqCst)
}
/// Última línea de stderr que no sea la lista de GPUs que imprime ncnn («[0 NVIDIA…]»).
fn last_error(text: &str) -> Option<String> {
    text.lines()
        .map(str::trim)
        .rfind(|l| !l.is_empty() && !l.starts_with('['))
        .map(str::to_owned)
}
fn upscale(file: String, model: String, cpu: bool, factor: f64) -> Res<String> {
    if file == TEST {
        return Err("La imagen de prueba no se mejora".into());
    }
    if !MODELS.contains(&model.as_str()) || !(factor > 1.0 && factor <= 4.0) {
        return Err("Modelo o escala inválidos".into());
    }
    PROGRESS
        .compare_exchange(-1, 0, SeqCst, SeqCst)
        .map_err(|_| "Ocupado")?;
    let _busy = Working;
    CANCEL.store(false, SeqCst);
    let src = source(&file)?;
    let (w, h) = render::size(&src)?;
    // Los bloques se arman al entero superior antes de reducir: ese es el tamaño que ocupa memoria.
    let whole = factor.ceil() as u64;
    if w as u64 * h as u64 > 144_000_000 / (whole * whole) {
        return Err("La salida supera 144 MP.".into());
    }
    let name = format!(
        "{} (IA {} {}x{} {}).png",
        src.file_stem()
            .unwrap()
            .to_string_lossy()
            .chars()
            .take(80)
            .collect::<String>(),
        model,
        ai::scaled(w, h, factor).0,
        ai::scaled(w, h, factor).1,
        time()
    );
    let dest = dir("Fondos")?.join(&name);
    let temp = dir("Trabajo")?.join(&name);
    let run = |cpu: bool| -> Res<String> {
        let mut c = Command::new(std::env::current_exe().map_err(err)?)
            .creation_flags(0x08000000)
            .current_dir(root())
            .arg("--ai")
            .arg(&file)
            .arg(&name)
            .arg(&model)
            .arg(if cpu { "cpu" } else { "auto" })
            .arg(factor.to_string())
            .stdout(Stdio::piped())
            .stderr(Stdio::piped())
            .spawn()
            .map_err(err)?;
        let stdout = c.stdout.take().unwrap();
        let stderr = c.stderr.take().unwrap();
        let log = std::thread::spawn(move || std::io::read_to_string(stderr).ok());
        let reader = std::thread::spawn(move || {
            for line in BufReader::new(stdout).lines().map_while(Result::ok) {
                if let Ok(n) = line.parse::<i32>() {
                    PROGRESS.store(n.clamp(0, 100), SeqCst);
                }
            }
        });
        let status = loop {
            if CANCEL.load(SeqCst) {
                let _ = c.kill();
            }
            if let Some(status) = c.try_wait().map_err(err)? {
                break status;
            }
            std::thread::sleep(Duration::from_millis(80));
        };
        let _ = reader.join();
        let last = log.join().ok().flatten().as_deref().and_then(last_error);
        if CANCEL.load(SeqCst) {
            return Err("cancelled".into());
        }
        if !status.success() {
            return Err(last.unwrap_or_else(|| "Error de IA".into()));
        }
        publish(&temp, &dest)?;
        Ok(name.clone())
    };
    let mut result = run(cpu);
    // Si la GPU falla (controlador, memoria de video), se reintenta una vez en el procesador.
    if !cpu && result.as_ref().is_err_and(|e| e != "cancelled") {
        PROGRESS.store(0, SeqCst);
        result = run(true);
    }
    let _ = fs::remove_file(temp);
    result
}
#[tauri::command]
async fn enhance(file: String, model: String, cpu: bool, factor: f64) -> Res<String> {
    tauri::async_runtime::spawn_blocking(move || upscale(file, model, cpu, factor))
        .await
        .map_err(err)?
}
const SETTINGS: &str = "ajustes.json";
/// Ajustes de la interfaz junto al ejecutable, para poder respaldarlos y moverlos con la app.
#[tauri::command]
fn load_settings() -> Res<Option<String>> {
    match fs::read_to_string(data().join(SETTINGS)) {
        Ok(text) => Ok(Some(text)),
        Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(None),
        Err(e) => Err(err(e)),
    }
}
#[tauri::command]
fn save_settings(text: String) -> Res<()> {
    if text.len() > 16 << 20 {
        return Err("Ajustes demasiado grandes".into());
    }
    serde_json::from_str::<serde_json::Map<String, Value>>(&text).map_err(err)?;
    fs::create_dir_all(data()).map_err(err)?;
    let temp = data().join(format!("{SETTINGS}.tmp"));
    fs::write(&temp, text).map_err(err)?;
    fs::rename(&temp, data().join(SETTINGS)).map_err(err)
}
#[tauri::command]
fn autostart(on: Option<bool>) -> Res<bool> {
    if let Some(on) = on {
        startup::set(startup::RUN, startup::NAME, on)?;
    }
    Ok(startup::enabled(startup::RUN, startup::NAME))
}
#[tauri::command]
async fn displays() -> Res<Vec<Monitor>> {
    tauri::async_runtime::spawn_blocking(monitors)
        .await
        .map_err(err)?
}
#[tauri::command]
async fn model_list() -> Res<Value> {
    tauri::async_runtime::spawn_blocking(|| {
        // Por modelo, el estado mejor entre los importados y los que trae el programa.
        let own = ai::inventory(&data().join("modelos"));
        let bundled = ai::inventory(&root().join("modelos"));
        let list: Vec<Value> = own
            .into_iter()
            .zip(bundled)
            .map(|(a, b)| if a.1 == "ok" || b.1 != "ok" { a } else { b })
            .map(|(name, state, bytes)| json!({"name":name,"state":state,"bytes":bytes}))
            .collect();
        json!({"engine":root().join("ncnn.dll").is_file(),"models":list})
    })
    .await
    .map_err(err)
}
#[tauri::command]
async fn model_import() -> Res<Option<String>> {
    let Some(param) = rfd::FileDialog::new()
        .add_filter("ncnn", &["param"])
        .pick_file()
    else {
        return Ok(None);
    };
    tauri::async_runtime::spawn_blocking(move || {
        let name = ai::identify(&param)?;
        let folder = dir("modelos")?;
        for ext in ["param", "bin"] {
            let temp = folder.join(format!("{name}.{ext}.tmp"));
            let copied = fs::copy(param.with_extension(ext), &temp)
                .and_then(|_| fs::rename(&temp, folder.join(format!("{name}.{ext}"))));
            if let Err(e) = copied {
                let _ = fs::remove_file(temp);
                return Err(err(e));
            }
        }
        ai::verified(&folder, name)?;
        Ok(Some(name.to_owned()))
    })
    .await
    .map_err(err)?
}
#[tauri::command]
async fn model_test(model: String, cpu: bool) -> Res<String> {
    if !MODELS.contains(&model.as_str()) {
        return Err("Modelo inválido".into());
    }
    tauri::async_runtime::spawn_blocking(move || {
        let out = Command::new(std::env::current_exe().map_err(err)?)
            .creation_flags(0x08000000)
            .current_dir(root())
            .args(["--probe", &model, if cpu { "cpu" } else { "auto" }])
            .output()
            .map_err(err)?;
        let text = |b: &[u8]| String::from_utf8_lossy(b).trim().to_owned();
        if out.status.success() {
            Ok(text(&out.stdout))
        } else {
            Err(last_error(&String::from_utf8_lossy(&out.stderr))
                .unwrap_or_else(|| "Error de IA".into()))
        }
    })
    .await
    .map_err(err)?
}
/// Sitios a los que la interfaz puede mandar al navegador.
#[cfg(not(feature = "store"))]
const LINKS: [&str; 5] = [
    "https://github.com/kerfworks/wallpaper-align/releases",
    "https://ko-fi.com/",
    "https://github.com/sponsors/",
    "https://www.paypal.com/",
    "https://paypal.me/",
];
#[cfg(feature = "store")]
const LINKS: [&str; 1] = ["https://github.com/kerfworks/wallpaper-align"];
fn allowed(url: &str) -> bool {
    url.len() < 300
        && LINKS.iter().any(|p| url.starts_with(p))
        && url
            .chars()
            .all(|c| c.is_ascii_graphic() && !"\"'<>^`{|}".contains(c))
}
#[tauri::command]
fn open_link(url: String) -> Res<()> {
    if !allowed(&url) {
        return Err("Enlace no permitido".into());
    }
    // explorer abre la URL en el navegador predeterminado, sin pasar por una consola.
    Command::new("explorer")
        .arg(&url)
        .spawn()
        .map(drop)
        .map_err(err)
}
/// Lee latest.json de la última versión en GitHub; la firma se comprueba con la clave pública de tauri.conf.json.
#[cfg(feature = "updater")]
#[tauri::command]
async fn check_update(app: tauri::AppHandle) -> Res<Option<Value>> {
    use tauri_plugin_updater::UpdaterExt;
    let update = app.updater().map_err(err)?.check().await.map_err(err)?;
    Ok(update.map(|u| json!({"version":u.version,"notes":u.body,"portable":portable()})))
}
#[cfg(not(feature = "updater"))]
#[tauri::command]
async fn check_update() -> Res<Option<Value>> {
    Ok(None)
}
/// Solo la versión instalada: la portable no tiene instalador que reemplazar y abre la página de descarga.
#[cfg(feature = "updater")]
#[tauri::command]
async fn install_update(app: tauri::AppHandle) -> Res<()> {
    use tauri_plugin_updater::UpdaterExt;
    if portable() {
        return Err("La versión portable se actualiza descargándola de nuevo".into());
    }
    let Some(update) = app.updater().map_err(err)?.check().await.map_err(err)? else {
        return Ok(());
    };
    update
        .download_and_install(|_, _| {}, || {})
        .await
        .map_err(err)?;
    app.restart()
}
#[cfg(not(feature = "updater"))]
#[tauri::command]
async fn install_update() -> Res<()> {
    Err("Las actualizaciones las gestiona Microsoft Store".into())
}
#[tauri::command]
fn quit(app: tauri::AppHandle) {
    app.exit(0)
}
#[tauri::command]
fn minimize(window: tauri::WebviewWindow) -> Res<()> {
    window.hide().map_err(err)
}
fn restore(app: &tauri::AppHandle) {
    if let Some(w) = app.get_webview_window("main") {
        let _ = w.show();
        let _ = w.unminimize();
        let _ = w.set_focus();
    }
}
fn main() {
    // El proceso hijo de IA no debe pasar por la instancia única ni abrir ventana.
    let args: Vec<String> = std::env::args().collect();
    match args.get(1).map(String::as_str) {
        Some("--ai") => std::process::exit(ai::child(&args[2..])),
        Some("--probe") => std::process::exit(ai::probe(&args[2..])),
        _ => {}
    }
    startup::migrate_legacy();
    #[cfg(feature = "store")]
    let tray_only = args.iter().any(|a| a == "--bandeja") || startup::launched_by_startup_task();
    #[cfg(not(feature = "store"))]
    let tray_only = args.iter().any(|a| a == "--bandeja");
    let builder =
        tauri::Builder::default().plugin(tauri_plugin_single_instance::init(|app, _, _| {
            restore(app);
        }));
    #[cfg(feature = "updater")]
    let builder = builder.plugin(tauri_plugin_updater::Builder::new().build());
    builder
        .setup(move |app| {
            tauri::tray::TrayIconBuilder::new()
                .icon(app.default_window_icon().unwrap().clone())
                .tooltip("Wallpaper Align")
                .on_tray_icon_event(|tray, event| {
                    if let tauri::tray::TrayIconEvent::Click {
                        button_state: tauri::tray::MouseButtonState::Up,
                        ..
                    } = event
                    {
                        restore(tray.app_handle());
                    }
                })
                .build(app)?;
            // La ventana nace oculta: con --bandeja (inicio con Windows) se queda en la bandeja.
            if !tray_only && let Some(w) = app.get_webview_window("main") {
                w.show()?;
            }
            Ok(())
        })
        .on_window_event(|window, event| {
            if let tauri::WindowEvent::CloseRequested { api, .. } = event {
                api.prevent_close();
                if PROGRESS.load(SeqCst) >= 0 {
                    CANCEL.store(true, SeqCst);
                    return;
                }
                // La interfaz pregunta si salir o quedar en la bandeja; si no se puede preguntar, sale.
                let asked = window
                    .app_handle()
                    .get_webview_window("main")
                    .is_some_and(|w| w.eval("askClose()").is_ok());
                if !asked {
                    window.app_handle().exit(0);
                }
            }
        })
        .invoke_handler(tauri::generate_handler![
            open_link,
            check_update,
            install_update,
            studio,
            pick,
            archive,
            trash,
            thumb,
            paint,
            canvas,
            export,
            apply,
            enhance,
            progress,
            minimize,
            quit,
            load_settings,
            save_settings,
            autostart,
            displays,
            model_list,
            model_import,
            model_test
        ])
        .run(tauri::generate_context!())
        .expect("Wallpaper Align");
}
#[cfg(test)]
mod tests {
    use super::allowed;
    use serde_json::Value;
    use std::collections::BTreeSet;
    use std::path::Path;

    #[cfg(not(feature = "store"))]
    #[test]
    fn links_are_limited() {
        assert!(allowed("https://ko-fi.com/seamline"));
        assert!(allowed("https://github.com/sponsors/alguien"));
        assert!(allowed(
            "https://github.com/kerfworks/wallpaper-align/releases/latest"
        ));
        assert!(!allowed("https://github.com/otro/repo/releases"));
        assert!(!allowed("https://ko-fi.com.malo.com/x"));
        assert!(!allowed("http://ko-fi.com/seamline"));
        assert!(!allowed("https://ko-fi.com/a\" & calc"));
        assert!(!allowed("file:///C:/Windows/System32/calc.exe"));
    }

    #[cfg(feature = "store")]
    #[test]
    fn store_links_exclude_donations() {
        assert!(allowed("https://github.com/kerfworks/wallpaper-align"));
        assert!(!allowed("https://ko-fi.com/seamline"));
        assert!(!allowed("https://github.com/sponsors/alguien"));
        assert!(!allowed("https://www.paypal.com/donate"));
        assert!(!allowed("https://github.com/otro/repo"));
    }

    #[cfg(feature = "store")]
    #[test]
    fn aplicados_dir_avoids_appdata_in_store() {
        let aplicados = super::dir("Aplicados").expect("aplicados dir");
        assert!(
            aplicados.starts_with(super::library()),
            "Aplicados must live inside library() in Store build: {aplicados:?}"
        );
    }

    #[test]
    fn translations_are_in_sync() {
        let ui_dir = Path::new(env!("CARGO_MANIFEST_DIR")).join("../ui");
        let lang_js = std::fs::read_to_string(ui_dir.join("lang.js")).expect("read ui/lang.js");
        let start = lang_js.find('{').expect("translations object start");
        let end = lang_js.rfind('}').expect("translations object end");
        let parsed: Value =
            serde_json::from_str(&lang_js[start..=end]).expect("valid JSON in ui/lang.js");
        let langs = parsed.as_object().expect("top-level object");

        let es = langs
            .get("es")
            .and_then(Value::as_object)
            .expect("es translations");
        assert!(!es.is_empty(), "es translations must not be empty");
        assert!(
            langs
                .get("en")
                .and_then(Value::as_object)
                .is_some_and(|m| !m.is_empty()),
            "en translations must exist and not be empty"
        );

        let expected: BTreeSet<&str> = es.keys().map(String::as_str).collect();
        for (code, entries) in langs {
            let map = entries
                .as_object()
                .unwrap_or_else(|| panic!("language {code} must be an object"));
            let actual: BTreeSet<&str> = map.keys().map(String::as_str).collect();
            let missing: Vec<_> = expected.difference(&actual).copied().collect();
            let extra: Vec<_> = actual.difference(&expected).copied().collect();
            assert!(
                missing.is_empty() && extra.is_empty(),
                "language {code} out of sync with es (missing: {missing:?}, extra: {extra:?})"
            );
            for (k, v) in map {
                let text = v
                    .as_str()
                    .unwrap_or_else(|| panic!("{code}.{k} must be a string"));
                assert!(!text.trim().is_empty(), "{code}.{k} must not be empty");
            }
        }

        let app_js = std::fs::read_to_string(ui_dir.join("app.js")).expect("read ui/app.js");
        let line = app_js
            .lines()
            .find(|l| l.starts_with("const languageNames="))
            .expect("languageNames declaration in ui/app.js");
        let mut app_codes = BTreeSet::new();
        let mut rest = line;
        while let Some(pos) = rest.find("['") {
            let after = &rest[pos + 2..];
            if let Some(end_code) = after.find('\'') {
                app_codes.insert(&after[..end_code]);
                rest = &after[end_code + 1..];
            } else {
                break;
            }
        }
        let lang_codes: BTreeSet<&str> = langs.keys().map(String::as_str).collect();
        assert_eq!(
            app_codes, lang_codes,
            "ui/app.js languageNames codes must match ui/lang.js keys"
        );
    }
}
