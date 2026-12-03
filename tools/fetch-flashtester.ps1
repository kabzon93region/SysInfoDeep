#requires -Version 5.1
<#
.SYNOPSIS
    Downloads the pinned FlashTester release into third_party/FlashTester and verifies SHA-256.

.DESCRIPTION
    Vendoring is reproducible: the release tag is pinned, the SHA-256SUMS file published with the
    release is downloaded too, and the binary hash is compared against it before it is accepted.
    Every step is logged to %TEMP% (outside the repository) and to the console.

.PARAMETER Version
    Release tag to fetch (default: v0.4.1, the version required by docs/PLAN.md).

.PARAMETER Dest
    Destination directory (default: <repo>/third_party/FlashTester).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\fetch-flashtester.ps1
#>
[CmdletBinding()]
param(
    [string]$Version = 'v0.4.1',
    [string]$Dest
)

$ErrorActionPreference = 'Stop'

$script:LogPath = Join-Path $env:TEMP ('sysinfodeep-fetch-flashtester-{0}.log' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

function Write-Log {
    param([string]$Level, [string]$Message)
    $line = '[{0}] {1,-5} {2}' -f (Get-Date -Format 'HH:mm:ss'), $Level, $Message
    Write-Host $line
    Add-Content -LiteralPath $script:LogPath -Value $line -Encoding UTF8
}

try {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    if (-not $Dest) { $Dest = Join-Path $repoRoot 'third_party\FlashTester' }

    Write-Log 'INFO' ("start: version={0} dest={1} log={2}" -f $Version, $Dest, $script:LogPath)
    Write-Log 'INFO' 'stage 1/4: prepare destination'
    New-Item -ItemType Directory -Path $Dest -Force | Out-Null

    $base = "https://github.com/Dissimilis/FlashTester/releases/download/$Version"
    $files = @(
        @{ Name = 'flashtester.exe'; Url = "$base/flashtester.exe" },
        @{ Name = 'SHA256SUMS';      Url = "$base/SHA256SUMS" },
        @{ Name = 'LICENSE';         Url = "https://raw.githubusercontent.com/Dissimilis/FlashTester/$Version/LICENSE" },
        @{ Name = 'README.md';       Url = "https://raw.githubusercontent.com/Dissimilis/FlashTester/$Version/README.md" }
    )

    Write-Log 'INFO' 'stage 2/4: download release assets'
    $index = 0
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    foreach ($file in $files) {
        $index++
        $target = Join-Path $Dest $file.Name
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        Write-Log 'INFO' ("[{0}/{1}] downloading {2} -> {3}" -f $index, $files.Count, $file.Url, $target)
        $progressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $file.Url -OutFile $target -UseBasicParsing -TimeoutSec 300
        $sw.Stop()
        $size = (Get-Item -LiteralPath $target).Length
        if ($size -le 0) { throw "downloaded file is empty: $target" }
        Write-Log 'INFO' ("[{0}/{1}] OK {2} bytes in {3:N1}s" -f $index, $files.Count, $size, $sw.Elapsed.TotalSeconds)
    }

    Write-Log 'INFO' 'stage 3/4: verify SHA-256 against published SHA256SUMS'
    $sumsPath = Join-Path $Dest 'SHA256SUMS'
    $exePath = Join-Path $Dest 'flashtester.exe'
    $expectedLine = Select-String -LiteralPath $sumsPath -Pattern 'flashtester\.exe$' | Select-Object -First 1
    if (-not $expectedLine) { throw "SHA256SUMS does not list flashtester.exe" }
    $expected = ($expectedLine.Line -split '\s+')[0].ToLowerInvariant()
    $actual = (Get-FileHash -LiteralPath $exePath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $expected) {
        throw "SHA-256 mismatch: expected $expected, actual $actual"
    }
    Write-Log 'INFO' ("hash OK: flashtester.exe sha256={0}" -f $actual)

    Write-Log 'INFO' 'stage 4/4: record vendored versions'
    $meta = [ordered]@{
        package   = 'FlashTester'
        version   = $Version
        source    = 'https://github.com/Dissimilis/FlashTester'
        license   = 'MIT'
        fetchedAt = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
        files     = @(
            [ordered]@{ name = 'flashtester.exe'; sha256 = $actual; bytes = (Get-Item -LiteralPath $exePath).Length }
        )
    }
    $metaPath = Join-Path $Dest 'VENDOR.json'
    $meta | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $metaPath -Encoding UTF8
    Write-Log 'INFO' ("wrote {0}" -f $metaPath)

    $stopwatch.Stop()
    $logHash = (Get-FileHash -LiteralPath $script:LogPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Log 'INFO' ("done: OK, {0:N1}s, sha256(flashtester.exe)={1}, log={2} sha256(log)={3}" -f $stopwatch.Elapsed.TotalSeconds, $actual, $script:LogPath, $logHash)
    exit 0
}
catch {
    Write-Log 'ERROR' ("failed: {0}" -f $_.Exception.Message)
    exit 1
}
