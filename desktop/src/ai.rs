//! Mejora con IA (Real-ESRGAN sobre ncnn + Vulkan) en un proceso hijo `--ai`.
//! Un fallo del controlador o una cancelación (kill) no cierran la interfaz.
//! Misma receta que la 2.8: bloques con margen replicado, resultado ×S reducido al factor pedido.
//! Una escala con decimales se hace en dos pasos: bloques al entero superior y una sola reducción final
//! de la imagen entera, para que no aparezcan uniones de medio píxel entre bloques.
use super::{Res, dir, err, fingerprint, models_for, root, source, valid};
use image::{RgbImage, imageops};
use std::{
    ffi::{CString, c_void},
    io::Write,
    path::Path,
};
use windows::{
    Win32::System::LibraryLoader::{GetProcAddress, LoadLibraryW},
    core::{HSTRING, PCSTR},
};

type P = *mut c_void;
const PIXEL_RGB: i32 = 1;
const PAD: u32 = 10; // margen por bloque para que no se noten las uniones (igual que Real-ESRGAN)

/// Modelos verificados (SHA-256 de .param y .bin), todos con licencia que permite redistribuir (BSD-3 y CC BY 4.0).
/// Remacri y UltraSharp (CC BY-NC-SA 4.0) se quitaron: no son compatibles con pedir donaciones.
/// nomos8ksc y realesrgan comparten .param (misma red RRDB): se distinguen por el .bin.
const CATALOG: [(&str, &str, &str); 4] = [
    (
        "nomos8ksc-4x",
        "35330ECECCEA33B6C397A72548E788D5D53BECEE4734C50B7FADA36E89F10A86",
        "DA16E3880D87B177B7C6B659BBD880F8A101B868EB9EBC08D69EAA6D3EDC4517",
    ),
    (
        "realesrgan-4x",
        "35330ECECCEA33B6C397A72548E788D5D53BECEE4734C50B7FADA36E89F10A86",
        "713EE713B0353AFAA27976F0563A64A5043BD70B9BD8936C2E26E25EBCDBCDDF",
    ),
    (
        "digital-art-4x",
        "2B8FB6E0AE4D2D85704CA08C119A2F5EA40ADD4F2ECD512EB7F4CD44B6127ED4",
        "FE01C269CFD10CDEF8E018AB66EBE750CF79C7AF4D1F9C16C737E1295229BACC",
    ),
    (
        "upscayl-lite-4x",
        "22174924330297357434AD21ED0AF7F4B820008D2A502B492754D130D4142714",
        "85EE266B632A765A725425BA6A5620C088C8AA2939A03063B2D83B3462724CC1",
    ),
];

macro_rules! api {
    ($($name:ident: fn($($a:ty),*) $(-> $r:ty)? = $sym:literal;)*) => {
        struct Api { $($name: unsafe extern "C" fn($($a),*) $(-> $r)?,)* }
        impl Api {
            fn load(folder: &Path) -> Res<Api> {
                unsafe {
                    let lib = LoadLibraryW(&HSTRING::from(folder.join("ncnn.dll").as_os_str())).map_err(err)?;
                    Ok(Api { $($name: std::mem::transmute::<unsafe extern "system" fn() -> isize, unsafe extern "C" fn($($a),*) $(-> $r)?>(
                        GetProcAddress(lib, PCSTR(concat!($sym, "\0").as_ptr())).ok_or(concat!("ncnn.dll sin ", $sym))?
                    ),)* })
                }
            }
        }
    };
}
api! {
    option_create: fn() -> P = "ncnn_option_create";
    option_destroy: fn(P) = "ncnn_option_destroy";
    option_threads: fn(P, i32) = "ncnn_option_set_num_threads";
    option_vulkan: fn(P, i32) = "ncnn_option_set_use_vulkan_compute";
    net_create: fn() -> P = "ncnn_net_create";
    net_destroy: fn(P) = "ncnn_net_destroy";
    net_option: fn(P, P) = "ncnn_net_set_option";
    net_device: fn(P, i32) = "ncnn_net_set_vulkan_device";
    load_param: fn(P, *const u16) -> i32 = "ncnn_net_load_param_w";
    load_model: fn(P, *const u16) -> i32 = "ncnn_net_load_model_w";
    extractor_create: fn(P) -> P = "ncnn_extractor_create";
    extractor_destroy: fn(P) = "ncnn_extractor_destroy";
    input: fn(P, *const u8, P) -> i32 = "ncnn_extractor_input";
    extract: fn(P, *const u8, *mut P) -> i32 = "ncnn_extractor_extract";
    from_pixels: fn(*const u8, i32, i32, i32, i32, P) -> P = "ncnn_mat_from_pixels";
    to_pixels: fn(P, *mut u8, i32, i32) = "ncnn_mat_to_pixels";
    normalize: fn(P, *const f32, *const f32) = "ncnn_mat_substract_mean_normalize";
    mat_w: fn(P) -> i32 = "ncnn_mat_get_w";
    mat_h: fn(P) -> i32 = "ncnn_mat_get_h";
    mat_destroy: fn(P) = "ncnn_mat_destroy";
    // Funciones C++ sin equivalente en la interfaz C (nombres decorados de MSVC x64).
    gpu_count: fn() -> i32 = "?get_gpu_count@ncnn@@YAHXZ";
    gpu_default: fn() -> i32 = "?get_default_gpu_index@ncnn@@YAHXZ";
    gpu_destroy: fn() = "?destroy_gpu_instance@ncnn@@YAXXZ";
}

