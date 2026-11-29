$ErrorActionPreference = 'SilentlyContinue'

$AppName = 'WindowsCleaner'
$Dest    = Join-Path $env:LOCALAPPDATA $AppName

Get-Process -Name $AppName | Stop-Process -Force
Start-Sleep -Milliseconds 300

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Remove-ItemProperty -Path $runKey -Name $AppName
Remove-ItemProperty -Path $runKey -Name 'SpaceKey'

$desktop = [Environment]::GetFolderPath('Desktop')
Remove-Item -Force (Join-Path $desktop 'Windows Cleaner.lnk')

Remove-Item -Recurse -Force $Dest

Write-Host 'Windows Cleaner removed.' -ForegroundColor Green
