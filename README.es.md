<p align="center">
  <img src="ui/logo.png" width="88" alt="Logo de Wallpaper Align">
</p>

<h1 align="center">Wallpaper Align</h1>

<p align="center">
  <b>Un fondo continuo en todas tus pantallas, alineado aunque no sean iguales.</b><br>
  ¿Distinto tamaño, altura o escala? La imagen sigue recta al cruzar la unión.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white" alt="Windows 10 y 11">
  <img src="https://img.shields.io/badge/versión-3.0.0--alpha.10-F28C1B" alt="Versión 3.0.0-alpha.10">
  <img src="https://img.shields.io/badge/precio-gratis-2ea043" alt="Gratis">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licencia-GPL--3.0-blue" alt="Licencia GPL-3.0"></a>
  <img src="https://img.shields.io/badge/IA-corre%20en%20tu%20PC-8957e5" alt="IA local">
</p>

<p align="center">
  <a href="https://github.com/kerfworks/wallpaper-align/releases/latest"><img src="https://img.shields.io/badge/Descargar%20para%20Windows-F28C1B?style=for-the-badge&logo=windows&logoColor=white" alt="Descargar para Windows"></a>
  &nbsp;
  <a href="https://ko-fi.com/seamline"><img src="https://img.shields.io/badge/Apoyar%20en%20Ko--fi-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white" alt="Apoyar en Ko-fi"></a>
</p>

<p align="center">
  <a href="#por-qué-wallpaper-align">Por qué</a> ·
  <a href="#funciones">Funciones</a> ·
  <a href="#descargas">Descargas</a> ·
  <a href="#preguntas-frecuentes">Preguntas frecuentes</a> ·
  <a href="#apoyar">Apoyar</a> ·
  <a href="CONTRIBUTING.md">Contribuir</a> ·
  <a href="README.md">English</a>
</p>

<p align="center">
  <img src="docs/images/hero.jpg" alt="Un fondo continuo cruzando dos monitores de distinto tamaño y altura">
</p>

## Por qué Wallpaper Align

El modo **Expandir** de Windows coloca la imagen sobre la grilla de píxeles del escritorio. Si tus monitores tienen distinto tamaño, resolución, escala o están a diferente altura en el escritorio, la foto se quiebra en el borde: las líneas saltan y los objetos cambian de tamaño de una pantalla a otra.

Wallpaper Align ubica la imagen en **espacio físico real**. Indícale una sola vez cómo están puestos tus monitores sobre la mesa y cada fondo quedará alineado al cruzar de pantalla.

<table>
  <tr>
    <td width="50%"><img src="docs/images/windows-span.jpg" alt="Modo Expandir de Windows: el puente se quiebra en la unión"></td>
    <td width="50%"><img src="docs/images/wallpaper-align-span.jpg" alt="Wallpaper Align: el puente continúa recto entre ambas pantallas"></td>
  </tr>
  <tr>
    <td align="center">Windows «Expandir»</td>
    <td align="center">Wallpaper Align</td>
  </tr>
</table>

## Funciones

<p align="center">
  <img src="docs/images/app-studio.jpg" alt="Estudio de Wallpaper Align: una imagen cruzando un monitor 2560×1440 y otro 3840×2160 a distinta altura">
</p>

- **Extendido o por pantalla.** Cruza una imagen entre todos tus monitores o elige una distinta para cada uno.
- **Calibración que se recuerda.** Desnivel de altura y grosor de marco para que coincida con tu escritorio físico, además de brillo, saturación, temperatura y tono por pantalla para igualar ambos paneles.
- **Mejora con IA local.** Amplía imágenes pequeñas para llenar pantallas grandes con cuatro modelos libres (Nomos8kSC por defecto). Corre en tu GPU con Vulkan, sin conexión, y al terminar abre un comparador antes/después.
- **Biblioteca y rotación.** Favoritos, rotación por intervalo o por día y noche, e inicio con Windows en la bandeja del sistema.
- **Exportar como PNG.** Guarda el resultado exacto sin modificar tu escritorio actual.
- **12 fondos incluidos**, creados para lucir una unión continua.
- **Siete idiomas:** Español, English, Português, Deutsch, Русский, 简体中文 e हिन्दी, elegidos en el instalador (o al abrir la versión portable por primera vez).

<table>
  <tr>
    <td width="50%"><img src="docs/images/app-calibrate.jpg" alt="Calibrar pantallas: altura, marco y color por monitor"></td>
    <td width="50%"><img src="docs/images/enhance.jpg" alt="Ampliación estándar frente a la mejora con Nomos8kSC"></td>
  </tr>
  <tr>
    <td align="center">Calibra cada pantalla una vez</td>
    <td align="center">IA local: estándar vs. Nomos8kSC</td>
  </tr>