/// Entrada = salida de la capa Input; salida = primera salida de la última capa.
fn blobs(param: &str) -> Res<(CString, CString)> {
    let lines: Vec<Vec<&str>> = param
        .lines()
        .map(|l| l.split_whitespace().collect::<Vec<_>>())
        .filter(|t| !t.is_empty())
        .collect();
    let bad = || "Modelo .param inválido".to_string();
    let input = lines
        .iter()
        .find(|t| t[0] == "Input")
        .and_then(|t| t.get(4))
        .ok_or_else(bad)?;
    let last = lines.last().ok_or_else(bad)?;
    let n: usize = last.get(2).and_then(|v| v.parse().ok()).ok_or_else(bad)?;
    let output = last.get(4 + n).ok_or_else(bad)?;
    Ok((
        CString::new(*input).map_err(err)?,
        CString::new(*output).map_err(err)?,
    ))
}

pub(crate) fn verified(folder: &Path, model: &str) -> Res<()> {
    let (_, param, bin) = CATALOG
        .iter()
        .find(|m| m.0 == model)
        .ok_or("Modelo no verificado")?;
    let base = folder.join(model);
    if fingerprint(&base.with_extension("param"))? != *param
        || fingerprint(&base.with_extension("bin"))? != *bin
    {
        return Err("Versión del modelo no verificada".into());
    }
    Ok(())
}

/// Estado de cada modelo del catálogo para el gestor, con su tamaño en bytes.
pub(crate) fn inventory(folder: &Path) -> Vec<(&'static str, &'static str, u64)> {
    CATALOG
        .iter()
        .map(|(name, ..)| {
            let base = folder.join(name);
            let files = [base.with_extension("param"), base.with_extension("bin")];
            let state = match (files[0].is_file(), files[1].is_file()) {
                (false, false) => "missing",
                (true, true) if verified(folder, name).is_ok() => "ok",
                (true, true) => "unverified",
                _ => "partial",
            };
            let bytes = files
                .iter()
                .filter_map(|f| f.metadata().ok())
                .map(|m| m.len())
                .sum();
            (*name, state, bytes)
        })
        .collect()
}

/// Reconoce una pareja .param/.bin por su contenido, no por su nombre.
pub(crate) fn identify(param: &Path) -> Res<&'static str> {
    let hp = fingerprint(param)?;
    let hb =
        fingerprint(&param.with_extension("bin")).map_err(|_| "Falta el .bin junto al .param")?;
    CATALOG
        .iter()
        .find(|m| m.1 == hp && m.2 == hb)
        .map(|m| m.0)
        .ok_or_else(|| "No coincide con ningún modelo verificado".into())
}

