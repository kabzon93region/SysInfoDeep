# Generates the Intel integrated-graphics part of data/sku/sku.json from the official pci.ids file.
# Keeps NVIDIA/AMD entries untouched, replaces every Intel entry with the full list of Intel
# display controllers so "not in the database" stops appearing for known integrated graphics.
# ASCII only. Logs to %TEMP% and to the console.
param(
    [Parameter(Mandatory = $true)][string]$PciIdsPath,
    [string]$SkuPath = ''
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($SkuPath)) {
    $SkuPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'data\sku\sku.json'
}
$log = Join-Path $env:TEMP ('sysinfodeep-sku-gpu-{0}.log' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))

function Log([string]$level, [string]$message) {
    $line = '[{0}] {1,-5} {2}' -f (Get-Date -Format 'HH:mm:ss'), $level, $message
    Write-Host $line
    Add-Content -LiteralPath $log -Value $line -Encoding UTF8
}

$started = Get-Date
Log INFO ('start: pci.ids=' + (Resolve-Path $PciIdsPath) + ' sku=' + (Resolve-Path $SkuPath) + ' log=' + $log)

if (-not (Test-Path -LiteralPath $PciIdsPath)) {
    Log ERROR ('pci.ids not found: ' + $PciIdsPath)
    exit 2
}

Log INFO '== stage 1/4: read pci.ids =='
$lines = [System.IO.File]::ReadAllLines($PciIdsPath, [System.Text.Encoding]::UTF8)
Log INFO ('pci.ids lines: ' + $lines.Count)

Log INFO '== stage 2/4: collect Intel display devices =='
$vendor = $null
$intel = New-Object System.Collections.Generic.List[object]
foreach ($line in $lines) {
    if ($line -match '^([0-9a-fA-F]{4})\s') {
        $vendor = $Matches[1].ToUpperInvariant()
        continue
    }

    if ($vendor -ne '8086') { continue }

    if ($line -match '^\t([0-9a-fA-F]{4})\s+(.+)$') {
        $hex = $Matches[1]
        $name = $Matches[2].Trim()
        if ($name -match 'Graphics|Display|VGA') {
            $intel.Add([pscustomobject]@{ Hex = $hex.ToUpperInvariant(); Name = $name })
        }
    }
}

$intel = $intel | Sort-Object Hex -Unique
Log INFO ('Intel display devices: ' + $intel.Count)
if ($intel.Count -lt 50) {
    Log ERROR ('unexpectedly few Intel display devices: ' + $intel.Count)
    exit 3
}

Log INFO '== stage 3/4: rebuild the gpus array =='
$json = [System.IO.File]::ReadAllText($SkuPath, [System.Text.Encoding]::UTF8)
$document = $json | ConvertFrom-Json

function ConvertTo-JsonString([string]$value) {
    $escaped = $value.Replace('\', '\\').Replace('"', '\"')
    return '"' + $escaped + '"'
}

$rows = New-Object System.Collections.Generic.List[string]
foreach ($gpu in $document.gpus) {
    if ($gpu.vendor -eq 'Intel') { continue }
    $row = '    {{ "vendorId": {0}, "deviceId": {1}, "name": {2}, "vramBytes": {3}, "class": "{4}", "vendor": "{5}" }}' -f `
        $gpu.vendorId, $gpu.deviceId, (ConvertTo-JsonString $gpu.name), $gpu.vramBytes, $gpu.class, $gpu.vendor
    $rows.Add($row)
}

$kept = $rows.Count
foreach ($device in $intel) {
    $deviceId = [Convert]::ToUInt32($device.Hex, 16)
    $row = '    {{ "vendorId": 32902, "deviceId": {0}, "name": {1}, "vramBytes": 0, "class": "low", "vendor": "Intel" }}' -f `
        $deviceId, (ConvertTo-JsonString $device.Name)
    $rows.Add($row)
}

Log INFO ('kept non-Intel entries: ' + $kept + '; generated Intel entries: ' + $intel.Count)

$arrayText = '"gpus": [' + [Environment]::NewLine + ($rows -join (',' + [Environment]::NewLine)) + [Environment]::NewLine + '  ]'
$pattern = '(?s)"gpus":\s*\[[^\[\]]*\]'
if ($json -notmatch $pattern) {
    Log ERROR 'gpus array not found in sku.json'
    exit 4
}

$updated = [regex]::Replace($json, $pattern, { param($m) $arrayText }, 1)
[System.IO.File]::WriteAllText($SkuPath, $updated, (New-Object System.Text.UTF8Encoding($false)))

Log INFO '== stage 4/4: verify =='
$check = [System.IO.File]::ReadAllText($SkuPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
$intelCount = ($check.gpus | Where-Object { $_.vendor -eq 'Intel' }).Count
$otherCount = ($check.gpus | Where-Object { $_.vendor -ne 'Intel' }).Count
Log INFO ('written: gpus total=' + $check.gpus.Count + ' (Intel=' + $intelCount + ', other=' + $otherCount + ')')

if ($intelCount -ne $intel.Count) {
    Log ERROR ('Intel entry count mismatch: expected ' + $intel.Count + ', got ' + $intelCount)
    exit 5
}

$hash = (Get-FileHash -LiteralPath $SkuPath -Algorithm SHA256).Hash.ToLowerInvariant()
$elapsed = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
Log INFO ('done: OK, ' + $elapsed + 's, sha256=' + $hash + ', log=' + $log)
exit 0
