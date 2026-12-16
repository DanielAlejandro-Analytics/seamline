param([ValidateSet('es','en','pt','hi')][string]$Language='es')
# Pruebas aisladas. El ejecutable de prueba solo se compila con un escritorio simulado.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dir = Join-Path ([IO.Path]::GetTempPath()) ('DuoTest-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Push-Location $dir
try {
    Copy-Item "$root\..\dist\seamline_core.dll" .
    if (Test-Path "$root\..\dist\ncnn.dll") { Copy-Item "$root\..\dist\ncnn.dll" . }
    if (Test-Path "$root\..\dist\modelos") { Copy-Item "$root\..\dist\modelos" . -Recurse }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /define:REGRESSION /main:Regression /out:Test.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll "$root\Program.cs" "$root\RustRenderer.cs" "$root\Ui.cs" "$root\Studio.cs" "$root\Progress.cs" "$root\Library.cs" "$root\Compare.cs" "$root\Gallery.cs" "$root\Editor.cs" "$root\Rotation.cs" "$root\Support.cs" "$root\Models.cs" "$root\Language.cs" "/resource:$root\Languages.tsv,Languages.tsv" "/resource:$root\Studio.png,Studio.png" "$root\Upscaler.cs" "$PSScriptRoot\Regression.cs" "$PSScriptRoot\Displays.cs"
    if ($LASTEXITCODE) { throw 'Error de compilación' }
    & .\Test.exe $Language
    if ($LASTEXITCODE) { throw 'Falló la regresión' }
} finally {
    Pop-Location
    $resolved = (Resolve-Path -LiteralPath $dir).Path
    if ($resolved -eq $dir -and (Split-Path $resolved -Leaf) -match '^DuoTest-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolved -Force -Recurse
    }
}
