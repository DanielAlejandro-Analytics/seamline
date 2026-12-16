# Duo fondos · 3.0.0-alpha.1

Primer paso de la migración de la versión 2.8.0. La aplicación funciona en Windows x64 con .NET Framework 4.8 y el motor de imagen en Rust. Esta copia de desarrollo tiene su propia biblioteca, configuración, identificador de instancia y entrada opcional de inicio. La instalación anterior se conserva por separado.

## Probar sin cambiar el fondo

Abre `dist\DuoFondos.exe`, añade una copia de una imagen desde **Subir imagen** y elige **Extendido**. Mueve el encuadre, edita el color y prueba **Guardar como**. El PNG extendido contiene el lienzo completo, incluido el marco. **Aplicar** y la automatización sí cambian el escritorio de Windows, compartido por ambas aplicaciones. Evita activar rotación en las dos a la vez.

Mantén `duo_core.dll` junto al ejecutable. La edición básica funciona sin IA. La edición local con IA usa además `ncnn.dll` y `modelos`. Esos componentes quedan fuera de Git y del ZIP básico.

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
- `src/ffi.rs` expone duo_render_v1. El único código unsafe crea vistas temporales sobre los búferes bloqueados por `app/RustRenderer.cs`. La entrada es BGR24 o BGRA32 sin premultiplicar y la salida BGR24. Se requieren pasos de fila positivos y dimensiones hasta 65.536 por lado. Los errores de contrato se devuelven al anfitrión. No cambiar las estructuras de un solo lado.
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

Estado de la alfa local y básica por idioma (es, en, pt, hi) respectivamente, 175 y 142 comprobaciones satisfactorias. Ocho pruebas de Rust aprobadas. La publicación y las licencias de recursos y modelos siguen pendientes.

