$ErrorActionPreference = 'Stop'
$tests = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $tests
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$bin = Join-Path $tests 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$exe = Join-Path $bin 'PultTests.exe'
$sources = @(
    'Models.cs', 'JsonUtil.cs', 'Stores.cs', 'GitChecker.cs',
    'NativeProcess.cs', 'ProcessTree.cs', 'NetworkMonitor.cs', 'ProcessManager.cs', 'WebEndpoint.cs'
) | ForEach-Object { Join-Path (Join-Path $root 'src') $_ }
$sources += Join-Path $tests 'PultTests.cs'
$argsList = @(
    '/nologo', '/utf8output', '/target:exe', '/platform:anycpu', '/optimize+', '/debug-',
    '/langversion:5', '/codepage:65001', "/out:$exe",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Web.Extensions.dll'
) + $sources

$build = & $csc @argsList 2>&1
if ($LASTEXITCODE -ne 0) {
    $build | ForEach-Object { Write-Host $_ }
    exit 1
}
if ($build) { $build | ForEach-Object { Write-Host $_ } }
& $exe (Join-Path $tests 'fixtures')
$code = $LASTEXITCODE
if ($code -ne 0) { exit $code }

Write-Host ''
Write-Host 'Launcher integration tests'
& node (Join-Path $tests 'launcher-tests.js')
exit $LASTEXITCODE