</table>

### Fondos incluidos

<img src="docs/images/wallpapers.jpg" alt="Los 12 fondos incluidos">

## Descargas

Versión **3.0.0-alpha.10** para Windows 10 y 11 (64 bits). Es una vista previa temprana: puede haber asperezas y cualquier reporte de fallo ayuda mucho.

| Paquete | Ideal para | Tamaño |
|---|---|---|
| [**Instalador** · WallpaperAlign-3.0.0-alpha.10-Setup.exe](https://github.com/kerfworks/wallpaper-align/releases/download/v3.0.0-alpha.10/WallpaperAlign-3.0.0-alpha.10-Setup.exe) | Se instala solo para tu usuario, sin permisos de administrador. Crea acceso en el menú Inicio y guarda tu biblioteca en `Imágenes\Wallpaper Align`. | 102 MB |
| [**Portable** · WallpaperAlign-3.0.0-alpha.10-portable.zip](https://github.com/kerfworks/wallpaper-align/releases/download/v3.0.0-alpha.10/WallpaperAlign-3.0.0-alpha.10-portable.zip) | Descomprimir y usar. Imágenes, ajustes y modelos se quedan dentro de su carpeta. | 109 MB |

Ambos incluyen el motor de IA y el recorrido inicial. Para comprobar una descarga, compárala con [SHA256SUMS.txt](https://github.com/kerfworks/wallpaper-align/releases/download/v3.0.0-alpha.10/SHA256SUMS.txt) usando `Get-FileHash <archivo>`.

## Preguntas frecuentes

**¿Necesita cuenta o conexión a internet?**
No. Wallpaper Align funciona sin conexión y no tiene cuentas, anuncios ni rastreo. La única conexión que hace es buscar actualizaciones: una vez al abrir y otra cada 24 h lee el pequeño archivo `latest.json` de los lanzamientos de este repositorio, sin enviar datos tuyos ni de tu PC. Puedes desactivarlo en Configuración → Buscar actualizaciones.

**¿Cómo funcionan las actualizaciones?**
La versión instalada se actualiza sola: cuando sale una versión nueva, Wallpaper Align te avisa, la descarga, verifica su firma y se reinicia. La versión portable solo te avisa que hay una nueva y abre la página de descargas; copia los archivos nuevos encima de tu carpeta y se conservan tus `Fondos` y `ajustes.json`.

**¿Se suben mis fotos para mejorarlas con IA?**
No. Los modelos corren en tu propio PC. Nada sale de tu equipo.

**¿Puede dañar la configuración de mi escritorio?**
Solo cambia el fondo a través de la API oficial de Windows. Si la aplicación falla a medias, restaura los fondos anteriores.

**Mis monitores son iguales y están a la misma altura. ¿La necesito?**
Si también comparten escala, el modo Expandir de Windows cumple bien. Wallpaper Align brilla cuando no coinciden, y aun así te da biblioteca, rotación y mejora con IA local.

## Apoyar

Wallpaper Align es gratis y seguirá siendo gratis. Si hace que tu escritorio se vea mejor, puedes [invitarle un café en Ko-fi](https://ko-fi.com/seamline). Dejar una estrella en el repositorio, compartirla con alguien que use dos pantallas o reportar un error ayuda igual.

<details>
<summary><b>Compilar desde el código</b></summary>
<br>

Windows x64, Rust con el toolchain `x86_64-pc-windows-gnu`, GCC UCRT64 y `windres`. Desde la raíz del repositorio en PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-tauri.ps1   # app en native-dist\
. .\env.ps1
$env:RC = "windres"
cargo test --release --locked
cargo test --release --locked --manifest-path desktop/Cargo.toml
cargo clippy --release --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1       # instalador y portable en paquetes\
```

`ui/` es la interfaz (HTML, CSS, JS), `desktop/` el cascarón Tauri 2 y `src/` el núcleo de renderizado en Rust. Guía para colaborar: [CONTRIBUTING.md](CONTRIBUTING.md) · Notas técnicas en español: [docs/desarrollo.md](docs/desarrollo.md).
</details>

## Créditos

Construida junto a [Claude](https://claude.com/claude-code), la IA de Anthropic, coautora de la mayor parte del código.

Modelos de IA: Nomos8kSC (CC BY 4.0), Real-ESRGAN x4plus, digital-art y upscayl-lite (BSD-3), ejecutados con [ncnn](https://github.com/Tencent/ncnn). Avisos completos en [LICENCIAS-TERCEROS.txt](LICENCIAS-TERCEROS.txt). Wallpaper Align es software libre bajo [GNU GPL v3](LICENSE): úsala, estúdiala, modifícala y compártela, siempre que lo que compartas siga siendo libre.
