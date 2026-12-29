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
        throw "$Label SHA-256 mismatch. Check your image and game selection."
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

# Desktop previews keep only the build inputs. Read the profile directly
# so -VerifyOnly and rejected images still leave no files behind.
function Get-GameProfiles {
    if (!(Test-Path -LiteralPath $kit -PathType Leaf)) {
        return Get-Content -LiteralPath (Join-Path $root 'config/games.json') -Raw
    }
    $archive = [IO.Compression.ZipFile]::OpenRead($kit)
    try {
        $reader = [IO.StreamReader]::new($archive.GetEntry('config/games.json').Open())
        try { return $reader.ReadToEnd() }
        finally { $reader.Dispose() }
    } finally { $archive.Dispose() }
}

function Get-BuildSource {
    if (!(Test-Path -LiteralPath $kit -PathType Leaf)) { return $root }
    # Keep generated projects and saves at their usual paths. Publish the
    # kit only after a complete extraction, and never overwrite old sources.
    $id = (Get-FileHash -LiteralPath $kit -Algorithm SHA256).Hash.Substring(0, 16)
    $cache = Join-Path $root '__work__/build'
    $target = Join-Path $cache $id
    if (!(Test-Path -LiteralPath $target -PathType Container)) {
        $temp = Join-Path $cache ([guid]::NewGuid().ToString('N'))
        [IO.Compression.ZipFile]::ExtractToDirectory($kit, $temp)
        [IO.Directory]::Move($temp, $target)
    }
    return $target
}

$root = Split-Path -Parent $PSScriptRoot
$kit = Join-Path $PSScriptRoot 'build.zip'
$Game = $Game.ToLowerInvariant()
$games = Get-GameProfiles | ConvertFrom-Json
$profile = $games.$Game
$source = Get-Item -LiteralPath $Image
$volume = $Game -eq 'rol' -and ($source.PSIsContainer -or $source.Extension -eq '.wua')
$archive = $Game -ne 'rol' -and $source -is [System.IO.FileInfo] -and $source.Extension -eq '.cia'
if (!$volume -and !$archive) {
    $candidates = @($games.PSObject.Properties | Where-Object {
        ($_.Name -eq $Game -or $_.Name.StartsWith("$Game-")) -and
            $source -is [System.IO.FileInfo] -and $_.Value.imageSize -eq $source.Length
    })
    if (!$candidates.Count) {
        if ($Game -eq 'rol' -and $profile.PSObject.Properties['verifyOnly']) {
            foreach ($disc in $profile.verifyOnly) {
                if ($disc.imageSize -ne $source.Length) { continue }
                Assert-FileDigest $source.FullName $disc.imageSha256 $disc.productCode
                $status = "$($profile.assembly) ($($disc.region), $($disc.productCode)) image verified. Playback is unavailable for this region."
                if (!$VerifyOnly) { throw $status }
                Write-Host $status
                return
            }
        }
        throw "Unexpected image size for $Game. Check the version and image format."
    }
    $digest = (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash
    $matching = @($candidates | Where-Object { $_.Value.imageSha256 -eq $digest })
    if ($matching.Count -ne 1) { throw "$Game SHA-256 mismatch. Check your image and game selection." }
    $profile = $matching[0].Value
    Write-Host "Verified $($profile.assembly) ($($profile.region)) image."
    if ($VerifyOnly) { return }
}

if ($Game -eq 'rol' -and !$volume) {
    if (!$DiscKey) { $DiscKey = [IO.Path]::ChangeExtension($source.FullName, '.disckey') }
    if (!$CommonKey) { $CommonKey = Join-Path $source.DirectoryName 'wiiu-common.key' }
    $DiscKey = Resolve-KeyFile $DiscKey
    $CommonKey = Resolve-KeyFile $CommonKey
}

$dir = Join-Path $root "__work__/$Game"
if ($profile.PSObject.Properties['buildVersion']) { $dir += "-v$($profile.buildVersion)" }
$build = Get-BuildSource
$cli = Join-Path $build 'src/Boom.Cli/bin/Release/net11.0/Boom.Cli.dll'
Invoke-LocalDotnet build (Join-Path $build 'src/Boom.Cli/Boom.Cli.csproj') -c Release '-m:1'
if ($archive) {
    $name = Invoke-LocalDotnet $cli verify-cia $Game $source.FullName
    $profile = $games.$name
    Write-Host "Verified $($profile.assembly) ($($profile.region)) CIA application."
    if ($VerifyOnly) { return }
    if ($profile.PSObject.Properties['buildVersion']) { $dir += "-v$($profile.buildVersion)" }
}
if ($volume) {
    $version = [int](Invoke-LocalDotnet $cli rol-volume $source.FullName)
    Write-Host "Verified US Rise of Lyric v$version executable."
    if ($VerifyOnly) { return }
    if ($version -ne 0) { $dir += "-v$version" }
}
$gen = Join-Path $dir 'gen'
if ($Game -eq 'rol') {
    $rpx = Join-Path $dir 'code/WiiULauncher.rpx'
    if ($volume) {
        Invoke-LocalDotnet $cli rol-volume $source.FullName $dir $version
    } else {
        Invoke-LocalDotnet $cli wux-get $source.FullName $DiscKey $CommonKey '/code/WiiULauncher.rpx' $dir
        Assert-FileDigest $rpx $profile.executableSha256 'Wii U executable'
    }
    if (Test-Path -LiteralPath $kit -PathType Leaf) {
        Invoke-LocalDotnet $cli ppc-emit $rpx $gen --split-build
    } else {
        Invoke-LocalDotnet $cli ppc-emit $rpx $gen
    }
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

# The generated translation can contain hundreds of MB of C#. Keep it out
# of the persistent compiler server and limit concurrent compiler work.
$processors = $env:DOTNET_PROCESSOR_COUNT
try {
    $env:DOTNET_PROCESSOR_COUNT = [Math]::Min([Environment]::ProcessorCount, 6)
    Invoke-LocalDotnet build (Join-Path $gen 'Boom.Generated.csproj') -c Release '-m:1' '-p:UseSharedCompilation=false'
} finally {
    $env:DOTNET_PROCESSOR_COUNT = $processors
}
Write-Host "Built $($profile.assembly) locally. Select the same image in the launcher."
