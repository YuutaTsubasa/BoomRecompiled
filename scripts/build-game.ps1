#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('sc', 'fi', 'rol')][string]$Game,
    [Parameter(Mandatory)][string]$Image,
    [string]$DiscKey,
    [string]$CommonKey,
    [switch]$VerifyOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL) {
    throw 'Game preparation is local only. Never send an image or keys to CI.'
}

function Assert-FileDigest([string]$Path, [string]$Expected, [string]$Label) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Expected) {
        throw "$Label SHA-256 mismatch. Check your US image and game selection."
    }
}

function Resolve-KeyFile([string]$Path) {
    $file = Get-Item -LiteralPath $Path
    if ($file -isnot [System.IO.FileInfo] -or $file.Length -ne 16) {
        throw 'A Wii U key must be a 16-byte binary file.'
    }
    return $file.FullName
}

function Invoke-LocalDotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "Local build step failed (exit $LASTEXITCODE)." }
}

$root = Split-Path -Parent $PSScriptRoot
$Game = $Game.ToLowerInvariant()
$games = Get-Content -LiteralPath (Join-Path $root 'config/games.json') -Raw | ConvertFrom-Json
$profile = $games.$Game
$source = Get-Item -LiteralPath $Image
if ($source -isnot [System.IO.FileInfo] -or $source.Length -ne $profile.imageSize) {
    throw "Unexpected image size for $Game. See docs/local-games.md."
}
Assert-FileDigest $source.FullName $profile.imageSha256 $Game
Write-Host "Verified $($profile.assembly) ($($profile.region)) image."
if ($VerifyOnly) { return }

if ($Game -eq 'rol') {
    if (!$DiscKey) { $DiscKey = [IO.Path]::ChangeExtension($source.FullName, '.disckey') }
    if (!$CommonKey) { $CommonKey = Join-Path $source.DirectoryName 'wiiu-common.key' }
    $DiscKey = Resolve-KeyFile $DiscKey
    $CommonKey = Resolve-KeyFile $CommonKey
}

$dir = Join-Path $root "__work__/$Game"
$gen = Join-Path $dir 'gen'
$cli = Join-Path $root 'src/Boom.Cli/bin/Release/net11.0/Boom.Cli.dll'
Invoke-LocalDotnet build (Join-Path $root 'src/Boom.Cli/Boom.Cli.csproj') -c Release '-m:1'
if ($Game -eq 'rol') {
    $rpx = Join-Path $dir 'code/WiiULauncher.rpx'
    Invoke-LocalDotnet $cli wux-get $source.FullName $DiscKey $CommonKey '/code/WiiULauncher.rpx' $dir
    Assert-FileDigest $rpx $profile.executableSha256 'Wii U executable'
    Invoke-LocalDotnet $cli ppc-emit $rpx $gen
} else {
    Invoke-LocalDotnet $cli extract $source.FullName $dir
    Assert-FileDigest (Join-Path $dir 'code.bin') $profile.executableSha256 '3DS executable'
    Assert-FileDigest (Join-Path $dir 'exheader.bin') $profile.headerSha256 '3DS extended header'
    $previousEmit = $env:BOOM_EMIT
    $previousAssembly = $env:BOOM_ASSEMBLY
    try {
        $env:BOOM_EMIT = $gen
        $env:BOOM_ASSEMBLY = $profile.assembly
        Invoke-LocalDotnet $cli scan $dir
    } finally {
        $env:BOOM_EMIT = $previousEmit
        $env:BOOM_ASSEMBLY = $previousAssembly
    }
}

Invoke-LocalDotnet build (Join-Path $gen 'Boom.Generated.csproj') -c Release '-m:1'
Write-Host "Built $($profile.assembly) locally. Select the same image in the launcher."
