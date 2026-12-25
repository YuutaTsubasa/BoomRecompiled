#Requires -Version 7.0
# Local desktop launcher previews only. No game builds or publication.
[CmdletBinding()]
param(
    [switch]$CheckOnly,
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$PreviewVersion,
    [ValidateSet('win-x64','linux-x64','osx-arm64','all')][string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL -or $env:COMPUTERNAME -ne 'TAILSMACHINE') {
    throw 'Use the maintainer desktop for local packaging. CI must never package or publish.'
}
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    git diff --quiet HEAD --
    if ($LASTEXITCODE -ne 0) { throw 'Commit tracked changes before staging the preview.' }
    $options = @()
    if ($PreviewVersion) { $options = @('--preview-version', $PreviewVersion) }
    $revision = git rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or !$revision) { throw 'Cannot resolve the source revision.' }
    python tools/check-source.py --ref $revision
    if ($LASTEXITCODE -ne 0) { throw 'Source check failed. No files were staged.' }
    $work = Join-Path $root ('__work__/packaging/' + [guid]::NewGuid().ToString('N'))
    $source = New-Item -ItemType Directory -Path "$work/source" -Force
    # Export the checked tree. Never pick binaries or user data from an existing install.
    git --no-replace-objects -c core.autocrlf=false archive --format=tar --output="$work/tree.tar" $revision
    if ($LASTEXITCODE -ne 0) { throw 'Cannot export the checked revision.' }
    tar -xf "$work/tree.tar" -C $source.FullName
    if ($LASTEXITCODE -ne 0) { throw 'Cannot extract the source archive.' }

    $targets = if ($Runtime -eq 'all') { 'win-x64','linux-x64','osx-arm64' } else { $Runtime.ToLowerInvariant() }
    $action = if ($CheckOnly) { 'stage' } else { 'package' }
    foreach ($rid in $targets) {
        dotnet publish "$source/src/Boom.Launcher/Boom.Launcher.csproj" -c Release -m:1 -r $rid --self-contained false -p:UseAppHost=true -p:DebugType=None -p:DebugSymbols=false -o "$work/$rid/publish"
        if ($LASTEXITCODE -ne 0) { throw "Launcher build failed for $rid." }
        if ($PreviewVersion -and $rid -eq 'win-x64') {
            & "$source/scripts/stage-windows-vulkan.ps1" -Stage "$work/$rid"
        }
        python "$source/tools/launcher-package.py" $action $work $rid $revision @options
        if ($LASTEXITCODE -ne 0) { throw "Launcher validation failed for $rid." }
    }
}
finally {
    Pop-Location
}
