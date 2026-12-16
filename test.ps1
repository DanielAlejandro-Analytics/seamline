$ErrorActionPreference='Stop'
. "$PSScriptRoot\env.ps1"
Push-Location $PSScriptRoot
try {
    cargo fmt --check
    if($LASTEXITCODE){throw 'rustfmt'}
    cargo clippy --locked --all-targets -- -D warnings
    if($LASTEXITCODE){throw 'Clippy'}
    cargo build --locked --release
    if($LASTEXITCODE){throw 'Rust build'}
    cargo test --locked --release
    if($LASTEXITCODE){throw 'Rust tests'}
    if(!(Test-Path dist\seamline_core.dll)){throw 'Run build.ps1 first'}
    if((Get-FileHash dist\seamline_core.dll).Hash -ne (Get-FileHash target\release\seamline_core.dll).Hash){throw 'Rebuild dist'}
    foreach($lang in 'es','en','pt','hi'){
        powershell -NoProfile -ExecutionPolicy Bypass -File .\app\tests\regression.ps1 -Language $lang
        if($LASTEXITCODE){throw "Regression failed: $lang"}
    }
} finally { Pop-Location }

