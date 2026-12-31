$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$setupDir = Join-Path $root 'dist\iSyncDrop-Setup'
$stage = Join-Path $root 'obj\msix-stage'
$assets = Join-Path $stage 'Assets'
$certDir = Join-Path $root 'obj\msix-cert'

New-Item -ItemType Directory -Force -Path $setupDir, $assets, $certDir | Out-Null

# Locate Windows SDK tools
$kits = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
$makeappx = Get-ChildItem $kits -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -Last 1 -ExpandProperty FullName
$signtool = Get-ChildItem $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -Last 1 -ExpandProperty FullName
if (-not $makeappx -or -not $signtool) { throw "Missing makeappx.exe or signtool.exe in Windows SDK." }

# Generate crisp PNG logos matching the iSyncDrop blue icon
Add-Type -AssemblyName System.Drawing
foreach ($spec in @(@('Logo.png', 50), @('Logo44.png', 44), @('Logo150.png', 150))) {
    $sz = $spec[1]
    $bmp = New-Object System.Drawing.Bitmap($sz, $sz)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 70, 122, 255))
    $r = [int]([Math]::Round($sz * 0.28))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r, $r, 180, 90)
    $path.AddArc($sz - $r - 1, 0, $r, $r, 270, 90)
    $path.AddArc($sz - $r - 1, $sz - $r - 1, $r, $r, 0, 90)
    $path.AddArc(0, $sz - $r - 1, $r, $r, 90, 90)
    $path.CloseFigure()
    $g.FillPath($bgBrush, $path)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [float]($sz * 0.095))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $s = $sz / 36.0
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF([float](8 * $s), [float](16 * $s))),
        (New-Object System.Drawing.PointF([float](16 * $s), [float](8 * $s))),
        (New-Object System.Drawing.PointF([float](24 * $s), [float](16 * $s)))
    ))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF([float](12 * $s), [float](20 * $s))),
        (New-Object System.Drawing.PointF([float](20 * $s), [float](28 * $s))),
        (New-Object System.Drawing.PointF([float](28 * $s), [float](20 * $s)))
    ))
    $bmp.Save((Join-Path $assets $spec[0]), [System.Drawing.Imaging.ImageFormat]::Png)
    $pen.Dispose(); $bgBrush.Dispose(); $path.Dispose(); $g.Dispose(); $bmp.Dispose()
}

Copy-Item (Join-Path $PSScriptRoot 'AppxManifest.xml') (Join-Path $stage 'AppxManifest.xml') -Force

# Pack Sparse MSIX
$msixPath = Join-Path $setupDir 'iSyncDrop-ContextMenu.msix'
if (Test-Path $msixPath) { Remove-Item $msixPath -Force }
& $makeappx pack /d $stage /p $msixPath /nv /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makeappx failed ($LASTEXITCODE)" }

# Create or reuse self-signed code signing certificate (CN=HYDB)
$pfxPath = Join-Path $certDir 'iSyncDrop-HYDB.pfx'
$cerPath = Join-Path $setupDir 'iSyncDrop-HYDB.cer'
$pwd = ConvertTo-SecureString -String 'iSyncDropHYDB2026!' -Force -AsPlainText

if (-not (Test-Path $pfxPath)) {
    $cert = New-SelfSignedCertificate `
        -Type Custom `
        -Subject 'CN=HYDB' `
        -KeyUsage DigitalSignature `
        -FriendlyName 'iSyncDrop HYDB Code Signing' `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') `
        -NotAfter (Get-Date).AddYears(10)
    Export-PfxCertificate -Cert $cert -FilePath $pfxPath -Password $pwd | Out-Null
    Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null
    Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)" -Force -ErrorAction SilentlyContinue
} else {
    $x = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($pfxPath, 'iSyncDropHYDB2026!')
    [IO.File]::WriteAllBytes($cerPath, $x.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
    $x.Dispose()
}

# Sign MSIX and DLL
& $signtool sign /fd SHA256 /f $pfxPath /p 'iSyncDropHYDB2026!' $msixPath | Out-Null
if ($LASTEXITCODE -ne 0) { throw "signtool MSIX failed ($LASTEXITCODE)" }

$dllSrc = Join-Path $root 'dist\iSyncDropMenu.dll'
$dllDst = Join-Path $setupDir 'iSyncDropMenu.dll'
Copy-Item $dllSrc $dllDst -Force
& $signtool sign /fd SHA256 /f $pfxPath /p 'iSyncDropHYDB2026!' $dllDst | Out-Null
if ($LASTEXITCODE -ne 0) { throw "signtool DLL failed ($LASTEXITCODE)" }

Copy-Item (Join-Path $root 'dist\iSyncDrop.exe') (Join-Path $setupDir 'iSyncDrop.exe') -Force
Copy-Item (Join-Path $PSScriptRoot 'Install.ps1') (Join-Path $setupDir 'Install.ps1') -Force
Copy-Item (Join-Path $PSScriptRoot 'Uninstall.ps1') (Join-Path $setupDir 'Uninstall.ps1') -Force
Copy-Item (Join-Path $PSScriptRoot 'Install.bat') (Join-Path $setupDir 'Install.bat') -Force
Copy-Item (Join-Path $PSScriptRoot 'Uninstall.bat') (Join-Path $setupDir 'Uninstall.bat') -Force

Write-Host "OK built installer bundle in $setupDir"
Get-ChildItem $setupDir -Name
