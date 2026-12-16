//! Inicio con Windows: valor propio en Run del usuario actual, con `--bandeja`.
//! Usa un nombre distinto de la 2.8 («DuoFondos») y de las alfas («DuoFondosTauri»).
use super::{Res, err};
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

pub const RUN: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
pub const NAME: &str = "Seamline";

fn command() -> Res<String> {
    let exe = std::env::current_exe().map_err(err)?;
    Ok(format!("\"{}\" --bandeja", exe.display()))
}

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
pub fn enabled(key: &str, name: &str) -> bool {
    read(key, name).is_some_and(|v| command().is_ok_and(|c| v.eq_ignore_ascii_case(&c)))
}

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

#[cfg(test)]
mod tests {
    use super::*;

    /// Usa una clave de prueba propia: nunca toca Run.
    #[test]
    fn round_trip() {
        let key = r"Software\SeamlinePrueba";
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
}
