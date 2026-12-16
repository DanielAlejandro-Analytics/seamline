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
fn child(cmd: &str) -> Command {
    let mut c = Command::new(root().join("DuoBridge.exe"));
    c.creation_flags(0x08000000).current_dir(root()).arg(cmd);
    c
}
fn monitors() -> Res<Vec<Monitor>> {
    let out = child("monitors").output().map_err(err)?;
    if !out.status.success() {
        return Err(String::from_utf8_lossy(&out.stderr).into_owned());
    }
    let m: Vec<Monitor> = serde_json::from_slice(&out.stdout).map_err(err)?;
    if m.is_empty() {
        return Err("No hay pantallas".into());
    }
    Ok(m)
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
        return Err("Archivo inválido".into());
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
    Ok(Some(format!("{} × {}", img.width(), img.height())))
}
#[tauri::command]
async fn apply(screens: Vec<Monitor>, job: Job) -> Res<()> {
    let actual = monitors()?;
    if serde_json::to_value(&actual).map_err(err)? != serde_json::to_value(&screens).map_err(err)? {
        return Err("Cambió la disposición de las pantallas. Vuelve a abrir Duo fondos.".into());
    }
    let src = source(&job.file)?;
    let mut entries = vec![];
    let folder = dir("Aplicados")?;
    for (i, m) in actual.iter().enumerate() {
        if job.target >= 0 && i != job.target as usize {
            continue;
        }
        let img = render::frame(&src, &actual, &job, Some(i), None)?;
        let path = folder.join(format!("duo-{}-{i}.png", time()));
        png(&path, &img)?;
        let mut entry = json!(m);
        entry["path"] = json!(path);
        entries.push(entry)
    }
    let mut c = child("apply")
        .stdin(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()
        .map_err(err)?;
    c.stdin
        .take()
        .unwrap()
        .write_all(&serde_json::to_vec(&entries).map_err(err)?)
        .map_err(err)?;
    let out = c.wait_with_output().map_err(err)?;
    if !out.status.success() {
        return Err(String::from_utf8_lossy(&out.stderr).into_owned());
    }
    Ok(())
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
        return Err("Modelo o escala inválidos".into());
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
    let temp = dir("Trabajo")?.join(format!("{}.png", time()));
    let result = (|| {
        // El asistente recibe el mismo original orientado que el visor.
        render::load(&src)?.save(&temp).map_err(err)?;
        if CANCEL.load(SeqCst) {
            return Err("cancelled".into());
        }
        let mut c = child("enhance")
            .arg(&temp)
            .arg(&dest)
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
            let _ = fs::remove_file(&dest);
            return Err("cancelled".into());
        }
        if !status.success() {
            return Err(last.unwrap_or_else(|| "Error de IA".into()));
        }
        Ok(name)
    })();
    let _ = fs::remove_file(temp);
    if result.is_err() {
        let _ = fs::remove_file(dest.with_extension("png.tmp"));
    }
    result
}
#[tauri::command]
async fn enhance(file: String, model: String, cpu: bool, factor: u32) -> Res<String> {
    tauri::async_runtime::spawn_blocking(move || upscale(file, model, cpu, factor))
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
    tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app, _, _| {
            restore(app);
        }))
        .setup(|app| {
            tauri::tray::TrayIconBuilder::new()
                .icon(app.default_window_icon().unwrap().clone())
                .tooltip("Duo fondos · Tauri")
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
            studio, pick, archive, thumb, paint, export, apply, enhance, progress, minimize
        ])
        .run(tauri::generate_context!())
        .expect("Duo fondos");
}
