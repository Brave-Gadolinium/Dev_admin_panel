param(
    [switch]$Tests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) {
    throw 'C# compiler (.NET Framework 4.x) was not found.'
}

$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
$assets = Join-Path $root 'assets'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$exe = Join-Path $dist 'Pult.exe'
$icon = Join-Path $assets 'app.ico'
$manifest = Join-Path $src 'app.manifest'
$files = Get-ChildItem -LiteralPath $src -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }
$refs = @(
    'System.dll',
    'System.Core.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    'System.Web.Extensions.dll'
)
$arguments = @(
    '/nologo',
    '/utf8output',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/debug-',
    '/langversion:5',
    '/codepage:65001',
    "/out:$exe",
    "/win32icon:$icon",
    "/win32manifest:$manifest"
)
foreach ($ref in $refs) { $arguments += "/r:$ref" }
$arguments += $files

Write-Host 'Building Pult.exe...'
$output = & $csc @arguments 2>&1
if ($LASTEXITCODE -ne 0) {
    $output | ForEach-Object { Write-Host $_ }
    throw "Build failed (exit code $LASTEXITCODE)."
}
if ($output) { $output | ForEach-Object { Write-Host $_ } }
Copy-Item -LiteralPath (Join-Path $src 'Pult.exe.config') -Destination (Join-Path $dist 'Pult.exe.config') -Force

$info = Get-Item -LiteralPath $exe
Write-Host ("Built: {0} ({1:N0} bytes)" -f $info.FullName, $info.Length)

if ($Tests) {
    & (Join-Path $root 'tests\run-tests.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}
