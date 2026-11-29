# Windows Cleaner installer.
# Local:  double-click install.cmd
# Remote: irm https://raw.githubusercontent.com/Yury93/windows-cleaner/main/install.ps1 | iex

$ErrorActionPreference = 'Stop'
$AppName = 'WindowsCleaner'
$Dest    = Join-Path $env:LOCALAPPDATA $AppName
$Exe     = Join-Path $Dest "$AppName.exe"
$RawBase = 'https://raw.githubusercontent.com/Yury93/windows-cleaner/main'
$RawUrl  = "$RawBase/src/WindowsCleaner.cs"

# 1. Source file: next to this script, or download from GitHub.
$src = $null
if ($PSScriptRoot) {
    $candidate = Join-Path $PSScriptRoot 'src\WindowsCleaner.cs'
    if (Test-Path $candidate) { $src = $candidate }
}
if (-not $src) {
    Write-Host 'Downloading source from GitHub...'
    $src = Join-Path $env:TEMP 'WindowsCleaner.cs'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -UseBasicParsing -Uri $RawUrl -OutFile $src
}

# 1b. Manifest and icon: next to this script, or download from GitHub.
$Manifest = $null
$IconFile = $null
if ($PSScriptRoot) {
    $m = Join-Path $PSScriptRoot 'src\app.manifest'
    if (Test-Path $m) { $Manifest = $m }
    $i = Join-Path $PSScriptRoot 'src\WindowsCleaner.ico'
    if (Test-Path $i) { $IconFile = $i }
}
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
if (-not $Manifest) {
    Write-Host 'Downloading manifest from GitHub...'
    $Manifest = Join-Path $env:TEMP 'WindowsCleaner.manifest'
    Invoke-WebRequest -UseBasicParsing -Uri "$RawBase/src/app.manifest" -OutFile $Manifest
}
if (-not $IconFile) {
    Write-Host 'Downloading icon from GitHub...'
    $IconFile = Join-Path $env:TEMP 'WindowsCleaner.ico'
    Invoke-WebRequest -UseBasicParsing -Uri "$RawBase/src/WindowsCleaner.ico" -OutFile $IconFile
}

# 2. Built-in C# compiler from .NET Framework 4.x (ships with Windows 10/11).
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw '.NET Framework 4.x compiler not found (csc.exe).' }

# 3. Stop a running copy so the exe can be replaced.
Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

New-Item -ItemType Directory -Force -Path $Dest | Out-Null

Write-Host 'Building...'
& $csc /nologo /target:winexe /optimize+ /codepage:65001 `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    /reference:System.Management.dll `
    "/win32manifest:$Manifest" "/win32icon:$IconFile" `
    "/out:$Exe" $src
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

# Long path support for .NET Framework.
$config = @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <runtime>
    <AppContextSwitchOverrides value="Switch.System.IO.UseLegacyPathHandling=false;Switch.System.IO.BlockLongPaths=false" />
  </runtime>
</configuration>
'@
Set-Content -Path "$Exe.config" -Value $config -Encoding UTF8

# 4. Desktop shortcut (the app does not run in the background).
$desktop = [Environment]::GetFolderPath('Desktop')
$lnk = Join-Path $desktop 'Windows Cleaner.lnk'
$ws = New-Object -ComObject WScript.Shell
$sc = $ws.CreateShortcut($lnk)
$sc.TargetPath = $Exe
$sc.WorkingDirectory = $Dest
$sc.IconLocation = "$Exe,0"
$sc.Description = 'Disk and memory cleanup'
$sc.Save()

# Remove autostart entries left by older versions.
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Remove-ItemProperty -Path $runKey -Name $AppName -ErrorAction SilentlyContinue
Remove-ItemProperty -Path $runKey -Name 'SpaceKey' -ErrorAction SilentlyContinue

# 5. Launch now.
Start-Process -FilePath $Exe

Write-Host ''
Write-Host "Installed to $Dest" -ForegroundColor Green
Write-Host 'A shortcut "Windows Cleaner" was created on your desktop.'
Write-Host 'The program does not run in the background and uses no CPU when closed.'
