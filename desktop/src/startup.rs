//! Inicio con Windows: clave «Wallpaper Align» en Run (GitHub) o `StartupTask` en MSIX (Microsoft Store).
//! Mantiene la tarea y el valor de registro propios de Wallpaper Align.
use super::{Res, err};

#[cfg(not(feature = "store"))]
use windows::{
    Win32::{
        Foundation::{ERROR_FILE_NOT_FOUND, ERROR_SUCCESS},
        System::Registry::{
            HKEY_CURRENT_USER, REG_SZ, RRF_RT_REG_SZ, RegDeleteKeyValueW, RegGetValueW,
            RegSetKeyValueW,
        },
    },
    core::HSTRING,
};

#[cfg(not(feature = "store"))]
pub const RUN: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
#[cfg(not(feature = "store"))]
pub const NAME: &str = "Wallpaper Align";

/// Nombre anterior de la app: su entrada de inicio se traslada a la nueva (ver `migrate_legacy`).
#[cfg(not(feature = "store"))]
pub const LEGACY: &str = "Seamline";

#[cfg(feature = "store")]
pub const RUN: &str = "";
#[cfg(feature = "store")]
pub const NAME: &str = "WallpaperAlignStartup";

#[cfg(not(feature = "store"))]
fn command() -> Res<String> {
    let exe = std::env::current_exe().map_err(err)?;
    Ok(format!("\"{}\" --bandeja", exe.display()))
}

#[cfg(not(feature = "store"))]
fn read(key: &str, name: &str) -> Option<String> {
    let (key, name) = (HSTRING::from(key), HSTRING::from(name));
    unsafe {
        let mut size = 0u32;
        RegGetValueW(
            HKEY_CURRENT_USER,
            &key,
            &name,
            RRF_RT_REG_SZ,
            None,
            None,
            Some(&mut size),
        )
        .ok()
        .ok()?;
        let mut buf = vec![0u16; (size as usize).div_ceil(2)];
        RegGetValueW(
            HKEY_CURRENT_USER,
            &key,
            &name,
            RRF_RT_REG_SZ,
            None,
            Some(buf.as_mut_ptr().cast()),
            Some(&mut size),
        )
        .ok()
        .ok()?;
        Some(
            String::from_utf16_lossy(&buf)
                .trim_end_matches('\0')
                .to_owned(),
        )
    }
}

/// Solo cuenta como activo si la entrada apunta a este mismo ejecutable.
#[cfg(not(feature = "store"))]
pub fn enabled(key: &str, name: &str) -> bool {
    read(key, name).is_some_and(|v| command().is_ok_and(|c| v.eq_ignore_ascii_case(&c)))
}

#[cfg(not(feature = "store"))]
pub fn set(key: &str, name: &str, on: bool) -> Res<()> {
    let (key, name) = (HSTRING::from(key), HSTRING::from(name));
    unsafe {
        if on {
            let value = HSTRING::from(command()?);
            let bytes = ((value.len() + 1) * 2) as u32;
            RegSetKeyValueW(
                HKEY_CURRENT_USER,
                &key,
                &name,
                REG_SZ.0,
                Some(value.as_ptr().cast()),
                bytes,
            )
            .ok()
            .map_err(err)
        } else {
            match RegDeleteKeyValueW(HKEY_CURRENT_USER, &key, &name) {
                e if e == ERROR_SUCCESS || e == ERROR_FILE_NOT_FOUND => Ok(()),
                e => e.ok().map_err(err),
            }
        }
    }
}

/// La app se llamaba Seamline. Si su entrada de inicio sigue (edición portable), pasa al nombre
/// nuevo apuntando a este ejecutable. La instalada ya la traslada el instalador (`nsis/hooks.nsh`).
#[cfg(not(feature = "store"))]
pub fn migrate_legacy() {
    if read(RUN, LEGACY).is_some() && set(RUN, NAME, true).is_ok() {
        let _ = set(RUN, LEGACY, false);
    }
}

#[cfg(feature = "store")]
pub fn migrate_legacy() {}

#[cfg(feature = "store")]
struct ComGuard(bool);

#[cfg(feature = "store")]
impl ComGuard {
    fn init() -> Self {
        use windows::Win32::System::Com::{COINIT_APARTMENTTHREADED, CoInitializeEx};
        let hr = unsafe { CoInitializeEx(None, COINIT_APARTMENTTHREADED) };
        Self(hr.is_ok())
    }
}

#[cfg(feature = "store")]
impl Drop for ComGuard {
    fn drop(&mut self) {
        if self.0 {
            unsafe { windows::Win32::System::Com::CoUninitialize() };
        }
    }
}

#[cfg(feature = "store")]
pub fn launched_by_startup_task() -> bool {
    use windows::ApplicationModel::{Activation::ActivationKind, AppInstance};
    let _com = ComGuard::init();
    AppInstance::GetActivatedEventArgs()
        .ok()
        .and_then(|args| args.Kind().ok())
        == Some(ActivationKind::StartupTask)
}

#[cfg(feature = "store")]
pub fn enabled(_key: &str, name: &str) -> bool {
    use windows::{
        ApplicationModel::{StartupTask, StartupTaskState},
        core::HSTRING,
    };
    let _com = ComGuard::init();
    let Ok(op) = StartupTask::GetAsync(&HSTRING::from(name)) else {
        return false;
    };
    let Ok(task) = op.join() else {
        return false;
    };
    matches!(
        task.State(),
        Ok(StartupTaskState::Enabled | StartupTaskState::EnabledByPolicy)
    )
}

#[cfg(feature = "store")]
pub fn set(_key: &str, name: &str, on: bool) -> Res<()> {
    use windows::{
        ApplicationModel::{StartupTask, StartupTaskState},
        core::HSTRING,
    };
    let _com = ComGuard::init();
    let task = StartupTask::GetAsync(&HSTRING::from(name))
        .map_err(err)?
        .join()
        .map_err(err)?;
    if on {
        match task.RequestEnableAsync().map_err(err)?.join().map_err(err)? {
            StartupTaskState::Enabled | StartupTaskState::EnabledByPolicy => Ok(()),
            StartupTaskState::DisabledByUser => Err(
                "Inicio automático desactivado en Configuración de Windows → Aplicaciones → Inicio."
                    .into(),
            ),
            StartupTaskState::DisabledByPolicy => {
                Err("Inicio automático bloqueado por directiva del sistema.".into())
            }
            _ => Err("No se pudo activar el inicio automático.".into()),
        }
    } else {
        task.Disable().map_err(err)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Usa una clave de prueba propia: nunca toca Run.
    #[cfg(not(feature = "store"))]
    #[test]
    fn round_trip() {
        let key = r"Software\WallpaperAlignPrueba";
        set(key, NAME, false).unwrap();
        assert!(!enabled(key, NAME));
        set(key, NAME, true).unwrap();
        assert!(enabled(key, NAME));
        assert!(read(key, NAME).unwrap().ends_with("\" --bandeja"));
        set(key, NAME, false).unwrap();
        set(key, NAME, false).unwrap();
        assert!(!enabled(key, NAME));
        unsafe {
            let _ = windows::Win32::System::Registry::RegDeleteKeyW(
                HKEY_CURRENT_USER,
                &HSTRING::from(key),
            );
        }
    }

    #[cfg(feature = "store")]
    #[test]
    fn store_startup_unpackaged_is_safe() {
        assert!(!launched_by_startup_task());
        assert!(!enabled(RUN, NAME));
    }
}
