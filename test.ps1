$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\env.ps1"
if (Get-Command windres -ErrorAction SilentlyContinue) {
    $env:RC = 'windres'
}
Push-Location $PSScriptRoot
try {
    Write-Output '==> cargo fmt --check (core + desktop)'
    cargo fmt --check
    if ($LASTEXITCODE) { throw 'rustfmt failed (core)' }
    cargo fmt --manifest-path desktop/Cargo.toml --check
    if ($LASTEXITCODE) { throw 'rustfmt failed (desktop)' }

    Write-Output '==> cargo clippy (core + desktop)'
    cargo clippy --locked --all-targets -- -D warnings
    if ($LASTEXITCODE) { throw 'Clippy failed (core)' }
    cargo clippy --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings
    if ($LASTEXITCODE) { throw 'Clippy failed (desktop)' }

    Write-Output '==> cargo test --locked --release (core + desktop)'
    cargo test --locked --release
    if ($LASTEXITCODE) { throw 'Rust tests failed (core)' }
    cargo test --locked --release --manifest-path desktop/Cargo.toml
    if ($LASTEXITCODE) { throw 'Rust tests failed (desktop)' }

    Write-Output 'OK: all Rust fmt, clippy, and release tests passed.'
} finally {
    Pop-Location
}
