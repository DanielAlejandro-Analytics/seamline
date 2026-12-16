$ErrorActionPreference='Stop'
. "$PSScriptRoot\env.ps1"
Push-Location $PSScriptRoot
try {
    cargo build --release --locked
    if($LASTEXITCODE){throw 'Rust build failed'}
    New-Item -ItemType Directory -Force dist | Out-Null
    Copy-Item target\release\seamline_core.dll dist -Force
    & .\app\build.ps1
    if($LASTEXITCODE){throw 'WinForms build failed'}
} finally { Pop-Location }

