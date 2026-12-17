# Seamline · 3.0.0-alpha.5

Un fondo continuo para todas tus pantallas. Antes se llamaba «Duo fondos».

La interfaz de escritorio se ejecuta en Tauri 2 con WebView2 y ya no depende de .NET. Abre `native-dist\Seamline.exe` en Windows x64 y conserva `WebView2Loader.dll` junto a él. Se necesitan WebView2 Runtime y una carpeta con permiso de escritura. La alfa 2 sigue en `tauri-dist` con su auxiliar `DuoBridge.exe`. Ambas comparten identificador de instancia única: si una está abierta, abrir la otra solo trae la primera al frente.

## Probar la interfaz

1. Elige Ocaso, Boreal o Bruma. Cambia entre **Extendido** y **Por pantalla**. En el segundo modo selecciona un monitor.
2. Ajusta el encuadre y la calibración. **Guardar como** genera un PNG sin modificar el escritorio. En modo extendido incluye el espacio del marco.
3. **Subir imagen** añade copias en `Fondos`. El menú de la tarjeta permite clasificar para una o dos pantallas. Las retiradas pasan a `Archivadas`. Temas, favoritos y ajustes viven en el perfil local de WebView2, separados por carpeta.
4. En la copia local con motor opcional, **Mejorar** abre al terminar un comparador con divisor móvil. Para volver a comparar conserva ambos archivos. Los modelos y `ncnn.dll` se excluyen del paquete básico y del repositorio.
5. **Aplicar** y la rotación cambian el escritorio real. Evita dos rotaciones simultáneas. La rotación funciona durante la sesión. Desde el menú puedes minimizar a la bandeja y restaurar con un clic en el icono o abriendo de nuevo el ejecutable.

## Desarrollo en Windows x64

`ui/` contiene HTML, CSS y JavaScript local en cuatro idiomas. `desktop/` integra Tauri con `seamline-core` para vista previa y exportación. `desktop/src/wallpaper.rs` detecta monitores y aplica fondos con `IDesktopWallpaper`, verifica la disposición y restaura los fondos anteriores si falla a medias. `desktop/src/ai.rs` carga `ncnn.dll` en tiempo de ejecución, comprueba el SHA-256 de los cuatro modelos del catálogo, todos de licencia libre (Nomos8kSC, Real-ESRGAN x4plus, digital-art y upscayl-lite), y amplía por bloques. Remacri y UltraSharp se quitaron por su licencia no comercial (CC BY-NC-SA). Créditos y licencias en `LICENCIAS-TERCEROS.txt`. La IA corre en el mismo ejecutable con `--ai` como proceso hijo: cancelar lo termina y un fallo del controlador no cierra la interfaz. `build-tauri.ps1` copia `ncnn.dll` y `modelos` de `tauri-dist` si existen. Los ajustes se guardan en `ajustes.json` junto al ejecutable (la primera vez se migran desde WebView2 si existen en la misma carpeta). La rotación por intervalo o por día y noche sigue activa al reabrir. Configuración permite iniciar con Windows en la bandeja (valor `DuoFondosTauri` en Run del usuario, con `--bandeja`) y gestionar modelos: estado, importación por contenido verificado y prueba en un proceso aparte (`--probe`). Los cambios de monitores se detectan cada 4 s. Falta la comprobación física en monitores. El botón de donación espera una URL.

