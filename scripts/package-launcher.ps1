#Requires -Version 7.0
# Local desktop launcher previews only. No game builds or publication.
[CmdletBinding()]
param(
    [switch]$CheckOnly,
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$PreviewVersion,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$IosPreviewSha256,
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
        $portable = [bool]$PreviewVersion
        $publish = @('--self-contained', 'false')
        if ($portable) {
            # The ZIP already compresses the assemblies. Keep them directly loadable in the EXE.
            $publish = @('--self-contained', 'true', '-p:BoomPortable=true', '-p:PublishSingleFile=true',
                         '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:PublishTrimmed=false',
                         '-p:EnableCompressionInSingleFile=false')
        }
        if ($portable -and $rid -eq 'linux-x64') { $publish += '-p:BoomLinuxRoslyn=true' }
        if ($portable -and $IosPreviewSha256) { $publish += "-p:BoomIosPreviewSha256=$IosPreviewSha256" }
        dotnet publish "$source/src/Boom.Launcher/Boom.Launcher.csproj" -c Release -m:1 -r $rid @publish -p:UseAppHost=true -p:DebugType=None -p:DebugSymbols=false -o "$work/$rid/publish"
        if ($LASTEXITCODE -ne 0) { throw "Launcher build failed for $rid." }
        if ($portable) {
            # Match the exact runtime pack selected by restore, even with several SDKs installed.
            $assets = Get-Content -Raw "$source/src/Boom.Launcher/obj/project.assets.json" | ConvertFrom-Json -AsHashtable
            $packName = "Microsoft.NETCore.App.Runtime.$rid"
            $pack = $assets.project.frameworks.'net11.0'.downloadDependencies |
                Where-Object name -eq $packName
            if ($pack.version -notmatch '^\[(11\.\d+\.\d+), \1\]$') { throw 'Unexpected .NET runtime version.' }
            $runtimeDirectory = $assets.packageFolders.Keys |
                ForEach-Object { Join-Path $_ "microsoft.netcore.app.runtime.$rid/$($Matches[1])" } |
                Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
            if (!$runtimeDirectory) { throw 'Missing .NET runtime pack.' }
            $notices = New-Item -ItemType Directory -Path "$work/$rid/publish/notices/dotnet" -Force
            Copy-Item -LiteralPath "$runtimeDirectory/LICENSE.TXT", "$runtimeDirectory/THIRD-PARTY-NOTICES.TXT" -Destination $notices
            if ($rid -eq 'win-x64') {
                & "$source/scripts/stage-windows-vulkan.ps1" -Stage "$work/$rid"
            } elseif ($rid -eq 'osx-arm64') {
                if (!$MacLockScript) {
                    $gitDir = git rev-parse --path-format=absolute --git-common-dir
                    $projects = Split-Path -Parent (Split-Path -Parent $gitDir)
                    $MacLockScript = Join-Path $projects 'tailsmachine-ops/tools/lock/With-Lock.ps1'
                }
                & "$source/scripts/stage-macos-vulkan.ps1" -Stage "$work/$rid" -LockScript (Resolve-Path -LiteralPath $MacLockScript).Path
            }
        }
        python "$source/tools/launcher-package.py" $action $work $rid $revision @options
        if ($LASTEXITCODE -ne 0) { throw "Launcher validation failed for $rid." }
    }
}
finally {
    Pop-Location
}
