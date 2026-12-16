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
fn root() -> PathBuf {
    std::env::current_exe()
        .unwrap()
        .parent()
        .unwrap()
        .to_owned()
}
fn dir(name: &str) -> Res<PathBuf> {
    let path = root().join(name);
    fs::create_dir_all(&path).map_err(err)?;
    Ok(path)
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
fn source(name: &str) -> Res<PathBuf> {
    if !valid(name) {
        return Err("Archivo invÃ¡lido".into());
    }
    let p = dir("Fondos")?.join(name);
    if !p.symlink_metadata().map_err(err)?.is_file() {
        return Err("Archivo ausente".into());
    }
    Ok(p)
}
const MODELS: [&str; 4] = [
    "ultrasharp-4x",
    "remacri-4x",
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
    list.sort_by_key(|x| match x.as_str() {
        "Ocaso.jpg" => 0,
        "Boreal.jpg" => 1,
        "Bruma.jpg" => 2,
        _ => 3,
    });
    let models: Vec<_> = MODELS
        .into_iter()
        .filter(|m| {
            root().join("ncnn.dll").is_file()
                && ["param", "bin"]
                    .iter()
                    .all(|ext| root().join("modelos").join(format!("{m}.{ext}")).is_file())
        })
        .collect();
    let initial = fs::read_to_string(root().join("initial.txt")).unwrap_or_default();
    Ok(json!({"monitors":screens,"files":list,"models":models,"initial":initial,"scope":root()}))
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
            .ok_or("Nombre invÃ¡lido")?;
        if !valid(name) {
            return Err("Formato invÃ¡lido".into());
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
    let p = source(&file)?;
    fs::rename(p, dir("Archivadas")?.join(format!("{}-{file}", time()))).map_err(err)
}
#[tauri::command]
async fn thumb(file: String, width: u32) -> Res<(String, u32, u32)> {
    render::preview(&source(&file)?, width)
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
    let temp = out.with_file_name(format!("duo-{}.tmp", time()));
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
        if job.target < 0 { "Extendido" } else { "Duo" }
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
    Ok(Some(format!("{} Ã— {}", img.width(), img.height())))
}
#[tauri::command]
async fn apply(screens: Vec<Monitor>, job: Job) -> Res<()> {
    let actual = monitors()?;
    if actual != screens {
        return Err("CambiÃ³ la disposiciÃ³n de las pantallas. Vuelve a abrir Duo fondos.".into());
    }
    let src = source(&job.file)?;
    let mut entries = vec![];
    let folder = dir("Aplicados")?;
    for i in 0..actual.len() {
        if job.target >= 0 && i != job.target as usize {
            continue;
        }
        let img = render::frame(&src, &actual, &job, Some(i), None)?;
        let path = folder.join(format!("duo-{}-{i}.png", time()));
        png(&path, &img)?;
        let cached = folder.join(format!("duo-{}.png", fingerprint(&path)?));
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
fn upscale(file: String, model: String, cpu: bool, factor: u32) -> Res<String> {
    if !MODELS.contains(&model.as_str()) || !(2..=4).contains(&factor) {
        return Err("Modelo o escala invÃ¡lidos".into());
    }
    PROGRESS
        .compare_exchange(-1, 0, SeqCst, SeqCst)
        .map_err(|_| "Ocupado")?;
    let _busy = Working;
    CANCEL.store(false, SeqCst);
    let src = source(&file)?;
    let (w, h) = image::image_dimensions(&src).map_err(err)?;
    if w as u64 * h as u64 > 144_000_000 / u64::from(factor * factor) {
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
        w * factor,
        h * factor,
        time()
    );
    let dest = dir("Fondos")?.join(&name);
    let temp = dir("Trabajo")?.join(&name);
    let result = (|| {
        let mut c = Command::new(std::env::current_exe().map_err(err)?)
            .creation_flags(0x08000000)
            .current_dir(root())
            .arg("--ai")
            .arg(file)
            .arg(&name)
            .arg(model)
            .arg(if cpu { "cpu" } else { "auto" })
            .arg(factor.to_string())
            .stdout(Stdio::piped())
            .stderr(Stdio::piped())
            .spawn()
            .map_err(err)?;
        let stdout = c.stdout.take().unwrap();
        let stderr = c.stderr.take().unwrap();
        let log =
            std::thread::spawn(move || BufReader::new(stderr).lines().map_while(Result::ok).last());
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
        let last = log.join().ok().flatten();
        if CANCEL.load(SeqCst) {
            return Err("cancelled".into());
        }
        if !status.success() {
            return Err(last.unwrap_or_else(|| "Error de IA".into()));
        }
        fs::rename(&temp, &dest).map_err(err)?;
        Ok(name)
    })();
    let _ = fs::remove_file(temp);
    result
}
#[tauri::command]
async fn enhance(file: String, model: String, cpu: bool, factor: u32) -> Res<String> {
    tauri::async_runtime::spawn_blocking(move || upscale(file, model, cpu, factor))
        .await
        .map_err(err)?
}
const SETTINGS: &str = "ajustes.json";
/// Ajustes de la interfaz junto al ejecutable, para poder respaldarlos y moverlos con la app.
#[tauri::command]
fn load_settings() -> Res<Option<String>> {
    match fs::read_to_string(root().join(SETTINGS)) {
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
    let temp = root().join(format!("{SETTINGS}.tmp"));
    fs::write(&temp, text).map_err(err)?;
    fs::rename(&temp, root().join(SETTINGS)).map_err(err)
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
        let list: Vec<Value> = ai::inventory(&root().join("modelos"))
            .into_iter()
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
        return Err("Modelo invÃ¡lido".into());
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
            Err(text(&out.stderr)
                .lines()
                .last()
                .unwrap_or("Error de IA")
                .to_owned())
        }
    })
    .await
    .map_err(err)?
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
    // El proceso hijo de IA no debe pasar por la instancia Ãºnica ni abrir ventana.
    let args: Vec<String> = std::env::args().collect();
    match args.get(1).map(String::as_str) {
        Some("--ai") => std::process::exit(ai::child(&args[2..])),
        Some("--probe") => std::process::exit(ai::probe(&args[2..])),
        _ => {}
    }
    let tray_only = args.iter().any(|a| a == "--bandeja");
    tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app, _, _| {
            restore(app);
        }))
        .setup(move |app| {
            tauri::tray::TrayIconBuilder::new()
                .icon(app.default_window_icon().unwrap().clone())
                .tooltip("Duo fondos Â· Tauri")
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
        .on_window_event(|_, event| {
            if let tauri::WindowEvent::CloseRequested { api, .. } = event
                && PROGRESS.load(SeqCst) >= 0
            {
                CANCEL.store(true, SeqCst);
                api.prevent_close();
            }
        })
        .invoke_handler(tauri::generate_handler![
            studio,
            pick,
            archive,
            thumb,
            paint,
            export,
            apply,
            enhance,
            progress,
            minimize,
            load_settings,
            save_settings,
            autostart,
            displays,
            model_list,
            model_import,
            model_test
        ])
        .run(tauri::generate_context!())
        .expect("Duo fondos");
}