pub(crate) struct Engine {
    api: Api,
    net: P,
    opt: P,
    gpu: bool,
    blobs: (CString, CString),
}
impl Drop for Engine {
    fn drop(&mut self) {
        unsafe {
            (self.api.net_destroy)(self.net);
            (self.api.option_destroy)(self.opt);
            (self.api.gpu_destroy)();
        }
    }
}
impl Engine {
    /// `folder` contiene ncnn.dll y `modelos\`.
    /// `folder` tiene `ncnn.dll`; `models`, los `.param` y `.bin`.
    pub(crate) fn new(folder: &Path, models: &Path, model: &str, cpu: bool) -> Res<Engine> {
        verified(models, model)?;
        let param = models.join(format!("{model}.param"));
        let blobs = blobs(&std::fs::read_to_string(&param).map_err(err)?)?;
        let api = Api::load(folder)?;
        unsafe {
            let gpu = !cpu && (api.gpu_count)() > 0 && (api.gpu_default)() >= 0;
            let opt = (api.option_create)();
            let threads = std::thread::available_parallelism().map_or(4, |n| n.get()) as i32;
            (api.option_threads)(opt, threads);
            (api.option_vulkan)(opt, gpu as i32);
            let net = (api.net_create)();
            (api.net_option)(net, opt);
            if gpu {
                (api.net_device)(net, (api.gpu_default)()); // ncnn elige la dedicada antes que la integrada
            }
            let engine = Engine {
                api,
                net,
                opt,
                gpu,
                blobs,
            };
            let wide = |p: &Path| HSTRING::from(p.as_os_str());
            if (engine.api.load_param)(net, wide(&param).as_ptr()) != 0
                || (engine.api.load_model)(net, wide(&param.with_extension("bin")).as_ptr()) != 0
            {
                return Err(format!("No se pudo cargar el modelo {model}."));
            }
            Ok(engine)
        }
    }

    /// Un bloque RGB por la red: 0..255 → 0..1 → modelo → ×255. Devuelve el bloque ×S.
    fn run(&self, tile: &[u8], w: u32, h: u32) -> Res<RgbImage> {
        let a = &self.api;
        let (to_unit, to_255) = ([1. / 255.; 3], [255f32; 3]);
        unsafe {
            let m = (a.from_pixels)(
                tile.as_ptr(),
                PIXEL_RGB,
                w as i32,
                h as i32,
                (w * 3) as i32,
                std::ptr::null_mut(),
            );
            (a.normalize)(m, std::ptr::null(), to_unit.as_ptr());
            let ex = (a.extractor_create)(self.net);
            let mut o: P = std::ptr::null_mut();
            let ok = (a.input)(ex, self.blobs.0.as_ptr().cast(), m) == 0
                && (a.extract)(ex, self.blobs.1.as_ptr().cast(), &mut o) == 0
                && !o.is_null();
            let result = if ok {
                (a.normalize)(o, std::ptr::null(), to_255.as_ptr());
                let (ow, oh) = ((a.mat_w)(o), (a.mat_h)(o));
                let s = ow / w as i32;
                if s < 1 || ow != w as i32 * s || oh != h as i32 * s {
                    Err(format!("Tamaño de salida inesperado: {ow}×{oh}"))
                } else {
                    let mut out = RgbImage::new(ow as u32, oh as u32);
                    (a.to_pixels)(o, out.as_mut_ptr(), PIXEL_RGB, ow * 3);
                    Ok(out)
                }
            } else {
                Err("El modelo no devolvió resultado.".into())
            };
            if !o.is_null() {
                (a.mat_destroy)(o);
            }
            (a.mat_destroy)(m);
            (a.extractor_destroy)(ex);
            result
        }
    }

    /// Escala por bloques hasta `factor` (≤ escala del modelo), sin tener nunca la imagen ×S entera.
    pub(crate) fn upscale(
        &self,
        src: &RgbImage,
        factor: u32,
        progress: &mut dyn FnMut(u32, u32),
    ) -> Res<RgbImage> {
        let tile = if self.gpu { 256 } else { 128 };
        let (w0, h0) = src.dimensions();
        let (nx, ny) = (w0.div_ceil(tile), h0.div_ceil(tile));
        let mut dst = RgbImage::new(w0 * factor, h0 * factor);
        let mut done = 0;
        for ty in 0..ny {
            for tx in 0..nx {
                let (x0, y0) = (tx * tile, ty * tile);
                let (w, h) = (tile.min(w0 - x0), tile.min(h0 - y0));
                let (pw, ph) = (w + 2 * PAD, h + 2 * PAD);
                let mut buf = Vec::with_capacity((pw * ph * 3) as usize);
                for yy in 0..ph {
                    let sy = (y0 + yy).saturating_sub(PAD).min(h0 - 1);
                    for xx in 0..pw {
                        let sx = (x0 + xx).saturating_sub(PAD).min(w0 - 1);
                        buf.extend_from_slice(&src.get_pixel(sx, sy).0);
                    }
                }
                let mut out = self.run(&buf, pw, ph)?;
                let s = out.width() / pw;
                if factor > s {
                    return Err(format!("El modelo solo amplía ×{s}."));
                }
                if factor != s {
                    out = imageops::resize(
                        &out,
                        pw * factor,
                        ph * factor,
                        imageops::FilterType::CatmullRom,
                    );
                }
                let core =
                    imageops::crop_imm(&out, PAD * factor, PAD * factor, w * factor, h * factor);
                imageops::replace(&mut dst, &*core, (x0 * factor).into(), (y0 * factor).into());
                done += 1;
                progress(done, nx * ny);
            }
        }
        Ok(dst)
    }
}

