$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$appDir = Join-Path $env:LOCALAPPDATA 'iSyncDrop\App'
$cer = Join-Path $src 'iSyncDrop-HYDB.cer'
$msix = Join-Path $src 'iSyncDrop-ContextMenu.msix'

Write-Host '=== Cai dat iSyncDrop + Menu chuot phai Windows 11 ===' -ForegroundColor Cyan

# 1. Trust self-signed certificate in LocalMachine\TrustedPeople & Root (elevate once only if not already trusted)
$x = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($cer)
$thumb = $x.Thumbprint
$x.Dispose()

$inRoot = Test-Path "Cert:\LocalMachine\Root\$thumb"
$inTrusted = Test-Path "Cert:\LocalMachine\TrustedPeople\$thumb"
if (-not ($inRoot -and $inTrusted)) {
    Write-Host 'Dang tin cay chung chi ky so iSyncDrop (bam Yes o UAC)...' -ForegroundColor Yellow
    $cmd = "Import-Certificate -FilePath '$cer' -CertStoreLocation 'Cert:\LocalMachine\Root' | Out-Null; Import-Certificate -FilePath '$cer' -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null"
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $cmd)
    if ($p.ExitCode -ne 0) { throw 'Da huy hoac khong cai duoc chung chi.' }
}

# 2. Stop running iSyncDrop, copy app + shell extension DLL to %LOCALAPPDATA%\iSyncDrop\App
Get-Process -Name 'iSyncDrop' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
New-Item -ItemType Directory -Force -Path $appDir | Out-Null
Copy-Item (Join-Path $src 'iSyncDrop.exe') (Join-Path $appDir 'iSyncDrop.exe') -Force
Copy-Item (Join-Path $src 'iSyncDropMenu.dll') (Join-Path $appDir 'iSyncDropMenu.dll') -Force

# 3. Register Sparse MSIX for current user (enables Windows 11 top-level "Gui qua iSyncDrop" right-click menu)
$old = Get-AppxPackage -Name 'HYDB.iSyncDrop.ContextMenu' -ErrorAction SilentlyContinue
if ($old) { Remove-AppxPackage -Package $old.PackageFullName -ErrorAction SilentlyContinue }
Add-AppxPackage -Path $msix -ExternalLocation $appDir

# 4. Also create SendTo & Desktop shortcuts pointing to installed app
$ws = New-Object -ComObject WScript.Shell
$exeInstalled = Join-Path $appDir 'iSyncDrop.exe'
foreach ($lnk in @(
    (Join-Path ([Environment]::GetFolderPath('SendTo')) 'iSyncDrop.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'iSyncDrop.lnk')
)) {
    $sc = $ws.CreateShortcut($lnk)
    $sc.TargetPath = $exeInstalled
    $sc.WorkingDirectory = $appDir
    $sc.IconLocation = "$exeInstalled,0"
    $sc.Description = 'iSyncDrop by HYDB'
    $sc.Save()
}

Start-Process -FilePath $exeInstalled
Write-Host ''
Write-Host 'XONG! Chuot phai vao bat ky tep/thu muc nao -> chon "Gui qua iSyncDrop".' -ForegroundColor Green
