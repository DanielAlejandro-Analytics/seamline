# Genera en paquetes\ la versión portable (.zip) y el instalador (Setup.exe).
# -SinModelos deja fuera los modelos de IA (para publicar, hasta revisar sus licencias).
param([switch]$SinModelos)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\env.ps1"
$env:PATH="$PSScriptRoot\.tools\ucrt64\bin;$env:PATH";$env:RC='windres'
Push-Location $PSScriptRoot
try {
    $version=(Get-Content desktop\tauri.conf.json -Raw|ConvertFrom-Json).version
    # Lo que acompaña al .exe en los dos paquetes: motor de IA, cargador de WebView2 y modelos.
    $extra='desktop\paquete'
    if(Test-Path $extra){Remove-Item $extra -Recurse -Force}
    New-Item -ItemType Directory "$extra\modelos" -Force|Out-Null
    Copy-Item tauri-dist\ncnn.dll $extra
    if(!$SinModelos){Copy-Item tauri-dist\modelos\*.param,tauri-dist\modelos\*.bin "$extra\modelos"}

    # El instalador compila el .exe en release; el WebView2Loader sale de esa compilación.
    cargo build --manifest-path desktop/Cargo.toml --locked --release
    if($LASTEXITCODE){throw 'Compilación fallida'}
    $loader=Get-ChildItem desktop\target\release\build\webview2-com-sys*\*\out\x64\WebView2Loader.dll|Select-Object -First 1
    if(!$loader){throw 'Falta WebView2Loader.dll'}
    Copy-Item $loader.FullName $extra

    Push-Location desktop
    try { cargo tauri build --config tauri.bundle.json; if($LASTEXITCODE){throw 'Instalador fallido'} } finally { Pop-Location }

    $out="$PSScriptRoot\paquetes";New-Item -ItemType Directory $out -Force|Out-Null
    $tag=if($SinModelos){'-sin-modelos'}else{''}
    $setup=Get-ChildItem desktop\target\release\bundle\nsis\*setup.exe|Sort-Object LastWriteTime|Select-Object -Last 1
    Copy-Item $setup.FullName "$out\Seamline-$version$tag-Setup.exe" -Force

    # Portable: misma compilación, con portable.txt y las fotos de ejemplo.
    $tmp="$out\portable-tmp";if(Test-Path $tmp){Remove-Item $tmp -Recurse -Force}
    New-Item -ItemType Directory "$tmp\Seamline\Fondos" -Force|Out-Null
    Copy-Item desktop\target\release\Seamline.exe "$tmp\Seamline\Seamline.exe"
    Copy-Item "$extra\*" "$tmp\Seamline" -Recurse
    Copy-Item samples\*.jpg "$tmp\Seamline\Fondos"
    Copy-Item native-dist\portable.txt "$tmp\Seamline" -ErrorAction SilentlyContinue
    if(!(Test-Path "$tmp\Seamline\portable.txt")){Set-Content "$tmp\Seamline\portable.txt" 'Seamline portable: los datos se guardan en esta carpeta.' -Encoding utf8}
    $zip="$out\Seamline-$version$tag-portable.zip";if(Test-Path $zip){Remove-Item $zip}
    Compress-Archive "$tmp\Seamline" $zip
    Remove-Item $tmp -Recurse -Force
    Get-ChildItem $out|Select-Object Name,@{n='MB';e={[math]::Round($_.Length/1MB,1)}}|Format-Table|Out-String
} finally { Pop-Location }
