# Solo para el proceso actual. También se admite una instalación externa de Cargo.
$toolsDir = if (Test-Path "$PSScriptRoot\.tools\cargo\bin\cargo.exe") {
    "$PSScriptRoot\.tools"
} elseif ($env:WALLPAPER_ALIGN_TOOLS_DIR -and (Test-Path "$env:WALLPAPER_ALIGN_TOOLS_DIR\cargo\bin\cargo.exe")) {
    $env:WALLPAPER_ALIGN_TOOLS_DIR
} else {
    $null
}
if ($toolsDir) {
    $env:RUSTUP_HOME = "$toolsDir\rustup"
    $env:CARGO_HOME = "$toolsDir\cargo"
    $env:PATH = "$env:CARGO_HOME\bin;$env:PATH"
    if (Test-Path "$toolsDir\ucrt64\bin") {
        $env:PATH = "$toolsDir\ucrt64\bin;$env:PATH"
    }
}
if (!(Get-Command cargo -ErrorAction SilentlyContinue)) { throw 'Rust x64 / Cargo required' }
