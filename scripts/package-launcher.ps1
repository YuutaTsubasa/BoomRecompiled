#Requires -Version 7.0
# Local, launcher-only Windows x64 smoke package. No game builds or publication.
[CmdletBinding()]
param([switch]$CheckOnly)

$ErrorActionPreference = 'Stop'
if ($env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL -or $env:COMPUTERNAME -ne 'TAILSMACHINE') {
    throw 'Use the maintainer desktop for local packaging. CI must never package or publish.'
}
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $revision = git rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or !$revision) { throw 'Cannot resolve the source revision.' }
    python tools/check-source.py --ref $revision
    if ($LASTEXITCODE -ne 0) { throw 'Source check failed. No files were staged.' }
    $work = Join-Path $root ('__work__/packaging/' + [guid]::NewGuid().ToString('N'))
    $source = New-Item -ItemType Directory -Path "$work/source" -Force
    # Export the checked tree. Never pick binaries or user data from an existing install.
    git archive --format=tar --output="$work/tree.tar" $revision
    if ($LASTEXITCODE -ne 0) { throw 'Cannot export the checked revision.' }
    tar -xf "$work/tree.tar" -C $source.FullName
    if ($LASTEXITCODE -ne 0) { throw 'Cannot extract the source archive.' }
    $project = 'src/Boom.Launcher'
    dotnet build "$source/$project/Boom.Launcher.csproj" -c Release -m:1
    if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }
    $bin = "$source/$project/bin/Release/net11.0"
    $files = @(
        'BoomRecompiled.exe', 'BoomRecompiled.dll', 'BoomRecompiled.deps.json',
        'BoomRecompiled.runtimeconfig.json', 'Boom.Formats.dll', 'Boom.Titles.dll', 'Boom.Wiiu.Runtime.dll', 'SDL3-CS.dll',
        'runtimes/win-x64/native/SDL3.dll', 'Fonts/OFL.txt', 'Fonts/UiFont.png', 'Fonts/UiFont.json'
    )
    $stage = New-Item -ItemType Directory -Path "$work/launcher"
    foreach ($file in $files) {
        $destination = Join-Path $stage.FullName $file
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        Copy-Item -LiteralPath "$bin/$file" -Destination $destination
    }
    foreach ($file in 'LICENSE','LEGAL.md','THIRD_PARTY.md','README.md','README.zh-TW.md') {
        Copy-Item -LiteralPath "$source/$file" -Destination $stage.FullName
    }
    Write-Host "Local launcher staging directory $stage"
    if (!$CheckOnly) {
        $archive = "$work/launcher-local.zip"
        Compress-Archive -Path "$stage/*" -DestinationPath $archive
        Get-FileHash -Algorithm SHA256 -LiteralPath $archive
    }
}
finally {
    Pop-Location
}
