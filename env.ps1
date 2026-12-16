# Solo para el proceso actual. También se admite una instalación externa de Cargo.
if (Test-Path "$PSScriptRoot\.tools\cargo\bin\cargo.exe") {
    $env:RUSTUP_HOME="$PSScriptRoot\.tools\rustup"
    $env:CARGO_HOME="$PSScriptRoot\.tools\cargo"
    $env:PATH="$env:CARGO_HOME\bin;$env:PATH"
}
if (!(Get-Command cargo -ErrorAction SilentlyContinue)) {throw 'Rust x64 / Cargo required'}

