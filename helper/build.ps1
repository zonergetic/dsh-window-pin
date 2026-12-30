# Build DshPin.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No extra dependency or SDK is required.
$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$out = Join-Path $dir "DshPin.exe"
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    "/out:$out" `
    "/win32manifest:$(Join-Path $dir 'app.manifest')" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    (Join-Path $dir "DshPin.cs")

if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
Write-Host "Built: $out"
Get-Item -LiteralPath $out | Select-Object FullName, Length, LastWriteTime | Format-List
