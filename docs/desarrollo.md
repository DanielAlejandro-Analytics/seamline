# Notas técnicas de desarrollo (español)

Arquitectura interna, notas de compilación y resultados de referencia de Wallpaper Align. Para la guía de usuario final consulta [README.es.md](../README.es.md); para contribuir, [CONTRIBUTING.md](../CONTRIBUTING.md).

## Probar la interfaz

La interfaz de escritorio se ejecuta en Tauri 2 con WebView2 y no depende de .NET. Abre `native-dist\WallpaperAlign.exe` en Windows x64 y conserva `WebView2Loader.dll` junto a él. Se necesitan WebView2 Runtime y una carpeta con permiso de escritura. La app usa instancia única: si ya está abierta, abrirla de nuevo trae la ventana existente al frente.

1. Elige Ocaso, Boreal o Bruma. Cambia entre **Extendido** y **Por pantalla**. En el segundo modo selecciona un monitor.
2. Ajusta el encuadre y la calibración. **Guardar como** genera un PNG sin modificar el escritorio. En modo extendido incluye el espacio del marco.
3. **Subir imagen** añade copias en `Fondos`. Las retiradas pasan a `Archivadas` y las borradas van a la papelera de Windows.
4. En la copia con motor opcional, **Mejorar** abre al terminar un comparador con divisor móvil. Los modelos y `ncnn.dll` se excluyen del repositorio.
5. **Aplicar** y la rotación cambian el escritorio real. Desde el menú puedes minimizar a la bandeja y restaurar con un clic en el icono o abriendo de nuevo el ejecutable.

## Desarrollo en Windows x64

`ui/` contiene HTML, CSS y JavaScript local en siete idiomas. `desktop/` integra Tauri con `wallpaper-align-core` para vista previa y exportación. `desktop/src/wallpaper.rs` detecta monitores y aplica fondos con `IDesktopWallpaper`, verifica la disposición y restaura los fondos anteriores si falla a medias. `desktop/src/ai.rs` carga `ncnn.dll` en tiempo de ejecución, comprueba el SHA-256 de los cuatro modelos del catálogo, todos de licencia libre (Nomos8kSC, Real-ESRGAN x4plus, digital-art y upscayl-lite), y amplía por bloques. Remacri y UltraSharp se quitaron por su licencia no comercial (CC BY-NC-SA). Créditos y licencias en [LICENCIAS-TERCEROS.txt](../LICENCIAS-TERCEROS.txt).

La IA corre en el mismo ejecutable con `--ai` como proceso hijo: cancelar lo termina y un fallo del controlador no cierra la interfaz. `build-tauri.ps1` copia `ncnn.dll` y `modelos` de la carpeta local `recursos` (fuera de Git) si existen. Los ajustes se guardan en `ajustes.json`. La rotación por intervalo o por día y noche sigue activa al reabrir. Configuración permite iniciar con Windows en la bandeja (`Run` en la edición GitHub; `StartupTask` en la edición Microsoft Store) y gestionar modelos (`--probe`). Los cambios de monitores se detectan cada 4 s. En la edición de GitHub el botón de donación enlaza a [Ko-fi](https://ko-fi.com/seamline); en la edición Store (`--no-default-features --features store`) se desactivan donaciones y actualizador propio.

Ejecutar en PowerShell desde la raíz con Cargo y el toolchain `x86_64-pc-windows-gnu`, GCC UCRT64 y `windres`. La instalación local bajo `.tools` (o `WALLPAPER_ALIGN_TOOLS_DIR`) se detecta si existe.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-tauri.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

Paquetes distribuibles:
- GitHub (instalador NSIS + portable): `powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1` (con `-SinModelos`, salen sin la IA).
- Microsoft Store (MSIX): `powershell -NoProfile -ExecutionPolicy Bypass -File .\package-store.ps1`.

## Arquitectura

- `src/lib.rs` calcula el encuadre en un espacio lógico común con coordenadas relativas al rectángulo envolvente. Cada pantalla se muestrea a su resolución nativa. Centrar usa el inverso de la mayor densidad como escala lógica.
- `src/filter.rs` implementa interpolación bicúbica Catmull-Rom separable, antialias al reducir, caché de filas y un máximo de ocho hilos por render. Aplica los ajustes fotográficos y compone alfa sobre negro. La reducción extrema puede recalcular filas para acotar la memoria.
- `src/ffi.rs` expone `wallpaper_align_render_v1` como frontera C opcional de `wallpaper-align-core`.
- `desktop/src/` contiene `main.rs`, `render.rs`, `wallpaper.rs`, `ai.rs` y `startup.rs`.
- `tests/pixels.rs` cubre transparencia, relleno de filas, recortes, ajuste, centrado, zoom, color, antialias y parámetros inválidos.

## Referencia histórica de rendimiento (16 de diciembre de 2026)

Degradado BGR24 de 7680 × 4320 ya en memoria, salidas 2560 × 1440 y 3840 × 2160, 70 px de marco y 309 de desnivel. Mediana de cinco pasadas tras calentamiento y pico de memoria residente del proceso:

| Implementación | Mediana | Pico |
|---|---:|---:|
| Versión 2.8.0 (C# con lienzo intermedio) | 752 ms | 261 MiB |
| Control C# con recorte directo en GDI+ | 478 ms | 210 MiB |
| Motor actual en Rust con recorte directo | 29 ms | 151 MiB |

Las licencias de los modelos y del motor están revisadas ([LICENCIAS-TERCEROS.txt](../LICENCIAS-TERCEROS.txt)). Wallpaper Align se distribuye bajo la [GPL-3.0](../LICENSE).
