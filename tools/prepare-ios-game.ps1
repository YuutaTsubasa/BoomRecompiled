#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('sc','fi','rol')][string]$Game,
    [Parameter(Mandatory)][string]$Image,
    [string]$DiscKey,
    [string]$CommonKey,
    [switch]$Preview
)
$ErrorActionPreference = 'Stop'
if ($env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL) {
    throw 'Game preparation is local only.'
}

$root = Split-Path -Parent $PSScriptRoot
$Game = $Game.ToLowerInvariant()
if ($Game -eq 'rol' -and ([IO.Path]::GetExtension($Image) -ne '.wux' -or !(Test-Path -LiteralPath $Image -PathType Leaf))) {
    throw 'Mobile Export requires a WUX and both keys.'
}
$trust = Join-Path $root '__work__/ios-trust'
$stage = Join-Path $root "__work__/ios-import/Boom/$Game"
if (Test-Path -LiteralPath $stage) {
    throw "Move the previous import out of $stage before preparing another one."
}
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

# Never copy a generated directory, a save or a log into Files.
foreach ($file in $files.GetEnumerator()) {
    $destination = Join-Path $stage $file.Key
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
    [IO.File]::Copy((Get-Item -LiteralPath $file.Value).FullName, $destination)
}
$digest = (Get-FileHash -LiteralPath (Join-Path $stage $assembly) -Algorithm SHA256).Hash
[IO.Directory]::CreateDirectory($trust) | Out-Null
[IO.File]::WriteAllText((Join-Path $trust "$Game.sha256"), $digest)
if ($Preview) {
    Write-Host "Prepared $Game. Run tools/ios_preview.py with all your prepared game IDs before signing."
    Write-Host "For your device, copy $stage into On My iPhone or iPad > Boom Recompiled > Boom."
    return
}
Write-Host "For your local app build, copy only $Game.sha256 from $trust."
Write-Host "For your device, copy $stage into On My iPhone or iPad > Boom Recompiled Dev > Boom."
