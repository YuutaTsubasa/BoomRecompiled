#Requires -Version 7.0
# Run from the verified Git export produced by package-launcher.ps1.
param(
    [Parameter(Mandatory)][string]$Stage,
    [Parameter(Mandatory)][string]$LockScript
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL -or $env:COMPUTERNAME -ne 'TAILSMACHINE') {
    throw 'Mac previews are staged only on the local maintainer desktop.'
}

$remote = 'boom-recompiled/native-' + [guid]::NewGuid().ToString('N')
$out = New-Item -ItemType Directory -Path "$Stage/publish/Vulkan"
$source = Join-Path $PSScriptRoot '../src/Boom.Vulkan'
$inputs = @(
    'runtime.c', 'depth_copy.h', 'gx2_bc.h', 'gx2_image_sampling.h', 'gx2_image_targets.h',
    'gx2_image_transfer.h', 'gx2_images.h', 'gx2_pipeline.h', 'gx2_lookahead.h', 'gx2_resources.h', 'gx2_state.h',
    'images.h', 'interpolation.h', 'mac_shader.h', 'ops.h', 'pipeline.h', 'present.h', 'present_modes.h', 'programs.h', 'state.h'
) | ForEach-Object { Join-Path $source $_ }
$inputs += Join-Path $PSScriptRoot 'stage-macos-vulkan.sh'
$outputs = 'libboom_vulkan.dylib', 'libboom_gx2.dylib', 'libMoltenVK.dylib', 'libglslang.dylib', 'NOTICES.txt'

& $LockScript -Name mac -Minutes 8 -What 'Build portable Boom Mac renderers' -ScriptBlock {
    ssh -o BatchMode=yes mac "mkdir $remote"
    if ($LASTEXITCODE) { throw 'Cannot create a fresh Mac build directory.' }
    scp -q -B @inputs "mac:$remote/"
    if ($LASTEXITCODE) { throw 'Cannot stage the Mac renderer sources.' }
    ssh -o BatchMode=yes mac "cd $remote && bash stage-macos-vulkan.sh"
    if ($LASTEXITCODE) { throw 'Mac renderer build failed.' }
    $files = $outputs | ForEach-Object { "mac:$remote/Vulkan/$_" }
    scp -q -B @files $out.FullName
    if ($LASTEXITCODE) { throw 'Cannot retrieve the Mac renderers.' }
}
if ($LASTEXITCODE) { throw 'Mac renderer staging did not complete.' }
