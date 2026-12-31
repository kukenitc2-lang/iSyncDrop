$ErrorActionPreference = 'Stop'
Write-Host '=== Go bo Menu chuot phai iSyncDrop ===' -ForegroundColor Cyan

Get-Process -Name 'iSyncDrop' -ErrorAction SilentlyContinue | Stop-Process -Force
$pkg = Get-AppxPackage -Name 'HYDB.iSyncDrop.ContextMenu' -ErrorAction SilentlyContinue
if ($pkg) { Remove-AppxPackage -Package $pkg.PackageFullName }

foreach ($lnk in @(
    (Join-Path ([Environment]::GetFolderPath('SendTo')) 'iSyncDrop.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'iSyncDrop.lnk')
)) {
    if (Test-Path $lnk) { Remove-Item $lnk -Force }
}

$appDir = Join-Path $env:LOCALAPPDATA 'iSyncDrop\App'
if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force -ErrorAction SilentlyContinue }

Write-Host 'Da go bo xong (du lieu Outbox/Inbox/Done van duoc giu nguyen).' -ForegroundColor Green
