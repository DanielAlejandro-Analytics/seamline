$ErrorActionPreference='Stop'
. "$PSScriptRoot\env.ps1"
if(Test-Path "$PSScriptRoot\.tools\ucrt64\bin\windres.exe"){
    $env:PATH="$PSScriptRoot\.tools\ucrt64\bin;$env:PATH"
    $env:RC="windres"
}
Push-Location $PSScriptRoot
try {
    cargo build --manifest-path desktop/Cargo.toml --locked --release
    if($LASTEXITCODE){throw 'Tauri build failed'}
    $out="$PSScriptRoot\native-dist"
    New-Item -ItemType Directory -Force $out | Out-Null
    Copy-Item desktop\target\release\wallpaper-align.exe "$out\WallpaperAlign.exe" -Force
    $loader=Get-ChildItem desktop\target\release\build\webview2-com-sys*\*\out\x64\WebView2Loader.dll |Select-Object -First 1
    if(!$loader){throw 'WebView2Loader missing'}
    Copy-Item $loader.FullName $out -Force
    if(!(Test-Path "$out\Fondos")){
        New-Item -ItemType Directory "$out\Fondos" | Out-Null
        Copy-Item samples\*.jpg "$out\Fondos"
    }
    # Motor y modelos privados: se copian de la carpeta local recursos si existen; nunca van a Git ni al paquete básico.
    foreach($item in 'ncnn.dll','modelos'){
        if((Test-Path "$PSScriptRoot\recursos\$item") -and !(Test-Path "$out\$item")){Copy-Item -Recurse "$PSScriptRoot\recursos\$item" $out}
    }
    # La carpeta de desarrollo es portable: sus datos se quedan aquí (ver data() en main.rs).
    if(!(Test-Path "$out\portable.txt")){Set-Content "$out\portable.txt" 'Wallpaper Align portable: los datos se guardan en esta carpeta.' -Encoding utf8}
    Write-Output "OK $out\WallpaperAlign.exe"
} finally { Pop-Location }
