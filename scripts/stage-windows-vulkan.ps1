#Requires -Version 7.0
# Called only by package-launcher.ps1, inside a new staging directory.
param([Parameter(Mandatory)][string]$Stage)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL -or $env:COMPUTERNAME -ne 'TAILSMACHINE') {
    throw 'Windows previews are built only on the local maintainer desktop.'
}

# Keep the shared compiler and its notices in sync. Review new SDK builds before updating.
$shaderc = "$env:VULKAN_SDK/Bin/shaderc_shared.dll"
$compilerHash = 'E51AAA1A94F3F1D474396068688ADB9F7449DC350F92E9F23D4A4DECE9EA5BED'
if ((Get-FileHash -LiteralPath $shaderc).Hash -ne $compilerHash) {
    throw 'Use the reviewed Windows Vulkan SDK 1.4.363.0 with Shaderc v2026.4.'
}
$tag = 'vulkan-sdk-1.4.363.0'
$licenses = [ordered]@{
    'google/shaderc/v2026.4/LICENSE' = 'C71D239DF91726FC519C6EB72D318EC65820627232B2F796219E87DCF35D0AB4'
    "KhronosGroup/glslang/$tag/LICENSE.txt" = '17E70C676E1521FF3E4686F04A2053D93A7E28A33BE8DE7EC37AB0FF72FEB677'
    "KhronosGroup/glslang/$tag/glslang/MachineIndependent/gl_types.h" = 'F5F31CBB457A6AE11EB42DD14773C5AB6D39FE06DC6BBAB52DF5F663F1C5CDBA'
    "KhronosGroup/SPIRV-Tools/$tag/LICENSE" = 'CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30'
    "KhronosGroup/SPIRV-Headers/$tag/LICENSE" = 'EA43B1DE38A6F90C488800D66DEC1ED671E68CDA530266BC96951FB5B6307613'
    "KhronosGroup/Vulkan-Headers/$tag/LICENSE.md" = '95AD366D23FADF701D355BC45FB8B82AE2D700239471D35D41286AC3B08FF903'
}

$out = New-Item -ItemType Directory -Path "$Stage/publish/Vulkan"
$notices = "Windows Vulkan modules, Vulkan SDK 1.4.363.0`nShaderc shared library, copyright 2015 The Shaderc Authors. All rights reserved.`n"
foreach ($path in $licenses.Keys) {
    $uri = "https://raw.githubusercontent.com/$path"
    $file = "$Stage/$($licenses[$path]).txt"
    Invoke-WebRequest -Uri $uri -OutFile $file -MaximumRetryCount 2
    if ((Get-FileHash -LiteralPath $file).Hash -ne $licenses[$path]) { throw "License mismatch for $path" }
    $text = [IO.File]::ReadAllText($file)
    if ($path.EndsWith('gl_types.h')) { $text = $text.Substring(0, $text.IndexOf('*/') + 2) }
    $notices += "`n$uri`n`n$text`n"
}
[IO.File]::WriteAllText("$out/NOTICES.txt", $notices)

foreach ($backend in 'ctr', 'gx2') {
    $module = if ($backend -eq 'gx2') { 'boom_gx2.dll' } else { 'boom_vulkan.dll' }
    & "$PSScriptRoot/../tools/build-vulkan.ps1" -Backend $backend -OutputDirectory "$Stage/$backend" -Test
    Copy-Item -LiteralPath "$Stage/$backend/$module" -Destination $out
}
Copy-Item -LiteralPath $shaderc -Destination $out
