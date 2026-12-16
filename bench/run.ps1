param([string]$Classic,[switch]$Direct)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $root=if($Classic){(Resolve-Path $Classic).Path}else{(Resolve-Path ..\app).Path}
    if(!$Classic){ Copy-Item ..\dist\seamline_core.dll . -Force }
    $source=(Get-ChildItem "$root\*.cs").FullName
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /optimize+ /main:MeasureSpan /out:MeasureSpan.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll $source MeasureSpan.cs "/resource:$root\Languages.tsv,Languages.tsv"
    if($LASTEXITCODE){throw 'Compilation failed'}
    if($Direct){.\MeasureSpan.exe direct}else{.\MeasureSpan.exe}
    if($LASTEXITCODE){throw 'Benchmark failed'}
} finally { Pop-Location }

