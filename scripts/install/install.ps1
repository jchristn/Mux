# Install the mux command-line tool on Windows, for the current user, with no admin rights.
#
#   irm https://usemux.ai/install.ps1 | iex
#   & ([scriptblock]::Create((irm https://usemux.ai/install.ps1))) -Version 3.1.0
#
# The script picks the portable archive for this machine (win-x64 or win-arm64) from a GitHub release, checks it
# against the release's SHA256SUMS, unpacks it into %LOCALAPPDATA%\Programs\mux-cli, and adds that folder to the
# user PATH once. The desktop app and the tray agent come from the setup.exe installers instead:
# https://github.com/jchristn/Mux/releases/latest
#
# Parameters (each also has an environment variable):
#   -Version <v>   install this version instead of the latest          MUX_VERSION
#   -Dir <path>    install folder (default %LOCALAPPDATA%\Programs\mux-cli)  MUX_INSTALL_DIR
#   -DryRun        print what would happen and change nothing          MUX_INSTALL_DRY_RUN=1
#   -NoPath        do not add the folder to the user PATH
#
# Other environment variables:
#   MUX_INSTALL_BASE_URL  release base URL (default https://github.com/jchristn/Mux/releases), for mirrors and tests
#
# Errors are thrown rather than calling exit, so a terminal running the script through iex stays open.

