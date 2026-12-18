# Genera en paquetes\ la versión portable (.zip) y el instalador (Setup.exe).
# -SinModelos deja fuera los modelos de IA.
# Solo van modelos con licencia que permite redistribuir con donaciones (ver LICENCIAS-TERCEROS.txt);
# Remacri y UltraSharp (CC BY-NC-SA) ya no están en el catálogo; si aparecen en recursos, no se copian.
# -Notas: texto que ve el usuario en el aviso de actualización (va en latest.json).
param([switch]$SinModelos,[string]$Notas='',[string]$KeyPath=$env:WALLPAPER_ALIGN_UPDATER_KEY)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\env.ps1"
$env:PATH="$PSScriptRoot\.tools\ucrt64\bin;$env:PATH";$env:RC='windres'
# Sin rutas de esta PC dentro del .exe publicado.
$env:RUSTFLAGS="--remap-path-prefix=$PSScriptRoot=wallpaper-align --remap-path-prefix=$PSScriptRoot\.tools\cargo\registry=registry"
Push-Location $PSScriptRoot
try {
    $version=(Get-Content desktop\tauri.conf.json -Raw|ConvertFrom-Json).version
    # Lo que acompaña al .exe en los dos paquetes: motor de IA, cargador de WebView2, licencias y modelos.
    $extra='desktop\paquete'
    if(Test-Path $extra){Remove-Item $extra -Recurse -Force}
    New-Item -ItemType Directory "$extra\modelos" -Force|Out-Null
    Copy-Item recursos\ncnn.dll,LICENCIAS-TERCEROS.txt $extra
    # Fondos incluidos: la app los copia a la biblioteca la primera vez que la crea.
    Copy-Item samples $extra\Ejemplos -Recurse
    if(!$SinModelos){
        foreach($m in 'nomos8ksc-4x','realesrgan-4x','digital-art-4x','upscayl-lite-4x'){Copy-Item "recursos\modelos\$m.param","recursos\modelos\$m.bin" "$extra\modelos"}
    }

    # El instalador compila el .exe en release; el WebView2Loader sale de esa compilación.
    cargo build --manifest-path desktop/Cargo.toml --locked --release
    if($LASTEXITCODE){throw 'Compilación fallida'}
    $loader=Get-ChildItem desktop\target\release\build\webview2-com-sys*\*\out\x64\WebView2Loader.dll|Select-Object -First 1
    if(!$loader){throw 'Falta WebView2Loader.dll'}
    Copy-Item $loader.FullName $extra

    Push-Location desktop
    # Firma del actualizador: la clave privada vive fuera del repo. Sin ella no hay actualizaciones.
    $key=if($KeyPath){$KeyPath}else{Join-Path (Split-Path $PSScriptRoot -Parent) 'claves-wallpaper-align\updater.key'}
    if(!(Test-Path $key)){throw 'Falta la clave del actualizador. Pasa -KeyPath o define WALLPAPER_ALIGN_UPDATER_KEY.'}
    $env:TAURI_SIGNING_PRIVATE_KEY=Get-Content $key -Raw;$env:TAURI_SIGNING_PRIVATE_KEY_PASSWORD=''
    try { cargo tauri build --config tauri.bundle.json; if($LASTEXITCODE){throw 'Instalador fallido'} } finally { Pop-Location }

    $out="$PSScriptRoot\paquetes";New-Item -ItemType Directory $out -Force|Out-Null
    $tag=if($SinModelos){'-sin-modelos'}else{''}
    $setup=Get-ChildItem desktop\target\release\bundle\nsis\*setup.exe|Sort-Object LastWriteTime|Select-Object -Last 1
    $setupName="WallpaperAlign-$version$tag-Setup.exe"
    Copy-Item $setup.FullName "$out\$setupName" -Force
    # latest.json: lo que la app instalada lee para saber si hay versión nueva.
    $sig=(Get-Content "$($setup.FullName).sig" -Raw).Trim()
    $latest=[ordered]@{version=$version;notes=$Notas;pub_date=(Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ');platforms=@{'windows-x86_64'=@{signature=$sig;url="https://github.com/kerfworks/wallpaper-align/releases/download/v$version/$setupName"}}}
    [IO.File]::WriteAllText("$out\latest.json",($latest|ConvertTo-Json -Depth 5))

    # Portable: misma compilación, con portable.txt y las fotos de ejemplo.
    $tmp="$out\portable-tmp";if(Test-Path $tmp){Remove-Item $tmp -Recurse -Force}
    New-Item -ItemType Directory "$tmp\Wallpaper Align" -Force|Out-Null
    Copy-Item desktop\target\release\WallpaperAlign.exe "$tmp\Wallpaper Align\WallpaperAlign.exe"
    Copy-Item "$extra\*" "$tmp\Wallpaper Align" -Recurse
    Copy-Item native-dist\portable.txt "$tmp\Wallpaper Align" -ErrorAction SilentlyContinue
    if(!(Test-Path "$tmp\Wallpaper Align\portable.txt")){Set-Content "$tmp\Wallpaper Align\portable.txt" 'Wallpaper Align portable: los datos se guardan en esta carpeta.' -Encoding utf8}
    $zip="$out\WallpaperAlign-$version$tag-portable.zip";if(Test-Path $zip){Remove-Item $zip}
    Compress-Archive "$tmp\Wallpaper Align" $zip
    Remove-Item $tmp -Recurse -Force
    Get-ChildItem $out|Select-Object Name,@{n='MB';e={[math]::Round($_.Length/1MB,1)}}|Format-Table|Out-String
} finally { Pop-Location }