fn exit(result: Res<()>) -> i32 {
    match result {
        Ok(()) => 0,
        Err(e) => {
            eprintln!("{e}");
            1
        }
    }
}

/// `--probe <modelo> <cpu|auto>`: carga el modelo y amplía una imagen pequeña.
pub(crate) fn probe(args: &[String]) -> i32 {
    exit((|| {
        let [model, mode] = args else {
            return Err("Argumentos de prueba inválidos".into());
        };
        let start = std::time::Instant::now();
        let engine = Engine::new(&root(), &models_for(model), model, mode == "cpu")?;
        let src = RgbImage::from_pixel(48, 32, image::Rgb([120, 80, 40]));
        if engine.upscale(&src, 4, &mut |_, _| {})?.dimensions() != (192, 128) {
            return Err("Tamaño de salida inesperado".into());
        }
        let unit = if engine.gpu { "GPU" } else { "CPU" };
        println!("{unit} · {} ms", start.elapsed().as_millis());
        Ok(())
    })())
}

/// Tamaño de salida para una escala (con decimales): se redondea hacia arriba para cubrir el destino.
pub(crate) fn scaled(w: u32, h: u32, scale: f64) -> (u32, u32) {
    let up = |v: u32| (v as f64 * scale - 1e-6).ceil() as u32;
    (up(w), up(h))
}

/// Aplica la IA a una escala de 1 a 4, con decimales.
pub(crate) fn enlarge(
    engine: &Engine,
    src: &RgbImage,
    scale: f64,
    progress: &mut dyn FnMut(u32, u32),
) -> Res<RgbImage> {
    if !(scale > 1.0 && scale <= 4.0) {
        return Err("Escala inválida".into());
    }
    let whole = scale.ceil() as u32;
    let img = engine.upscale(src, whole, progress)?;
    let (w, h) = scaled(src.width(), src.height(), scale);
    Ok(if (w, h) == img.dimensions() {
        img
    } else {
        imageops::resize(&img, w, h, imageops::FilterType::Lanczos3)
    })
}

