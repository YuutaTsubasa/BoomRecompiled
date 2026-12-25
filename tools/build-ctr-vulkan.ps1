param([string]$OutputDirectory = "$PSScriptRoot/../__work__/ctr-vulkan", [switch]$Test)
$ErrorActionPreference = 'Stop'
if (!$env:VULKAN_SDK) { throw 'Install the Vulkan SDK for Windows with shaderc.' }
if (!(Get-Command cl.exe -ErrorAction SilentlyContinue)) {
    $vs = & "${env:ProgramFiles(x86)}/Microsoft Visual Studio/Installer/vswhere.exe" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw "Install Visual Studio C++ build tools for x64." }
    Import-Module "$vs/Common7/Tools/Microsoft.VisualStudio.DevShell.dll"
    Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
}
$out = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
cl.exe /nologo /std:c11 /W4 /WX /O2 /LD /I"$env:VULKAN_SDK/Include" "$PSScriptRoot/../src/Boom.Vulkan/ctr.c" /Fo"$out/ctr.obj" /Fe"$out/boom_vulkan.dll" /link /LIBPATH:"$env:VULKAN_SDK/Lib" vulkan-1.lib shaderc_shared.lib
if ($LASTEXITCODE) { throw '3DS Vulkan build failed.' }
Copy-Item "$env:VULKAN_SDK/Bin/shaderc_shared.dll" $out -Force

if ($Test) {
    cl.exe /nologo /std:c11 /W4 /WX /O2 /I"$env:VULKAN_SDK/Include" "$PSScriptRoot/../tests/vulkan/ctr-smoke.c" /Fo"$out/ctr-smoke.obj" /Fe"$out/ctr-smoke.exe" /link /LIBPATH:"$env:VULKAN_SDK/Lib" vulkan-1.lib shaderc_shared.lib
    if ($LASTEXITCODE) { throw 'Vulkan test build failed.' }
    & "$out/ctr-smoke.exe"
    if ($LASTEXITCODE) { throw 'Vulkan smoke test failed.' }
}
