$ErrorActionPreference='Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'tauri-dist'
New-Item -ItemType Directory -Force $out | Out-Null
$files = (Get-ChildItem "$root\app\*.cs" -File).FullName
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:exe /platform:x64 /optimize+ /main:MainForm "/out:$out\DuoBridge.exe" "/win32manifest:$root\app\app.manifest" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll /r:System.Web.Extensions.dll "/resource:$root\app\Languages.tsv,Languages.tsv" $files "$PSScriptRoot\Bridge.cs"
if ($LASTEXITCODE) {throw 'DuoBridge build failed'}
