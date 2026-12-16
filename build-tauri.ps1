$ErrorActionPreference='Stop'
. "$PSScriptRoot\env.ps1"
if(Test-Path "$PSScriptRoot\.tools\ucrt64\bin\windres.exe"){
    $env:PATH="$PSScriptRoot\.tools\ucrt64\bin;$env:PATH"
    $env:RC="windres"
}
Push-Location $PSScriptRoot
try {
    & .\bridge\build.ps1
    cargo build --manifest-path desktop/Cargo.toml --locked --release
    if($LASTEXITCODE){throw 'Tauri build failed'}
    $out="$PSScriptRoot\tauri-dist"
    Copy-Item desktop\target\release\duo-tauri.exe "$out\DuoFondosTauri.exe" -Force
    $loader=Get-ChildItem desktop\target\release\build\webview2-com-sys*\*\out\x64\WebView2Loader.dll |Select-Object -First 1
    if(!$loader){throw 'WebView2Loader missing'}
    Copy-Item $loader.FullName $out -Force
    if(!(Test-Path "$out\Fondos")){
        New-Item -ItemType Directory "$out\Fondos" | Out-Null
        Copy-Item samples\*.jpg "$out\Fondos"
    }
    Write-Output "OK $out\DuoFondosTauri.exe"
} finally { Pop-Location }
