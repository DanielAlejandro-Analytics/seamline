//! El estudio, la exportación y la aplicación comparten la misma geometría.
//! Los ajustes de color físicos solo se usan al pedir una pantalla concreta.
use base64::{Engine, engine::general_purpose::STANDARD};
use image::{DynamicImage, ImageDecoder, ImageReader, Limits, RgbImage, codecs::jpeg::JpegEncoder};
use serde::{Deserialize, Serialize};
use std::path::Path;
use wallpaper_align_core::{Frame, View};

#[derive(Clone, Serialize, Deserialize, Debug, PartialEq)]
pub struct Monitor {
    pub id: String,
    pub x: i32,
    pub y: i32,
    pub w: i32,
    pub h: i32,
    pub scale: f64,
    pub primary: bool,
}

#[derive(Clone, Deserialize, Serialize, Debug, Default)]
#[serde(default)]
pub struct Edit {
    pub fit: i32,
    pub x: i32,
    pub y: i32,
    pub zoom: i32,
    pub brightness: i32,
    pub contrast: i32,
    pub saturation: i32,
    pub warmth: i32,
}

#[derive(Clone, Deserialize, Serialize, Debug, Default)]
#[serde(default)]
pub struct Calibration {
    pub offset: i32,
    pub b: i32,
    pub s: i32,
    pub t: i32,
    pub m: i32,
}

/// Ajuste de color de una sola pantalla en Extendido; se suma al de la foto.
#[derive(Clone, Deserialize, Serialize, Debug, Default)]
#[serde(default)]
pub struct Tone {
    pub brightness: i32,
    pub contrast: i32,
    pub saturation: i32,
    pub warmth: i32,
}

#[derive(Clone, Deserialize, Serialize, Debug)]
pub struct Job {
    pub file: String,
    pub target: i32,
    pub gap: i32,
    pub calibration: Vec<Calibration>,
    pub edit: Edit,
    #[serde(default)]
    pub tones: Vec<Tone>,
}

const TOO_BIG: &str = "La imagen excede los límites del motor.";
const DISPLAY: &str = "Revisa las pantallas y la calibración.";
const MAX_PIXELS: u64 = 144_000_000;

fn decoder(path: &Path) -> Result<impl ImageDecoder, String> {
    let mut reader = ImageReader::open(path)
        .and_then(|r| r.with_guessed_format())
        .map_err(|e| e.to_string())?;
    let mut limits = Limits::default();
    limits.max_image_width = Some(32768);
    limits.max_image_height = Some(32768);
    limits.max_alloc = Some(768 << 20);
    reader.limits(limits);
    let decoder = reader.into_decoder().map_err(|e| e.to_string())?;
    let (w, h) = decoder.dimensions();
    if w == 0
        || h == 0
        || u64::from(w) * u64::from(h) > MAX_PIXELS
        || decoder.total_bytes() > 768 << 20
    {
        return Err(TOO_BIG.into());
    }
    Ok(decoder)
}

pub fn load(path: &Path) -> Result<DynamicImage, String> {
    let mut decoder = decoder(path)?;
    let orientation = decoder.orientation().map_err(|e| e.to_string())?;
    let mut img = DynamicImage::from_decoder(decoder).map_err(|e| e.to_string())?;
    img.apply_orientation(orientation);
    Ok(img)
}

/// Ancho y alto ya girados según EXIF, sin decodificar los píxeles.
pub fn size(path: &Path) -> Result<(u32, u32), String> {
    use image::metadata::Orientation::*;
    let mut decoder = decoder(path)?;
    let (w, h) = decoder.dimensions();
    Ok(match decoder.orientation().map_err(|e| e.to_string())? {
        Rotate90 | Rotate270 | Rotate90FlipH | Rotate270FlipH => (h, w),
        _ => (w, h),
    })
}

pub fn data_url(img: &RgbImage) -> Result<String, String> {
    let mut bytes = Vec::new();
    JpegEncoder::new_with_quality(&mut bytes, 90)
        .encode_image(img)
        .map_err(|e| e.to_string())?;
    Ok(format!("data:image/jpeg;base64,{}", STANDARD.encode(bytes)))
}

pub fn preview(path: &Path, width: u32) -> Result<(String, u32, u32), String> {
    if !(1..=4096).contains(&width) {
        return Err(TOO_BIG.into());
    }
    let img = load(path)?;
    let (w, h) = (img.width(), img.height());
    let img = if w > width || h > 4096 {
        img.thumbnail(width, 4096)
    } else {
        img
    };
    let rgb = if img.color().has_alpha() {
        let mut rgba = img.into_rgba8();
        for pixel in rgba.pixels_mut() {
            let a = u16::from(pixel[3]);
            for c in &mut pixel.0[..3] {
                *c = ((u16::from(*c) * a + 127) / 255) as u8
            }
        }
        DynamicImage::ImageRgba8(rgba).into_rgb8()
    } else {
        img.into_rgb8()
    };
    Ok((data_url(&rgb)?, w, h))
}

