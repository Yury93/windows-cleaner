# Windows Cleaner installer.
# Local:  double-click install.cmd
# Remote: irm https://raw.githubusercontent.com/Yury93/windows-cleaner/main/install.ps1 | iex

$ErrorActionPreference = 'Stop'
$AppName  = 'WindowsCleaner'
$Dest     = Join-Path $env:LOCALAPPDATA $AppName
$Exe      = Join-Path $Dest "$AppName.exe"
$RepoZip  = 'https://github.com/Yury93/windows-cleaner/archive/refs/heads/main.zip'
$WorkRoot = $null

# 1. Locate sources: next to this script (local run) or in the GitHub repo archive (remote run).
$RepoRoot = $null
if ($PSScriptRoot) {
    $localCandidate = Join-Path $PSScriptRoot 'src'
    if (Test-Path (Join-Path $localCandidate 'WindowsCleaner.cs')) { $RepoRoot = $PSScriptRoot }
}
if (-not $RepoRoot) {
    Write-Host 'Downloading source from GitHub...'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $WorkRoot = Join-Path $env:TEMP ("windows-cleaner-" + [Guid]::NewGuid().ToString('N'))
    $zip = Join-Path $WorkRoot 'source.zip'
    New-Item -ItemType Directory -Force -Path $WorkRoot | Out-Null
    Invoke-WebRequest -UseBasicParsing -Uri $RepoZip -OutFile $zip
    Expand-Archive -Path $zip -DestinationPath $WorkRoot -Force
    $extracted = @(Get-ChildItem -Path $WorkRoot -Directory | Where-Object { $_.Name -like 'windows-cleaner-*' })
    if ($extracted.Count -eq 0) { throw 'Downloaded archive has an unexpected structure.' }
    $RepoRoot = $extracted[0].FullName
}

$SrcDir   = Join-Path $RepoRoot 'src'
$Manifest = Join-Path $SrcDir 'app.manifest'
$IconFile = Join-Path $SrcDir 'WindowsCleaner.ico'
$SrcFiles = @(Get-ChildItem -Path $SrcDir -Recurse -Filter *.cs | ForEach-Object { $_.FullName })
if ($SrcFiles.Count -eq 0) { throw "No C# sources found in $SrcDir." }
if (-not (Test-Path $Manifest)) { throw "Manifest not found: $Manifest" }
if (-not (Test-Path $IconFile)) { throw "Icon not found: $IconFile" }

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
    "/out:$Exe" $SrcFiles
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

if ($WorkRoot) { Remove-Item -Recurse -Force $WorkRoot -ErrorAction SilentlyContinue }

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
