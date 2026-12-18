# Genera el paquete MSIX de Wallpaper Align para Microsoft Store en paquetes-store\.
# Ejemplo de prueba: .\package-store.ps1
# Ejemplo Partner Center: .\package-store.ps1 -Version 3.0.7.0 -PackageName "<Identity.Name>" -Publisher "<Identity.Publisher>" -PublisherDisplayName "<DisplayName>"
param(
    [string]$Version = '3.0.7.0',
    [string]$PackageName = 'WallpaperAlign.TestPreview',
    [string]$Publisher = 'CN=WallpaperAlignTest',
    [string]$PublisherDisplayName = 'Wallpaper Align',
    [string]$SdkBinDir = $env:WALLPAPER_ALIGN_SDK_BIN,
    [string]$TauriDistDir = $env:WALLPAPER_ALIGN_TAURI_DIST,
    [switch]$SinModelos,
    [switch]$SelfSign
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+\.\d+$') {
    throw "Version invalida '$Version'. Debe tener 4 bloques numericos (ej. 3.0.7.0)."
}

. "$PSScriptRoot\env.ps1"
if (Get-Command windres -ErrorAction SilentlyContinue) {
    $env:RC = 'windres'
}

if (-not $TauriDistDir) {
    $TauriDistDir = Join-Path $PSScriptRoot 'tauri-dist'
}
if (-not (Test-Path (Join-Path $TauriDistDir 'ncnn.dll'))) {
    throw "Falta ncnn.dll en '$TauriDistDir'. Define -TauriDistDir o WALLPAPER_ALIGN_TAURI_DIST."
}

function Find-SdkTool([string]$Name, [string]$PreferredDir) {
    if ($PreferredDir) {
        $cand = Join-Path $PreferredDir $Name
        if (Test-Path $cand) { return $cand }
    }
    $cmd = Get-Command $Name -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kitsRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    if (Test-Path $kitsRoot) {
        $found = Get-ChildItem $kitsRoot -Recurse -Filter $Name -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

$makeappx = Find-SdkTool 'makeappx.exe' $SdkBinDir
if (-not $makeappx) {
    throw 'No se encontro makeappx.exe. Instala Windows SDK Build Tools o pasa -SdkBinDir.'
}

$toolsCargo = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $PSScriptRoot '.tools\cargo' }
$env:RUSTFLAGS = "--remap-path-prefix=$PSScriptRoot=wallpaper-align --remap-path-prefix=$toolsCargo\registry=registry"

Push-Location $PSScriptRoot
try {
    Write-Output '==> Compilando Wallpaper Align (edicion Microsoft Store, feature store)...'
    cargo build --manifest-path desktop/Cargo.toml --locked --release --no-default-features --features store
    if ($LASTEXITCODE) { throw 'Compilacion fallida (Store)' }

    $exe = Join-Path $PSScriptRoot 'desktop\target\release\wallpaper-align.exe'
    $loader = Get-ChildItem (Join-Path $PSScriptRoot 'desktop\target\release\build\webview2-com-sys*\*\out\x64\WebView2Loader.dll') | Select-Object -First 1
    if (-not $loader) { throw 'Falta WebView2Loader.dll' }

    $outRoot = Join-Path $PSScriptRoot 'paquetes-store'
    $layout = Join-Path $outRoot 'layout'
    $verify = Join-Path $outRoot 'verificacion'
    if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
    if (Test-Path $verify) { Remove-Item $verify -Recurse -Force }
    New-Item -ItemType Directory "$layout\modelos", "$layout\Assets" -Force | Out-Null

    Copy-Item $exe (Join-Path $layout 'WallpaperAlign.exe') -Force
    Copy-Item $loader.FullName $layout -Force
    Copy-Item (Join-Path $TauriDistDir 'ncnn.dll') $layout -Force
    Copy-Item (Join-Path $PSScriptRoot 'LICENCIAS-TERCEROS.txt') $layout -Force
    Copy-Item (Join-Path $PSScriptRoot 'samples') (Join-Path $layout 'Ejemplos') -Recurse

    if (-not $SinModelos) {
        foreach ($m in 'nomos8ksc-4x', 'realesrgan-4x', 'digital-art-4x', 'upscayl-lite-4x') {
            Copy-Item (Join-Path $TauriDistDir "modelos\$m.param"), (Join-Path $TauriDistDir "modelos\$m.bin") "$layout\modelos"
        }
    }

    Get-ChildItem (Join-Path $PSScriptRoot 'store\assets\*.png') |
        Where-Object { $_.Name -ne 'StoreListing-300x300.png' } |
        ForEach-Object { Copy-Item $_.FullName "$layout\Assets" -Force }

    $tplPath = Join-Path $PSScriptRoot 'store\AppxManifest.template.xml'
    $manifest = [IO.File]::ReadAllText($tplPath, [System.Text.Encoding]::UTF8)
    $manifest = $manifest.Replace('{{PACKAGE_NAME}}', $PackageName).Replace('{{PUBLISHER}}', $Publisher).Replace('{{PUBLISHER_DISPLAY_NAME}}', $PublisherDisplayName).Replace('{{VERSION}}', $Version)
    [IO.File]::WriteAllText((Join-Path $layout 'AppxManifest.xml'), $manifest, (New-Object System.Text.UTF8Encoding($false)))

    $tag = if ($SinModelos) { '-sin-modelos' } else { '' }
    $msixPath = Join-Path $outRoot "WallpaperAlign-$Version$tag.msix"
    if (Test-Path $msixPath) { Remove-Item $msixPath -Force }

    Write-Output "==> Empaquetando MSIX: $msixPath"
    & $makeappx pack /o /d $layout /p $msixPath
    if ($LASTEXITCODE) { throw 'makeappx pack fallo' }

    Write-Output '==> Verificando paquete (makeappx unpack)...'
    & $makeappx unpack /o /p $msixPath /d $verify
    if ($LASTEXITCODE) { throw 'makeappx unpack fallo' }

    if ($SelfSign) {
        $signtool = Find-SdkTool 'signtool.exe' $SdkBinDir
        if (-not $signtool) { throw 'Falta signtool.exe para -SelfSign.' }
        $pfx = Join-Path $outRoot 'WallpaperAlignTest.pfx'
        $cer = Join-Path $outRoot 'WallpaperAlignTest.cer'
        $pwdPlain = 'WallpaperAlignTest!'
        $pwd = ConvertTo-SecureString -String $pwdPlain -Force -AsPlainText
        $cert = New-SelfSignedCertificate -Type Custom -Subject $Publisher -KeyUsage DigitalSignature -FriendlyName 'Wallpaper Align Local Test' -CertStoreLocation 'Cert:\CurrentUser\My' -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
        Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $pwd | Out-Null
        Export-Certificate -Cert $cert -FilePath $cer | Out-Null
        & $signtool sign /fd SHA256 /f $pfx /p $pwdPlain $msixPath
        if ($LASTEXITCODE) { throw 'signtool fallo' }
        Write-Output "Certificado de prueba generado (NO instalado en Trusted Root): $cer"
        Write-Output "Para instalar en prueba local (PowerShell como admin): Import-Certificate -FilePath `"$cer`" -CertStoreLocation Cert:\LocalMachine\Root"
    }

    $hash = (Get-FileHash $msixPath -Algorithm SHA256).Hash
    $mb = [math]::Round((Get-Item $msixPath).Length / 1MB, 1)
    Write-Output "OK: $msixPath ($mb MB) | SHA256: $hash"
} finally {
    Pop-Location
}
