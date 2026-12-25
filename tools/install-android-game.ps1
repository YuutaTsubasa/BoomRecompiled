#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('sc','fi','rol')][string]$Game,
    [Parameter(Mandatory)][string]$Image,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_.-]+$')][string]$Serial,
    [string]$DiscKey,
    [string]$CommonKey
)
$ErrorActionPreference = 'Stop'
if ($env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL) {
    throw 'Game preparation is local only.'
}

$root = Split-Path -Parent $PSScriptRoot
$package = 'org.boomrecompiled.dev'
$Game = $Game.ToLowerInvariant()
$target = "files/__work__/$Game"
$stage = "$target/incoming"

function Assert-AppClosed {
    $processes = & adb -s $Serial shell ps -A -o NAME
    if ($LASTEXITCODE) { throw 'Cannot query the selected device.' }
    if ($processes -contains $package -or $processes -contains "${package}:game") {
        throw 'Close Boom Recompiled and the game before importing.'
    }
    & adb -s $Serial shell run-as $package id | Out-Null
    if ($LASTEXITCODE) { throw 'Install the local developer APK first.' }
}

function Send-PrivateFile([string]$Path, [string]$Name) {
    $file = Get-Item -LiteralPath $Path
    if ($file.Length -le 0) { throw "Missing data for $Name." }
    $info = [Diagnostics.ProcessStartInfo]::new('adb')
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $command = "run-as $package sh -c 'cat > $stage/$Name'"
    foreach ($arg in @('-s', $Serial, 'exec-in', $command)) { $info.ArgumentList.Add($arg) }
    $stream = $file.OpenRead()
    try {
        $process = [Diagnostics.Process]::Start($info)
        try {
            try { $stream.CopyTo($process.StandardInput.BaseStream) }
            finally { $process.StandardInput.Close(); $process.WaitForExit() }
            if ($process.ExitCode) { throw "Transfer failed for $Name." }
        } finally { $process.Dispose() }
        $stream.Position = 0
        $expected = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
    } finally { $stream.Dispose() }
    $actual = & adb -s $Serial shell run-as $package sha256sum "$stage/$Name"
    if ($LASTEXITCODE -or ($actual -split '\s+')[0] -ne $expected) { throw "Verification failed for $Name." }
}

Assert-AppClosed
$source = (Get-Item -LiteralPath $Image).FullName
$dir = Join-Path $root "__work__/$Game"
$files = [ordered]@{}
if ($Game -eq 'rol') {
    if (!$DiscKey) { $DiscKey = [IO.Path]::ChangeExtension($source, '.disckey') }
    if (!$CommonKey) { $CommonKey = Join-Path (Split-Path $source) 'wiiu-common.key' }
    $files['image.wux'] = $source
    $files['image.disckey'] = $DiscKey
    $files['wiiu-common.key'] = $CommonKey
    $files['code/WiiULauncher.rpx'] = Join-Path $dir 'code/WiiULauncher.rpx'
} else {
    $files['image.cci'] = $source
    $files['code.bin'] = Join-Path $dir 'code.bin'
    $files['exheader.bin'] = Join-Path $dir 'exheader.bin'
}
& "$root/scripts/build-game.ps1" -Game $Game -Image $source -DiscKey $DiscKey -CommonKey $CommonKey
$profile = (Get-Content -Raw "$root/config/games.json" | ConvertFrom-Json).$Game
$assembly = "gen/bin/Release/net11.0/$($profile.assembly).dll"
$files[$assembly] = Join-Path $dir $assembly
Assert-AppClosed
$folders = @("$target/gen/bin/Release/net11.0", "$stage/gen/bin/Release/net11.0")
if ($Game -eq 'rol') { $folders += @("$target/code", "$stage/code") }
& adb -s $Serial shell run-as $package mkdir -p @folders
if ($LASTEXITCODE) { throw 'Cannot prepare private storage.' }
foreach ($file in $files.GetEnumerator()) { Send-PrivateFile $file.Value $file.Key }

# Only replace the fixed game inputs after every upload verifies. Never touch play/ or run/.
Assert-AppClosed
foreach ($name in $files.Keys) {
    & adb -s $Serial shell run-as $package mv "$stage/$name" "$target/$name"
    if ($LASTEXITCODE) { throw "Cannot install $name. Repeat the import before playing." }
}
Write-Host "Imported $($profile.assembly). Select its panel in Boom Recompiled."
