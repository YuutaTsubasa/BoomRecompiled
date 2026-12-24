[CmdletBinding()]
param([string]$MsysRoot = (Join-Path $env:SystemDrive 'msys64'))

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path -Parent $PSScriptRoot
$cache = Join-Path (Resolve-Path (Join-Path $root '../..')) '__work__/bink'
$source = Join-Path $cache 'mobipeg'
$revision = '9be301440827cbb297bc99a5cebdfa1011df648a'
$bash = Join-Path $MsysRoot 'usr/bin/bash.exe'
if (!(Test-Path -LiteralPath $bash) -or !(Test-Path -LiteralPath (Join-Path $MsysRoot 'mingw64/bin/gcc.exe'))) {
    throw 'The video helper needs MSYS2 with mingw-w64-x86_64-gcc. Pass -MsysRoot for a custom installation.'
}
New-Item -ItemType Directory -Force -Path $cache | Out-Null
if (!(Test-Path -LiteralPath (Join-Path $source .git))) {
    git init --quiet $source
    git -C $source remote add origin https://github.com/quatric/mobipeg.git
}
$commits = git -C $source rev-list --all --max-count=1
if (!$commits) {
    git -C $source fetch --depth 1 origin $revision
    git -C $source checkout --quiet --detach $revision
}
if ((git -C $source rev-parse HEAD) -ne $revision) {
    throw "Expected mobipeg revision $revision at $source"
}
$make = Join-Path $cache 'makestage'
if (!(Test-Path -LiteralPath (Join-Path $MsysRoot 'usr/bin/make.exe')) -and
    !(Test-Path -LiteralPath (Join-Path $make 'usr/bin/make.exe'))) {
    $package = Join-Path $cache 'make-4.4.1-3-x86_64.pkg.tar.zst'
    $hash = 'AF0BDBA17F06FE037F0194069ADAA31A8FE45F1A11381501896AEA1FAE37BD5D'
    if (!(Test-Path -LiteralPath $package)) {
        Invoke-WebRequest -Uri 'https://repo.msys2.org/msys/x86_64/make-4.4.1-3-x86_64.pkg.tar.zst' -OutFile "$package.download"
        if ((Get-FileHash -LiteralPath "$package.download").Hash -ne $hash) { throw 'MSYS2 make download checksum mismatch.' }
        Move-Item -LiteralPath "$package.download" -Destination $package
    }
    if ((Get-FileHash -LiteralPath $package).Hash -ne $hash) { throw 'MSYS2 make checksum mismatch.' }
    New-Item -ItemType Directory -Force -Path $make | Out-Null
    tar -xf $package -C $make usr/bin/make.exe
}
Push-Location -LiteralPath $root
try {
    & $bash tools/bink-video/build.sh
    if ($LASTEXITCODE) { throw 'Could not build the Bink 2 decoder.' }
} finally {
    Pop-Location
}
