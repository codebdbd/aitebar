param(
    [string]$Configuration = "Release",
    [ValidateSet("all", "win-x64", "win-x86")]
    [string]$Runtime = "all",
    [switch]$SkipPublish,
    [switch]$NoRestore,
    [switch]$Sign,
    [string]$CertificatePath = $env:AITEBAR_SIGN_CERT_PATH,
    [string]$CertificatePassword = $env:AITEBAR_SIGN_CERT_PASSWORD,
    [string]$TimestampUrl = $(if ($env:AITEBAR_SIGN_TIMESTAMP_URL) { $env:AITEBAR_SIGN_TIMESTAMP_URL } else { "http://timestamp.digicert.com" })
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "AiteBar\AiteBar.csproj"
$installerDir = Join-Path $repoRoot "artifacts\installer"
$issPath = Join-Path $PSScriptRoot "AiteBar.iss"
$projectXml = [xml](Get-Content $projectPath)
$appVersion = $projectXml.Project.PropertyGroup.Version | Select-Object -First 1

if ([string]::IsNullOrWhiteSpace($appVersion)) {
    throw "Version not found in $projectPath"
}

$targetRuntimes = if ($Runtime -eq "all") { @("win-x64", "win-x86") } else { @($Runtime) }

$isccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)

$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install Inno Setup and rerun the script."
}

$signtool = $null
if ($Sign) {
    if ([string]::IsNullOrWhiteSpace($CertificatePath) -or -not (Test-Path $CertificatePath)) {
        throw "Code signing requested, but certificate path is missing or not found."
    }

    if ([string]::IsNullOrWhiteSpace($CertificatePassword)) {
        throw "Code signing requested, but certificate password is missing."
    }

    $signtoolCandidates = @(
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin\x64\signtool.exe",
        "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe",
        "$env:ProgramFiles\Windows Kits\10\bin\x64\signtool.exe",
        "$env:ProgramFiles\Windows Kits\10\bin\*\x64\signtool.exe"
    )

    $signtool = $signtoolCandidates |
        Get-ChildItem -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending |
        Select-Object -ExpandProperty FullName -First 1

    if (-not $signtool) {
        throw "signtool.exe not found. Install the Windows SDK or run on a Windows runner with signing tools."
    }
}

New-Item -ItemType Directory -Force -Path $installerDir | Out-Null

# Remove legacy single-arch installer and any target installers being rebuilt.
$legacyInstaller = Join-Path $installerDir "AiteBar-Setup.exe"
if (Test-Path $legacyInstaller) {
    Remove-Item -LiteralPath $legacyInstaller -Force
}
if ($Runtime -eq "all") {
    Get-ChildItem -Path $installerDir -Filter "AiteBar-Setup*.exe" -File -ErrorAction SilentlyContinue | Remove-Item -Force
}

