# Builds the program together with the tests using the built-in .NET Framework compiler
# and runs them. Exit code 0 means all tests passed.

$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw '.NET Framework 4.x compiler not found (csc.exe).' }

$sources = @()
$sources += @(Get-ChildItem -Path (Join-Path $Root 'src') -Recurse -Filter *.cs | ForEach-Object { $_.FullName })
$sources += @(Get-ChildItem -Path $PSScriptRoot -Filter *.cs | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) { throw 'No source files found.' }

$exe = Join-Path $env:TEMP ("WindowsCleaner.Tests." + [Guid]::NewGuid().ToString('N') + ".exe")

& $csc /nologo /target:exe /optimize+ /codepage:65001 `
    /main:WindowsCleaner.Tests.TestRunner `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    /reference:System.Management.dll `
    "/out:$exe" $sources
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }

try {
    & $exe
    $code = $LASTEXITCODE
}
finally {
    Remove-Item -Force $exe -ErrorAction SilentlyContinue
}
exit $code
