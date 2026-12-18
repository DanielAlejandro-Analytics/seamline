use super::{Monitor, Res, dir, err, fingerprint};
use std::path::{Path, PathBuf};
use windows::{
    Win32::{
        Foundation::POINT,
        Graphics::Gdi::{MONITOR_DEFAULTTONEAREST, MonitorFromPoint},
        System::Com::*,
        UI::{
            HiDpi::*,
            Shell::{DWPOS_FILL, DesktopWallpaper, IDesktopWallpaper},
        },
    },
    core::{HSTRING, PWSTR},
};

// Keep all COM pointers inside their initializing apartment.
fn session<T: Send>(f: impl FnOnce(&IDesktopWallpaper) -> Res<T> + Send) -> Res<T> {
    std::thread::scope(|s| {
        s.spawn(move || unsafe {
            CoInitializeEx(None, COINIT_APARTMENTTHREADED)
                .ok()
                .map_err(err)?;
            struct Apartment;
            impl Drop for Apartment {
                fn drop(&mut self) {
                    unsafe { CoUninitialize() }
                }
            }
            let _apartment = Apartment;
            SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            let wall: IDesktopWallpaper =
                CoCreateInstance(&DesktopWallpaper, None, CLSCTX_ALL).map_err(err)?;
            f(&wall)
        })
        .join()
        .map_err(|_| "Error COM")?
    })
}
// IDesktopWallpaper returns CoTaskMem-allocated strings.
unsafe fn owned(p: PWSTR) -> Res<String> {
    if p.is_null() {
        return Ok(String::new());
    }
    let value = unsafe { p.to_string() }.map_err(err);
    unsafe { CoTaskMemFree(Some(p.0.cast())) }
    value
}
fn displays(d: &IDesktopWallpaper) -> Res<Vec<Monitor>> {
    let mut screens = vec![];
    unsafe {
        for i in 0..d.GetMonitorDevicePathCount().map_err(err)? {
            let id = owned(d.GetMonitorDevicePathAt(i).map_err(err)?)?;
            let Ok(r) = d.GetMonitorRECT(&HSTRING::from(&id)) else {
                continue;
            };
            let (x, y, w, h) = (r.left, r.top, r.right - r.left, r.bottom - r.top);
            if w <= 0 || h <= 0 {
                continue;
            }
            let handle = MonitorFromPoint(
                POINT {
                    x: x + w / 2,
                    y: y + h / 2,
                },
                MONITOR_DEFAULTTONEAREST,
            );
            let (mut dx, mut dy) = (96, 96);
            let scale = if GetDpiForMonitor(handle, MDT_EFFECTIVE_DPI, &mut dx, &mut dy).is_ok() {
                dx as f64 / 96.
            } else {
                1.
            };
            screens.push(Monitor {
                id,
                x,
                y,
                w,
                h,
                scale,
                primary: x == 0 && y == 0,
            });
        }
    }
    screens.sort_by_key(|m| (m.x, m.y));
    if screens.is_empty() {
        return Err("No hay pantallas".into());
    }
    Ok(screens)
}
pub fn monitors() -> Res<Vec<Monitor>> {
    session(displays)
}
fn current(d: &IDesktopWallpaper, m: &Monitor) -> Res<PathBuf> {
    unsafe { owned(d.GetWallpaper(&HSTRING::from(&m.id)).map_err(err)?).map(PathBuf::from) }
}
fn matches_cache(folder: &Path, p: &Path) -> bool {
    p.parent() == Some(folder)
        && p.symlink_metadata().is_ok_and(|m| m.is_file())
        && p.file_name().is_some_and(|n| matches!(n.len(), 72 | 77))
        && fingerprint(p).is_ok_and(|hash| {
            p == folder.join(format!("seamline-{hash}.png"))
                || p == folder.join(format!("duo-{hash}.png"))
        })
}
fn set(d: &IDesktopWallpaper, m: &Monitor, p: &Path) -> Res<()> {
    unsafe {
        d.SetWallpaper(&HSTRING::from(&m.id), &HSTRING::from(p.as_os_str()))
            .map_err(err)
    }
}
pub fn apply(expected: &[Monitor], entries: &[(usize, PathBuf)]) -> Res<()> {
    let folder = dir("Aplicados")?;
    session(|d| {
        let screens = displays(d)?;
        if screens != expected || entries.is_empty() {
            return Err("Cambió la disposición de las pantallas".into());
        }
        let mut previous = vec![];
        for (i, p) in entries {
            let m = screens.get(*i).ok_or("Monitor ausente")?;
            if !matches_cache(&folder, p)
                || image::image_dimensions(p).map_err(err)? != (m.w as u32, m.h as u32)
            {
                return Err("Fondo inválido".into());
            }
            previous.push(current(d, m)?);
        }
        let position = unsafe { d.GetPosition().map_err(err)? };
        if entries.len() > 1 {
            unsafe { d.SetPosition(DWPOS_FILL).map_err(err)? }
        }
        for (n, (i, p)) in entries.iter().enumerate() {
            if let Err(e) = set(d, &screens[*i], p) {
                for ((j, _), old) in entries[..n].iter().zip(&previous) {
                    let _ = set(d, &screens[*j], old);
                }
                if entries.len() > 1 {
                    unsafe {
                        let _ = d.SetPosition(position);
                    }
                }
                return Err(e);
            }
        }
        if let Ok(active) = screens
            .iter()
            .map(|m| current(d, m))
            .collect::<Res<Vec<_>>>()
        {
            for old in previous {
                if !active.contains(&old) && matches_cache(&folder, &old) {
                    let _ = std::fs::remove_file(old);
                }
            }
        }
        Ok(())
    })
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn read_only_windows() {
        let screens = monitors().unwrap();
        assert!(screens.iter().all(|m| m.scale > 0. && !m.id.is_empty()));
        println!("{}", serde_json::to_string(&screens).unwrap());
        session(|d| {
            for m in &screens {
                current(d, m)?;
            }
            Ok(())
        })
        .unwrap();
    }
    #[test]
    fn rejects_changed_layout() {
        assert!(apply(&[], &[(0, PathBuf::new())]).is_err());
    }
    #[test]
    fn cache_integrity() {
        let f = std::env::temp_dir().join(format!("seamline-cache-{}", crate::time()));
        std::fs::create_dir(&f).unwrap();
        let tmp = f.join("tmp");
        std::fs::write(&tmp, b"one").unwrap();
        let hash = fingerprint(&tmp).unwrap();
        let p = f.join(format!("seamline-{hash}.png"));
        std::fs::rename(&tmp, &p).unwrap();
        assert!(matches_cache(&f, &p));
        std::fs::write(&p, b"two").unwrap();
        assert!(!matches_cache(&f, &p));
        std::fs::remove_file(&p).unwrap();

        let legacy = f.join(format!("duo-{hash}.png"));
        std::fs::write(&legacy, b"one").unwrap();
        assert!(matches_cache(&f, &legacy));
        std::fs::remove_file(legacy).unwrap();
        std::fs::remove_dir(f).unwrap();
    }
}
