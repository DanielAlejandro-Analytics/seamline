# Compila ..\dist\DuoFondos.exe con el compilador de C# que ya trae Windows (.NET Framework 4.8). No instala nada.
# Para "Mejorar Ã—4" necesita junto al .exe: ncnn.dll (x64, release oficial de Tencent/ncnn) y la carpeta modelos\.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Set-Location $PSScriptRoot
& $csc /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /win32manifest:app.manifest /out:..\dist\DuoFondos.exe `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll Program.cs RustRenderer.cs Upscaler.cs Ui.cs Studio.cs Progress.cs Library.cs Compare.cs Gallery.cs Editor.cs Rotation.cs Support.cs Models.cs Language.cs /resource:Languages.tsv,Languages.tsv /resource:Studio.png,Studio.png
if ($LASTEXITCODE -ne 0) { throw 'C# build failed' }
$p = Start-Process .\..\dist\DuoFondos.exe -ArgumentList '--selftest' -Wait -PassThru
if ($p.ExitCode -ne 0) { Write-Error "Autoprueba fallÃ³ (cÃ³digo $($p.ExitCode))"; exit 1 }
"OK: ..\dist\DuoFondos.exe compilado y autoprueba superada"
