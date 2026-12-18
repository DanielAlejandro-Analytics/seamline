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

    Write-Output '==> cargo clippy (core + desktop default + desktop store)'
    cargo clippy --locked --all-targets -- -D warnings
    if ($LASTEXITCODE) { throw 'Clippy failed (core)' }
    cargo clippy --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings
    if ($LASTEXITCODE) { throw 'Clippy failed (desktop default)' }
    cargo clippy --locked --manifest-path desktop/Cargo.toml --no-default-features --features store --all-targets -- -D warnings
    if ($LASTEXITCODE) { throw 'Clippy failed (desktop store)' }

    Write-Output '==> cargo test --locked --release (core + desktop default + desktop store)'
    cargo test --locked --release
    if ($LASTEXITCODE) { throw 'Rust tests failed (core)' }
    cargo test --locked --release --manifest-path desktop/Cargo.toml
    if ($LASTEXITCODE) { throw 'Rust tests failed (desktop default)' }
    cargo test --locked --release --manifest-path desktop/Cargo.toml --no-default-features --features store
    if ($LASTEXITCODE) { throw 'Rust tests failed (desktop store)' }

    Write-Output 'OK: all Rust fmt, clippy, and dual (default + store) release tests passed.'
} finally {
    Pop-Location
}