Ejecutar en PowerShell desde la raíz con Cargo y el toolchain x86_64-pc-windows-gnu, GCC UCRT64, windres y el compilador de .NET Framework. La instalación privada bajo `.tools` se detecta si existe. En otra máquina preparar las herramientas en PATH y definir RC como windres. Los archivos Cargo.lock fijan las dependencias. La primera compilación necesita acceso a las dependencias de Cargo.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-tauri.ps1
. .\env.ps1
if (Test-Path .\.tools\ucrt64\bin) { $env:PATH="$PWD\.tools\ucrt64\bin;$env:PATH" }
$env:RC="windres"
cargo test --release --locked
cargo test --release --locked --manifest-path desktop/Cargo.toml
cargo clippy --release --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings
```

El directorio `tauri-dist` es para pruebas locales. Revisa licencias y distribución antes de publicar. `build.ps1` sigue siendo el flujo anterior.

## Referencia de la alfa 1


Primer paso de la migración de la versión 2.8.0. La aplicación funciona en Windows x64 con .NET Framework 4.8 y el motor de imagen en Rust. Esta copia de desarrollo tiene su propia biblioteca, configuración, identificador de instancia y entrada opcional de inicio. La instalación anterior se conserva por separado.

## Probar sin cambiar el fondo

Abre `dist\DuoFondos.exe` (versión C# anterior, conserva su nombre), añade una copia de una imagen desde **Subir imagen** y elige **Extendido**. Mueve el encuadre, edita el color y prueba **Guardar como**. El PNG extendido contiene el lienzo completo, incluido el marco. **Aplicar** y la automatización sí cambian el escritorio de Windows, compartido por ambas aplicaciones. Evita activar rotación en las dos a la vez.

Mantén `seamline_core.dll` junto al ejecutable. La edición básica funciona sin IA. La edición local con IA usa además `ncnn.dll` y `modelos`. Esos componentes quedan fuera de Git y del ZIP básico.

## Compilar

En la raíz, desde PowerShell con Rust estable x64 y el compilador de .NET Framework 4.8. Se probó con rustc 1.100.1, destino x86_64-pc-windows-gnu. No se requieren crates externos. Si existe la instalación local en `.tools`, el script la selecciona para el proceso.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

El primer comando compila la DLL y la interfaz en dist y ejecuta la autoprueba. Cierra la alfa antes de recompilar si está en uso. El segundo ejecuta formato, Clippy, pruebas de Rust y regresión con un escritorio simulado para los cuatro idiomas. Requiere rustfmt y clippy. La regresión utiliza IA real si los componentes opcionales están en dist.

## Arquitectura

- `src/lib.rs` calcula el encuadre en un espacio lógico común con coordenadas relativas al rectángulo envolvente. Cada pantalla se muestrea a su resolución nativa. Centrar usa el inverso de la mayor densidad como escala lógica.
- `src/filter.rs` implementa interpolación bicúbica Catmull-Rom separable, antialias al reducir, caché de filas y un máximo de ocho hilos por render. Aplica los ajustes fotográficos y compone alfa sobre negro. La reducción extrema puede recalcular filas para acotar la memoria.
- `src/ffi.rs` expone seamline_render_v1. El único código unsafe crea vistas temporales sobre los búferes bloqueados por `app/RustRenderer.cs`. La entrada es BGR24 o BGRA32 sin premultiplicar y la salida BGR24. Se requieren pasos de fila positivos y dimensiones hasta 65.536 por lado. Los errores de contrato se devuelven al anfitrión. No cambiar las estructuras de un solo lado.
- `app/` contiene WinForms, lectura y escritura de archivos, calibración de color por monitor, biblioteca, COM, integración de Windows e IA. El zoom y desplazamiento del editor usan también una fórmula en C# para la interacción. El motor Rust se usa para miniaturas, vista previa, exportación, aplicación y recortes de calibración.
- `tests/pixels.rs` cubre transparencia, relleno de filas, recortes, ajuste, centrado, zoom, color, antialias y parámetros inválidos. `app/tests/` conserva las comprobaciones de integración.

## Resultados del 16 de diciembre de 2026

Ryzen 7 7800X3D. Degradado BGR24 de 7680 × 4320 ya en memoria, salidas 2560 × 1440 y 3840 × 2160, 70 px de marco y 309 de desnivel. Procesos separados. Cada proceso descarta el primer tiempo y toma la mediana de los cinco siguientes. El pico es la memoria residente máxima del proceso. Se comprobaron dimensiones y muestras de color contra el degradado esperado.

| Implementación | Mediana | Pico |
|---|---:|---:|
| 2.8.0 con lienzo intermedio | 752 ms | 261 MiB |
| Control C# con recorte directo en GDI+ | 478 ms | 210 MiB |
| Alfa con recorte directo en Rust | 29 ms | 151 MiB |

```powershell
.\bench\run.ps1 -Classic ..\duo-fondos
.\bench\run.ps1 -Direct
.\bench\run.ps1
```

El control directo sirve únicamente para este caso de Rellenar. El cambio combina algoritmo, interpolador y paralelismo. No se midió apertura de archivos, compresión, tiempo de IA o aplicación en Windows. Los filtros de GDI+ y Rust producen diferencias de píxel. Falta evaluación con fotografías, patrones finos, sesiones largas y otros equipos. No se aplicaron fondos físicos durante la prueba.

Estado de la alfa local y básica por idioma (es, en, pt, hi) respectivamente, 175 y 142 comprobaciones satisfactorias. Ocho pruebas de Rust aprobadas. Las licencias de los modelos y del motor están revisadas (`LICENCIAS-TERCEROS.txt`). Seamline se distribuye bajo la [GPL-3.0](LICENSE).


## Descargas

Versión 3.0.0-alpha.5, para Windows 10 y 11 de 64 bits. Están todas en [Versiones](https://github.com/DanielAlejandro-Analytics/seamline/releases).

| Paquete | Para qué | Tamaño |
|---|---|---|
| [Instalador · Seamline-3.0.0-alpha.5-Setup.exe](https://github.com/DanielAlejandro-Analytics/seamline/releases/download/v3.0.0-alpha.5/Seamline-3.0.0-alpha.5-Setup.exe) | Se instala para tu usuario, sin permisos de administrador. Crea un acceso en el menú Inicio y guarda la biblioteca en `Imágenes\Seamline`. | 104 MB |
| [Portable · Seamline-3.0.0-alpha.5-portable.zip](https://github.com/DanielAlejandro-Analytics/seamline/releases/download/v3.0.0-alpha.5/Seamline-3.0.0-alpha.5-portable.zip) | Se descomprime y se usa. Las fotos, los ajustes y los modelos se quedan en su carpeta. | 111 MB |

Los dos traen el motor de IA, 4 modelos y el tutorial de la primera vez. Para comprobar que el archivo bajó entero, compáralo con [SHA256SUMS.txt](https://github.com/DanielAlejandro-Analytics/seamline/releases/download/v3.0.0-alpha.5/SHA256SUMS.txt) usando `Get-FileHash <archivo>`.

Para generarlos desde el código: `powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1`. Con `-SinModelos`, salen sin la IA.