/// `WallpaperAlign.exe --ai <foto en Fondos> <nombre PNG> <modelo> <cpu|auto> <escala>`.
/// Escribe en `Trabajo\<nombre>`; el padre lo publica en Fondos solo si termina bien.
pub(crate) fn child(args: &[String]) -> i32 {
    exit((|| {
        let [file, name, model, mode, factor] = args else {
            return Err("Argumentos de IA inválidos".into());
        };
        let factor: f64 = factor.parse().map_err(err)?;
        if !(factor > 1.0 && factor <= 4.0) || !(mode == "cpu" || mode == "auto") {
            return Err("Argumentos de IA inválidos".into());
        }
        if !valid(name) || !name.to_lowercase().ends_with(".png") {
            return Err("Nombre de salida inválido".into());
        }
        if file == super::TEST {
            return Err("La imagen de prueba no se mejora".into());
        }
        let out = dir("Trabajo")?.join(name);
        let src = super::render::load(&source(file)?)?.to_rgb8();
        let whole = factor.ceil() as u64;
        if src.width() as u64 * src.height() as u64 > 144_000_000 / (whole * whole) {
            return Err("La salida supera 144 MP.".into());
        }
        let engine = Engine::new(&root(), &models_for(model), model, mode == "cpu")?;
        let mut stdout = std::io::stdout();
        let _ = writeln!(stdout, "0");
        let img = enlarge(&engine, &src, factor, &mut |i, n| {
            let _ = writeln!(stdout, "{}", 98 * i / n);
        })?;
        img.save_with_format(&out, image::ImageFormat::Png)
            .map_err(err)?;
        let _ = writeln!(std::io::stdout(), "100");
        Ok(())
    })())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn param_blobs() {
        let p = "7767517\n3 3\nInput data 0 1 data\nConvolution c 1 1 data x 0=3\nPixelShuffle out 1 1 x output 0=4\n";
        let (i, o) = blobs(p).unwrap();
        assert_eq!(
            (i.to_str().unwrap(), o.to_str().unwrap()),
            ("data", "output")
        );
        assert!(blobs("Input").is_err());
    }

    /// Cada pareja del catálogo es única aunque dos modelos compartan el .param.
    #[test]
    fn catalog_unique() {
        for (i, a) in CATALOG.iter().enumerate() {
            for b in &CATALOG[i + 1..] {
                assert!(a.0 != b.0 && (a.1, a.2) != (b.1, b.2) && a.2 != b.2);
            }
        }
    }

    /// Como la autoprueba de la 2.8: rojo y azul conservan su color y no aparecen uniones.
    /// Solo corre si la copia local `tauri-dist` tiene el motor y el modelo ligero.
    #[test]
    fn engine_tiles() {
        let folder = Path::new(env!("CARGO_MANIFEST_DIR")).join("../tauri-dist");
        if !folder.join("ncnn.dll").is_file()
            || !folder.join("modelos/upscayl-lite-4x.bin").is_file()
        {
            eprintln!("sin motor local: se omite");
            return;
        }
        let src = RgbImage::from_fn(300, 140, |x, _| {
            if x < 150 {
                image::Rgb([200, 60, 40])
            } else {
                image::Rgb([40, 90, 210])
            }
        });
        let engine =
            Engine::new(&folder, &folder.join("modelos"), "upscayl-lite-4x", true).unwrap();
        for f in [4, 2] {
            let r = engine.upscale(&src, f, &mut |_, _| {}).unwrap();
            assert_eq!(r.dimensions(), (300 * f, 140 * f));
            let close = |p: &image::Rgb<u8>, c: [i32; 3]| {
                p.0.iter().zip(c).all(|(a, b)| (*a as i32 - b).abs() < 40)
            };
            // Los bloques de CPU miden 128 px: x=128 y y=128 están justo en uniones.
            for (x, y) in [(60, 70), (128, 128), (128, 20)] {
                assert!(
                    close(r.get_pixel(x * f, y * f), [200, 60, 40]),
                    "rojo en {x},{y} ×{f}"
                );
            }
            for (x, y) in [(220, 70), (256, 128)] {
                assert!(
                    close(r.get_pixel(x * f, y * f), [40, 90, 210]),
                    "azul en {x},{y} ×{f}"
                );
            }
        }
        // Escala con decimales: bloques a ×2 y una reducción final al tamaño exacto, redondeado hacia arriba.
        let r = enlarge(&engine, &src, 1.43, &mut |_, _| {}).unwrap();
        assert_eq!(r.dimensions(), (429, 201));
        assert_eq!(scaled(5440, 3060, 7752.0 / 5440.0).0, 7752);
        assert!(enlarge(&engine, &src, 1.0, &mut |_, _| {}).is_err());
        assert!(enlarge(&engine, &src, 4.5, &mut |_, _| {}).is_err());
        assert!(Engine::new(&folder, &folder.join("modelos"), "inventado", true).is_err());
        // El gestor reconoce el modelo por contenido y lo da por verificado.
        let models = folder.join("modelos");
        assert_eq!(
            identify(&models.join("upscayl-lite-4x.param")).unwrap(),
            "upscayl-lite-4x"
        );
        assert!(
            inventory(&models)
                .iter()
                .any(|m| m.0 == "upscayl-lite-4x" && m.1 == "ok")
        );
        assert!(identify(&folder.join("ncnn.dll")).is_err());
        // Mismo .param, distinto .bin: se reconoce cada uno por su pareja.
        for m in ["nomos8ksc-4x", "realesrgan-4x"] {
            if models.join(format!("{m}.bin")).is_file() {
                assert_eq!(identify(&models.join(format!("{m}.param"))).unwrap(), m);
            }
        }
    }
}
