#requires -Version 5.1
<#
.SYNOPSIS
    Builds the portable self-contained SysInfoDeep.exe (win-x64, single file).

.DESCRIPTION
    The publish command is the one documented in docs/SPEC.md. The script cleans the output folder,
    publishes, reports the size and SHA-256 of the exe, and writes a full log to %TEMP%.

.PARAMETER OutputDirectory
    Destination folder (default: <repo>/artifacts/win-x64).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\build-release.ps1
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'

$script:LogPath = Join-Path $env:TEMP ('sysinfodeep-build-release-{0}.log' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

function Write-Log {
    param([string]$Level, [string]$Message)
    $line = '[{0}] {1,-5} {2}' -f (Get-Date -Format 'HH:mm:ss'), $Level, $Message
    Write-Host $line
    Add-Content -LiteralPath $script:LogPath -Value $line -Encoding UTF8
}

try {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repoRoot 'artifacts\win-x64' }

    Write-Log 'INFO' ("start: output={0} log={1}" -f $OutputDirectory, $script:LogPath)

    if (Test-Path $OutputDirectory) {
        Remove-Item -LiteralPath $OutputDirectory -Recurse -Force
        Write-Log 'INFO' 'cleaned previous output'
    }
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

    $project = Join-Path $repoRoot 'src\SysInfoDeep.Cli\SysInfoDeep.Cli.csproj'
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    Write-Log 'INFO' 'stage 1/3: dotnet publish (single-file, self-contained, win-x64)'
    & dotnet publish $project -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=embedded `
        -o $OutputDirectory
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
    $stopwatch.Stop()
    Write-Log 'INFO' ("stage 1/3 done in {0:N1}s" -f $stopwatch.Elapsed.TotalSeconds)

    Write-Log 'INFO' 'stage 2/3: verify artifacts'
    $exe = Join-Path $OutputDirectory 'SysInfoDeep.exe'
    if (-not (Test-Path $exe)) { throw "published exe not found: $exe" }
    $size = (Get-Item -LiteralPath $exe).Length
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Log 'INFO' ("exe: {0} bytes ({1:N1} MB), sha256={2}" -f $size, ($size / 1MB), $hash)

    $extra = Get-ChildItem -LiteralPath $OutputDirectory -File | Where-Object { $_.Name -ne 'SysInfoDeep.exe' }
    if ($extra.Count -gt 0) {
        foreach ($file in $extra) {
            Write-Log 'WARN' ("extra file next to exe: {0} ({1} bytes) - portable build expects one file" -f $file.Name, $file.Length)
        }
    }
    else {
        Write-Log 'INFO' 'output folder contains exactly one file: SysInfoDeep.exe'
    }

    Write-Log 'INFO' 'stage 3/3: smoke test (--version)'
    $versionOutput = & $exe --version 2>&1
    if ($LASTEXITCODE -ne 0) { throw "smoke test failed with exit code $LASTEXITCODE" }
    Write-Log 'INFO' ("version: {0}" -f ($versionOutput -join ' '))

    Write-Log 'INFO' ("done: OK, exe={0}, sha256={1}, log={2}" -f $exe, $hash, $script:LogPath)
    exit 0
}
catch {
    Write-Log 'ERROR' ("failed: {0}" -f $_.Exception.Message)
    exit 1
}