fn geometry(
    monitors: &[Monitor],
    job: &Job,
    screen: Option<usize>,
    max_width: Option<u32>,
) -> Result<(View, Frame), String> {
    if monitors.is_empty()
        || monitors.len() > 32
        || job.target < -1
        || job.target >= monitors.len() as i32
        || !(0..=400).contains(&job.gap)
        || screen
            .is_some_and(|i| i >= monitors.len() || (job.target >= 0 && job.target as usize != i))
    {
        return Err(DISPLAY.into());
    }
    if !job.calibration.is_empty() && job.calibration.len() != monitors.len() {
        return Err(DISPLAY.into());
    }
    for cal in &job.calibration {
        if !(-8192..=8192).contains(&cal.offset)
            || [cal.b, cal.s, cal.t, cal.m]
                .iter()
                .any(|v| !(-50..=50).contains(v))
        {
            return Err(DISPLAY.into());
        }
    }
    for m in monitors {
        if !(1..=32768).contains(&m.w)
            || !(1..=32768).contains(&m.h)
            || !(0.5..=8.).contains(&m.scale)
        {
            return Err(DISPLAY.into());
        }
    }
    let (mut view, mut w, mut h) = if job.target >= 0 {
        let m = &monitors[job.target as usize];
        (View::full(m.w, m.h), m.w, m.h)
    } else {
        let mut left = 0;
        let mut top = i32::MAX;
        let mut bottom = i32::MIN;
        let mut scale = 1f64;
        let mut region = None;
        for (i, m) in monitors.iter().enumerate() {
            let logical = |x: i32| (x as f64 / m.scale).round_ties_even().max(1.) as i32;
            let (lw, lh) = (logical(m.w), logical(m.h));
            let y = job.calibration.get(i).map_or(0, |c| c.offset);
            if screen == Some(i) {
                region = Some((left, y, lw, lh, m.w, m.h))
            }
            top = top.min(y);
            bottom = bottom.max(y + lh);
            scale = scale.max(m.w as f64 / lw as f64);
            left += lw + job.gap;
        }
        let mut view = View::full(left - job.gap, bottom - top);
        view.native_scale = scale.recip() as f32;
        if let Some((x, y, lw, lh, pw, ph)) = region {
            view.left = x;
            view.top = y - top;
            view.width = lw;
            view.height = lh;
            (view, pw, ph)
        } else {
            let physical = |x: i32| (x as f64 * scale).round_ties_even() as i32;
            (view, physical(view.width), physical(view.height))
        }
    };
    if let Some(limit) = max_width {
        if !(1..=4096).contains(&limit) {
            return Err(TOO_BIG.into());
        }
        let ratio = (limit as f64 / w as f64).min(4096. / h as f64).min(1.);
        w = (w as f64 * ratio).round().max(1.) as i32;
        h = (h as f64 * ratio).round().max(1.) as i32;
    }
    if w > 65536 || h > 65536 || w as u64 * h as u64 > MAX_PIXELS {
        return Err(TOO_BIG.into());
    }
    let e = &job.edit;
    if !(-50..=50).contains(&e.x)
        || !(-50..=50).contains(&e.y)
        || !(0..=2).contains(&e.fit)
        || !(0..=300).contains(&e.zoom)
        || [e.brightness, e.contrast, e.saturation, e.warmth]
            .iter()
            .any(|v| !(-100..=100).contains(v))
    {
        return Err("Ajustes de imagen inválidos.".into());
    }
    view.fit = e.fit;
    view.horizontal = e.x as f32 / 200.;
    view.vertical = 0.5 + e.y as f32 / 100.;
    view.zoom = 1. + e.zoom as f32 / 100.;
    let t = screen
        .and_then(|i| job.tones.get(i))
        .cloned()
        .unwrap_or_default();
    if [t.brightness, t.contrast, t.saturation, t.warmth]
        .iter()
        .any(|v| !(-100..=100).contains(v))
    {
        return Err("Ajustes de imagen inválidos.".into());
    }
    view.brightness = (e.brightness + t.brightness).clamp(-100, 100);
    view.contrast = (e.contrast + t.contrast).clamp(-100, 100);
    view.saturation = (e.saturation + t.saturation).clamp(-100, 100);
    view.warmth = (e.warmth + t.warmth).clamp(-100, 100);
    Ok((
        view,
        Frame {
            width: w,
            height: h,
            stride: w * 3,
            channels: 3,
        },
    ))
}

fn correct(img: &mut RgbImage, cal: &Calibration) {
    if (cal.b | cal.s | cal.t | cal.m) == 0 {
        return;
    }
    let sat = 1. + cal.s as f32 / 100.;
    let gain = 1. + cal.b as f32 / 200.;
    let channels = [
        1. + 0.003 * cal.t as f32,
        1. - 0.0024 * cal.m as f32,
        1. - 0.003 * cal.t as f32,
    ];
    for pixel in img.pixels_mut() {
        let [r, g, b] = pixel.0.map(f32::from);
        let base = (1. - sat) * (r * 0.2126 + g * 0.7152 + b * 0.0722);
        for (value, mul) in pixel.0.iter_mut().zip(channels) {
            *value = ((base + sat * (*value as f32)) * gain * mul).round() as u8;
        }
    }
}

