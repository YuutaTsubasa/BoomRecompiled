#Requires -Version 7.0
# Run tools/build-android-vulkan.ps1 -Test first. No APK or game import is needed.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_.-]+$')][string]$Serial
)
$ErrorActionPreference = 'Stop'
if ($env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL) {
    throw 'Device tests are local only.'
}

function Invoke-Device {
    & adb -s $Serial @args
    if ($LASTEXITCODE) { throw "Android test command failed ($LASTEXITCODE)." }
}

$tests = 'ctr-smoke','gx2-smoke','gx2-bc-smoke'
$bin = Join-Path $PSScriptRoot '../../__work__/android-vulkan/out'
$digests = @{}
foreach ($name in $tests) {
    $digests[$name] = (Get-FileHash -LiteralPath "$bin/$name" -Algorithm SHA256).Hash
}
if ((Invoke-Device shell getprop ro.product.cpu.abi) -ne 'arm64-v8a') { throw 'Requires Android arm64.' }
$names = Invoke-Device shell ps -A -o NAME
if (!$names -or $names -match '^org\.boomrecompiled\.') {
    throw 'Close the launcher and games before running GPU tests.'
}

# Only delete the three files in the fresh directory we created.
$dir = '/data/local/tmp/boom-' + [guid]::NewGuid().ToString('N')
Invoke-Device shell mkdir -m 700 $dir
try {
    foreach ($name in $tests) {
        $path = "$dir/$name"
        Invoke-Device push "$bin/$name" $path
        $actual = Invoke-Device shell sha256sum $path
        if (($actual -split '\s+')[0] -ne $digests[$name]) { throw "Unexpected $name checksum." }
        Invoke-Device shell chmod 700 $path
        Write-Host "$name on Android arm64"
        Invoke-Device shell env SDL_AUDIODRIVER=dummy timeout 90 $path
    }
} finally {
    $paths = $tests | ForEach-Object { "$dir/$_" }
    Invoke-Device shell rm -f @paths
    Invoke-Device shell rmdir $dir
}