param(
    [string]$Version = $env:MUX_VERSION,
    [string]$Dir = $env:MUX_INSTALL_DIR,
    [switch]$DryRun,
    [switch]$NoPath
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

function Write-MuxInstall([string]$Message) {
    Write-Host "mux-install: $Message"
}

function Get-MuxRid {
    $arch = $null
    try {
        $arch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    } catch {
        $arch = $null
    }

    if (-not $arch) {
        $arch = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
    }

    switch -Regex ($arch) {
        '^(X64|AMD64)$' { return 'win-x64' }
        '^(Arm64|ARM64)$' { return 'win-arm64' }
        default { throw "mux-install: unsupported CPU architecture '$arch'. mux publishes win-x64 and win-arm64 builds." }
    }
}

function Get-MuxEffectiveUrl([string]$Url) {
    # Follow redirects and report where the request ended up (the latest release's tag page).
    $request = [System.Net.HttpWebRequest]::Create($Url)
    $request.AllowAutoRedirect = $true
    $request.Method = 'GET'
    $response = $request.GetResponse()
    try {
        return $response.ResponseUri.AbsoluteUri
    } finally {
        $response.Close()
    }
}

function Test-MuxPathContains([string]$PathValue, [string]$Folder) {
    if (-not $PathValue) { return $false }
    $target = $Folder.TrimEnd('\')
    foreach ($entry in $PathValue.Split(';')) {
        if ($entry -and ($entry.TrimEnd('\') -ieq $target)) { return $true }
    }
    return $false
}

function Install-Mux {
    # Windows PowerShell 5.1 may default to TLS 1.0, which GitHub refuses.
    if ($PSVersionTable.PSVersion.Major -lt 6) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    }

    $isWindowsHost = ($PSVersionTable.PSVersion.Major -lt 6) -or $IsWindows
    if (-not $isWindowsHost -and -not $env:MUX_INSTALL_ALLOW_NON_WINDOWS) {
        throw "mux-install: this script installs mux on Windows. On macOS or Linux run: curl -fsSL https://usemux.ai/install.sh | sh"
    }

    $dry = $DryRun.IsPresent -or ($env:MUX_INSTALL_DRY_RUN -in @('1', 'true', 'yes'))
    $baseUrl = if ($env:MUX_INSTALL_BASE_URL) { $env:MUX_INSTALL_BASE_URL } else { 'https://github.com/jchristn/Mux/releases' }
    $baseUrl = $baseUrl.TrimEnd('/')

    $installDir = $Dir
    if (-not $installDir) {
        if (-not $env:LOCALAPPDATA) { throw "mux-install: LOCALAPPDATA is not set; pass -Dir <folder>." }
        $installDir = Join-Path $env:LOCALAPPDATA 'Programs\mux-cli'
    }

    $rid = Get-MuxRid
    $ver = $Version
    if ($ver) { $ver = $ver.TrimStart('v') }
    if (-not $ver) {
        $landed = Get-MuxEffectiveUrl "$baseUrl/latest"
        if ($landed -notmatch '/tag/v([0-9][0-9A-Za-z.+-]*)$') {
            throw "mux-install: could not find the latest release at $baseUrl/latest (landed on $landed). Pass -Version <v>."
        }
        $ver = $Matches[1]
    }
    if ($ver -notmatch '^[0-9A-Za-z.+-]+$') {
        throw "mux-install: '$ver' is not a valid version."
    }

    $asset = "mux-$ver-$rid.zip"
    $downloadUrl = "$baseUrl/download/v$ver/$asset"
    $sumsUrl = "$baseUrl/download/v$ver/SHA256SUMS"
    $exe = Join-Path $installDir 'mux.exe'

    Write-MuxInstall "installing mux $ver for $rid"
    Write-MuxInstall "  archive: $downloadUrl"
    Write-MuxInstall "  folder:  $installDir"

    if ($dry) {
        Write-MuxInstall 'dry run: nothing was downloaded or changed'
        return
    }

    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("mux-install-" + [System.Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        $zipPath = Join-Path $tmp $asset
        $sumsPath = Join-Path $tmp 'SHA256SUMS'
        Write-MuxInstall "downloading $asset"
        try {
            Invoke-WebRequest -Uri $downloadUrl -OutFile $zipPath -UseBasicParsing
        } catch {
            throw "mux-install: could not download $downloadUrl. Check the version (mux $ver may not publish $rid) and your connection. $($_.Exception.Message)"
        }
        try {
            Invoke-WebRequest -Uri $sumsUrl -OutFile $sumsPath -UseBasicParsing
        } catch {
            throw "mux-install: could not download $sumsUrl. $($_.Exception.Message)"
        }

        $expected = $null
        foreach ($line in [System.IO.File]::ReadAllLines($sumsPath)) {
            $parts = $line.Trim() -split '\s+', 2
            if ($parts.Count -eq 2 -and $parts[1].TrimStart('*') -eq $asset) {
                $expected = $parts[0].ToLowerInvariant()
                break
            }
        }
        if (-not $expected) {
            throw "mux-install: SHA256SUMS for $ver has no entry for $asset; refusing to install an unverified file."
        }

        # .NET rather than Get-FileHash or Expand-Archive: those are script-module functions in Windows PowerShell 5.1
        # and fail to load when it starts from PowerShell 7 with that version's PSModulePath.
        $sha = [System.Security.Cryptography.SHA256]::Create()
        $stream = [System.IO.File]::OpenRead($zipPath)
        try {
            $actual = ([System.BitConverter]::ToString($sha.ComputeHash($stream)) -replace '-', '').ToLowerInvariant()
        } finally {
            $stream.Dispose()
            $sha.Dispose()
        }
        if ($actual -ne $expected) {
            throw "mux-install: checksum mismatch for $asset (expected $expected, got $actual). The download is corrupt or was tampered with; nothing was installed."
        }
        Write-MuxInstall "checksum verified ($actual)"

        $staging = Join-Path $tmp 'staging'
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [System.IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $staging)
        if (-not (Test-Path (Join-Path $staging 'mux.exe'))) {
            throw "mux-install: $asset has no mux.exe at its top level."
        }

        if (Test-Path $installDir) {
            # Windows lets a running mux.exe be renamed but not deleted, so move it aside first; the copy left
            # behind is removed now if nothing holds it, or by the next install.
            if (Test-Path $exe) {
                $aside = 'mux.exe.old-' + [System.Guid]::NewGuid().ToString('N')
                try {
                    Rename-Item -Path $exe -NewName $aside
                } catch {
                    throw "mux-install: could not move $exe aside. Close every mux window and terminal session, then run the installer again. $($_.Exception.Message)"
                }
            }
            Get-ChildItem -Path $installDir -Force | Where-Object { $_.Name -notlike 'mux.exe.old-*' } | Remove-Item -Recurse -Force
        } else {
            New-Item -ItemType Directory -Path $installDir -Force | Out-Null
        }

        Get-ChildItem -Path $staging -Force | Move-Item -Destination $installDir -Force
        Get-ChildItem -Path $installDir -Filter 'mux.exe.old-*' -Force | ForEach-Object {
            Remove-Item -Force $_.FullName -ErrorAction SilentlyContinue
        }

        $record = [ordered]@{
            method = 'install-script'
            version = $ver
            rid = $rid
            binDir = $installDir
            versionDir = $installDir
            baseUrl = $baseUrl
        }
        $json = $record | ConvertTo-Json
        [System.IO.File]::WriteAllText((Join-Path $installDir 'install.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
    } finally {
        Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
    }

    Write-MuxInstall "installed mux $ver"
    try {
        $reported = & $exe --version 2>$null
        Write-MuxInstall "  $exe --version: $reported"
    } catch {
        Write-MuxInstall "warning: $exe --version did not run; the binary may not suit this machine"
    }

    if ($NoPath.IsPresent -or $env:MUX_INSTALL_NO_PATH) {
        Write-MuxInstall "PATH left unchanged (-NoPath). Add $installDir to PATH to run mux by name."
    } else {
        $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
        if (Test-MuxPathContains $userPath $installDir) {
            Write-MuxInstall "$installDir is already on your user PATH"
        } else {
            $newPath = if ($userPath) { $userPath.TrimEnd(';') + ';' + $installDir } else { $installDir }
            [Environment]::SetEnvironmentVariable('Path', $newPath, 'User')
            Write-MuxInstall "added $installDir to your user PATH; open a new terminal to use it"
        }
        if (-not (Test-MuxPathContains $env:Path $installDir)) {
            $env:Path = $env:Path.TrimEnd(';') + ';' + $installDir
        }
    }

    Write-MuxInstall "next: run 'mux' to start, or 'mux probe' to check your configuration"
}

Install-Mux