/// Tamaño en píxeles del lienzo que se aplica: el extendido completo o una pantalla.
pub fn canvas(monitors: &[Monitor], job: &Job) -> Result<(i32, i32), String> {
    geometry(monitors, job, None, None).map(|(_, d)| (d.width, d.height))
}

pub fn frame(
    path: &Path,
    monitors: &[Monitor],
    job: &Job,
    screen: Option<usize>,
    max_width: Option<u32>,
) -> Result<RgbImage, String> {
    let (view, dst) = geometry(monitors, job, screen, max_width)?;
    let img = load(path)?;
    let (width, height) = (img.width() as i32, img.height() as i32);
    let (mut input, channels) = if img.color().has_alpha() {
        (img.into_rgba8().into_raw(), 4)
    } else {
        (img.into_rgb8().into_raw(), 3)
    };
    let src = Frame {
        width,
        height,
        stride: width * channels,
        channels,
    };
    // image opera en RGB(A) y wallpaper_align_core en BGR(A).
    for px in input.chunks_exact_mut(channels as usize) {
        px.swap(0, 2)
    }
    let mut output = vec![0; dst.len_bytes().ok_or(TOO_BIG)?];
    wallpaper_align_core::render(&input, src, &mut output, dst, view)
        .map_err(|err| format!("Render: {err:?}"))?;
    for px in output.as_chunks_mut::<3>().0 {
        px.swap(0, 2)
    }
    let mut rgb = RgbImage::from_raw(dst.width as u32, dst.height as u32, output).ok_or(TOO_BIG)?;
    if let Some(cal) = screen.and_then(|i| job.calibration.get(i)) {
        correct(&mut rgb, cal)
    }
    Ok(rgb)
}

#[cfg(test)]
mod tests {
    use super::*;
    fn setup() -> (Vec<Monitor>, Job) {
        let m = Monitor {
            id: "a".into(),
            x: 0,
            y: 0,
            w: 2560,
            h: 1440,
            scale: 1.,
            primary: true,
        };
        let m2 = Monitor {
            id: "b".into(),
            x: 2560,
            y: -252,
            w: 3840,
            h: 2160,
            scale: 1.5,
            primary: false,
        };
        let job = Job {
            file: String::new(),
            target: -1,
            gap: 70,
            calibration: vec![
                Calibration::default(),
                Calibration {
                    offset: 309,
                    ..Default::default()
                },
            ],
            edit: Edit::default(),
            tones: vec![],
        };
        (vec![m, m2], job)
    }
    #[test]
    fn mixed_dpi() {
        let (m, j) = setup();
        let (v, d) = geometry(&m, &j, None, None).unwrap();
        assert_eq!(
            (v.width, v.height, d.width, d.height),
            (5190, 1749, 7785, 2624)
        );
        let (v, d) = geometry(&m, &j, Some(1), Some(960)).unwrap();
        assert_eq!(
            (v.left, v.top, v.width, v.height, d.width, d.height),
            (2630, 309, 2560, 1440, 960, 540)
        );
    }
    #[test]
    fn single_display() {
        let (m, mut j) = setup();
        j.target = 1;
        let (v, d) = geometry(&m, &j, None, None).unwrap();
        assert_eq!((v.left, v.top, d.width, d.height), (0, 0, 3840, 2160));
        assert!(geometry(&m, &j, Some(0), None).is_err());
    }
    #[test]
    fn bad_inputs() {
        let (mut m, mut j) = setup();
        assert!(geometry(&m, &j, Some(2), None).is_err());
        j.edit.zoom = i32::MAX;
        assert!(geometry(&m, &j, None, None).is_err());
        j.edit.zoom = 0;
        m[0].scale = f64::NAN;
        assert!(geometry(&m, &j, None, None).is_err());
    }
    #[test]
    fn tone_per_display() {
        let (m, mut j) = setup();
        j.edit.brightness = 30;
        j.tones = vec![
            Tone::default(),
            Tone {
                brightness: 90,
                ..Default::default()
            },
        ];
        let (v, _) = geometry(&m, &j, Some(0), None).unwrap();
        assert_eq!(v.brightness, 30);
        let (v, _) = geometry(&m, &j, Some(1), None).unwrap();
        assert_eq!(v.brightness, 100);
        // Lienzo completo: sin tono de pantalla.
        let (v, _) = geometry(&m, &j, None, None).unwrap();
        assert_eq!(v.brightness, 30);
        j.tones[0].contrast = 101;
        assert!(geometry(&m, &j, Some(0), None).is_err());
    }
    #[test]
    fn correction_and_jpeg() {
        let mut img = RgbImage::from_pixel(2, 2, image::Rgb([100; 3]));
        correct(
            &mut img,
            &Calibration {
                t: 50,
                m: 50,
                ..Default::default()
            },
        );
        assert_eq!(img.get_pixel(0, 0).0, [115, 88, 85]);
        assert!(
            data_url(&img)
                .unwrap()
                .starts_with("data:image/jpeg;base64,/9j/")
        );
    }
}
