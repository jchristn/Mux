# Release smoke probe (ENDPOINT_SYNC_PLAN.md task P5.5, audit row INS-9), the PowerShell twin of smoke-serve.sh for
# Windows: start `mux serve` on 127.0.0.1 with a throwaway config directory, poll the anonymous health route until it
# answers, check the body, and stop the server.
#
# Usage:   pwsh scripts/smoke-serve.ps1 [-Command MUX_EXECUTABLE] [-Arguments PREFIX_ARGS...]
#          -Command defaults to `mux` on PATH, for example
#          `pwsh scripts/smoke-serve.ps1 -Command 'C:\Program Files\mux\mux.exe'` or
#          `pwsh scripts/smoke-serve.ps1 -Command dotnet -Arguments src/Mux.Cli/bin/Release/net10.0/Mux.Cli.dll`.
# Environment (all optional): MUX_SMOKE_PORT (default: a random port from 20000 to 29999),
# MUX_SMOKE_TIMEOUT_SECONDS (default 60), MUX_SMOKE_EXPECT_VERSION (a version the health body must contain).
# Exit codes: 0 healthy, 1 the probe failed.
param(
    [string] $Command = 'mux',
    [string[]] $Arguments = @()
)

$ErrorActionPreference = 'Stop'

$port = if ($env:MUX_SMOKE_PORT) { [int] $env:MUX_SMOKE_PORT } else { Get-Random -Minimum 20000 -Maximum 30000 }
$timeout = if ($env:MUX_SMOKE_TIMEOUT_SECONDS) { [int] $env:MUX_SMOKE_TIMEOUT_SECONDS } else { 60 }
$url = "http://127.0.0.1:$port/v3.0/api/health"
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("mux-smoke." + [System.Guid]::NewGuid().ToString('N'))
$config = Join-Path $work 'config'
$stdout = Join-Path $work 'serve.out.log'
$stderr = Join-Path $work 'serve.err.log'
New-Item -ItemType Directory -Path $config -Force | Out-Null

$previousConfig = $env:MUX_CONFIG_DIR
$env:MUX_CONFIG_DIR = $config
$server = $null
$exitCode = 1
try {
    $serveArgs = @($Arguments) + @('serve', '--host', '127.0.0.1', '--port', "$port")
    Write-Output "smoke-serve: starting '$Command $($serveArgs -join ' ')' (config $config)"
    $server = Start-Process -FilePath $Command -ArgumentList $serveArgs -PassThru -NoNewWindow `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr

    $body = $null
    $deadline = (Get-Date).AddSeconds($timeout)
    while ((Get-Date) -lt $deadline) {
        if ($server.HasExited) {
            Write-Output "smoke-serve: mux serve exited before it became healthy; its output:"
            Get-Content $stdout, $stderr -ErrorAction SilentlyContinue | Write-Output
            throw "mux serve exited with code $($server.ExitCode)"
        }
        try {
            $response = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5
            if ($response.StatusCode -eq 200) { $body = [string] $response.Content; break }
        }
        catch {
            Start-Sleep -Seconds 1
        }
    }

    if (-not $body) {
        Get-Content $stdout, $stderr -ErrorAction SilentlyContinue | Write-Output
        throw "no healthy answer from $url within $timeout s"
    }

    Write-Output "smoke-serve: $url -> $body"
    $health = $body | ConvertFrom-Json
    if (-not $health.Version) { throw 'the health body has no version field' }
    if ($health.Status -ne 'healthy') { throw "the health body reports status '$($health.Status)'" }
    if ($env:MUX_SMOKE_EXPECT_VERSION -and ("$($health.Version)" -notlike "$($env:MUX_SMOKE_EXPECT_VERSION)*")) {
        throw "the health body reports version $($health.Version), expected $($env:MUX_SMOKE_EXPECT_VERSION)"
    }

    Write-Output 'smoke-serve: healthy'
    $exitCode = 0
}
catch {
    Write-Output "smoke-serve: $($_.Exception.Message)"
    $exitCode = 1
}
finally {
    if ($server -and -not $server.HasExited) {
        Stop-Process -Id $server.Id -Force -ErrorAction SilentlyContinue
        $server.WaitForExit(10000) | Out-Null
    }
    $env:MUX_CONFIG_DIR = $previousConfig
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}

exit $exitCode