foreach ($targetRuntime in $targetRuntimes) {
    $publishDir = Join-Path $repoRoot "artifacts\publish\$targetRuntime"
    $expectedInstallerName = "AiteBar-Setup-$targetRuntime.exe"
    $expectedInstallerPath = Join-Path $installerDir $expectedInstallerName

    if (Test-Path $expectedInstallerPath) {
        Remove-Item -LiteralPath $expectedInstallerPath -Force
    }

    if (-not $SkipPublish) {
        if (Test-Path $publishDir) {
            Remove-Item -LiteralPath $publishDir -Recurse -Force
        }

        New-Item -ItemType Directory -Force -Path $publishDir | Out-Null

        $publishArgs = @(
            "publish", $projectPath,
            "-c", $Configuration,
            "-r", $targetRuntime,
            "--self-contained", "true",
            "-p:PublishSingleFile=false",
            "-p:PublishReadyToRun=false",
            "-o", $publishDir
        )
        if ($NoRestore) {
            $publishArgs += "--no-restore"
        }
        else {
            $publishArgs += "-p:RestoreLockedMode=true"
        }

        & dotnet @publishArgs

        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish ($targetRuntime) failed with exit code $LASTEXITCODE"
        }
    }

    if (-not (Test-Path $publishDir)) {
        throw "Publish output not found: $publishDir"
    }

    # Keep only the matching native LibVLC architecture to avoid ~95-100 MiB of dead payload.
    $unusedLibVlcDir = if ($targetRuntime -eq "win-x64") {
        Join-Path $publishDir "libvlc\win-x86"
    } else {
        Join-Path $publishDir "libvlc\win-x64"
    }
    if (Test-Path $unusedLibVlcDir) {
        Remove-Item -LiteralPath $unusedLibVlcDir -Recurse -Force
    }

    # Native third-party PDB files are not required at runtime and add more than
    # 100 MiB to the payload. Keep AiteBar.pdb for first-party diagnostics.
    $excludedNativeSymbols = @("libSkiaSharp.pdb", "libHarfBuzzSharp.pdb")
    foreach ($symbolName in $excludedNativeSymbols) {
        Get-ChildItem -LiteralPath $publishDir -Filter $symbolName -File -Recurse -ErrorAction SilentlyContinue |
            Remove-Item -Force
    }

    # Cleanup any temporary files left by previous Inno Setup runs (before)
    Get-ChildItem -Path $installerDir -Filter "*.tmp" -Force -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

    Push-Location $PSScriptRoot
    try {
        & $iscc "/Qp" "/DAppVersion=$appVersion" "/DRuntime=$targetRuntime" "/DPublishDir=$publishDir" $issPath
        if ($LASTEXITCODE -ne 0) {
            throw "ISCC.exe ($targetRuntime) failed with exit code $LASTEXITCODE"
        }
    }
    finally {
        Pop-Location
    }

    # Cleanup any temporary files left by Inno Setup (after)
    Get-ChildItem -Path $installerDir -Filter "*.tmp" -Force -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

    if (-not (Test-Path $expectedInstallerPath)) {
        throw "Expected installer artifact not found: $expectedInstallerPath"
    }

    $installerFile = Get-Item -LiteralPath $expectedInstallerPath
    $installerVersion = $installerFile.VersionInfo.ProductVersion
    $installerVersion = if ($installerVersion) { $installerVersion.Trim() } else { "" }
    if ($installerVersion -and $installerVersion -ne $appVersion) {
        throw "Installer ProductVersion $installerVersion does not match app version $appVersion."
    }

    if ($Sign) {
        & $signtool sign `
            /f $CertificatePath `
            /p $CertificatePassword `
            /fd SHA256 `
            /tr $TimestampUrl `
            /td SHA256 `
            $installerFile.FullName

        if ($LASTEXITCODE -ne 0) {
            throw "signtool.exe failed with exit code $LASTEXITCODE"
        }

        $signature = Get-AuthenticodeSignature -FilePath $installerFile.FullName
        if ($signature.Status -ne "Valid") {
            throw "Installer signature is not valid. Status: $($signature.Status)"
        }

        Write-Host "Installer signature verified: $($signature.SignerCertificate.Subject)"
    }
}

if (-not $Sign) {
    Write-Host "Code signing skipped. Pass -Sign with a PFX certificate to sign the installer."
}

$allInstallers = Get-ChildItem -Path $installerDir -Filter "AiteBar-Setup-*.exe" -File | Sort-Object Name
if ($allInstallers.Count -eq 0) {
    throw "No installer artifacts found in $installerDir."
}

$checksumPath = Join-Path $installerDir "SHA256SUMS.txt"
$checksumTempPath = "$checksumPath.tmp"
$checksumLines = foreach ($item in $allInstallers) {
    $hash = Get-FileHash -Algorithm SHA256 -LiteralPath $item.FullName
    "$($hash.Hash)  $($item.Name)"
}
$checksumContent = ($checksumLines -join "`r`n") + "`r`n"

try {
    [System.IO.File]::WriteAllText($checksumTempPath, $checksumContent, [System.Text.Encoding]::ASCII)
    if (Test-Path $checksumPath) {
        Remove-Item -LiteralPath $checksumPath -Force
    }
    Move-Item -LiteralPath $checksumTempPath -Destination $checksumPath -Force
}
finally {
    if (Test-Path $checksumTempPath) {
        Remove-Item -LiteralPath $checksumTempPath -Force
    }
}

Write-Host "Installer(s) created in $installerDir"
