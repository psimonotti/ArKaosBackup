# Builds ArKaosBackup.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# Nothing to install: the executable runs on any Windows 10/11 (which includes .NET Framework 4.8).
#   powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw ".NET Framework 4 C# compiler not found." }

$dist = Join-Path $here 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist 'ArKaosBackup.exe'
$sources = Get-ChildItem (Join-Path $here 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$refs = 'System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xml.dll','System.Xml.Linq.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll'

# User guide: guide\ArKaosBackup_Guide.html with its images (src="../docs/x.png") inlined, embedded in the exe.
# The program writes it into the backup zip together with itself.
$guideSrc = Join-Path $here 'guide\ArKaosBackup_Guide.html'
$obj = Join-Path $here 'obj'
New-Item -ItemType Directory -Force $obj | Out-Null
$guideOut = Join-Path $obj 'ArKaosBackup_Guide.html'
$html = [IO.File]::ReadAllText($guideSrc, [Text.Encoding]::UTF8)
$html = [regex]::Replace($html, 'src="\.\./docs/([^"]+\.png)"', {
    param($m)
    $img = Join-Path $here ('docs\' + $m.Groups[1].Value)
    if (-not (Test-Path $img)) { throw "Guide image not found: $img" }
    'src="data:image/png;base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($img)) + '"'
})
[IO.File]::WriteAllText($guideOut, $html, (New-Object Text.UTF8Encoding $false))

$cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/utf8output', '/codepage:65001',
    "/out:$out", "/win32manifest:$(Join-Path $here 'app.manifest')", "/resource:$guideOut,ArKaosBackup.Guide.html") +
    ($refs | ForEach-Object { "/reference:$_" }) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
Write-Host "OK: $out ($([math]::Round((Get-Item $out).Length/1KB)) KB)"
