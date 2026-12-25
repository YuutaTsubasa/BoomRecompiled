param(
    [Parameter(Mandatory)][ValidateSet('ctr','gx2')][string]$Backend,
    [string]$OutputDirectory,
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
if (!$env:VULKAN_SDK) { throw 'Install the Vulkan SDK for Windows with shaderc.' }
if (!(Get-Command cl.exe -ErrorAction SilentlyContinue)) {
    $vs = & "${env:ProgramFiles(x86)}/Microsoft Visual Studio/Installer/vswhere.exe" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw "Install Visual Studio C++ build tools for x64." }
    Import-Module "$vs/Common7/Tools/Microsoft.VisualStudio.DevShell.dll"
    Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64' | Out-Null
}
if (!$OutputDirectory) { $OutputDirectory = "$PSScriptRoot/../__work__/$Backend-vulkan" }
$out = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$module = if ($Backend -eq 'gx2') { 'boom_gx2' } else { 'boom_vulkan' }
$flags = @('/nologo', '/std:c11', '/W4', '/WX', '/O2', "/I$env:VULKAN_SDK/Include")
$libs = @('/link', "/LIBPATH:$env:VULKAN_SDK/Lib", 'vulkan-1.lib', 'shaderc_shared.lib')
$defines = @()
if ($Backend -eq 'gx2') { $defines += '/DGX2' }
cl.exe @flags /LD @defines "$PSScriptRoot/../src/Boom.Vulkan/runtime.c" /Fo"$out/$Backend.obj" /Fe"$out/$module.dll" @libs
if ($LASTEXITCODE) { throw "Vulkan build failed for $Backend." }
Copy-Item "$env:VULKAN_SDK/Bin/shaderc_shared.dll" $out -Force

if ($Test) {
    cl.exe @flags "$PSScriptRoot/../tests/vulkan/$Backend-smoke.c" /Fo"$out/$Backend-smoke.obj" /Fe"$out/$Backend-smoke.exe" @libs
    if ($LASTEXITCODE) { throw 'Vulkan test build failed.' }
    & "$out/$Backend-smoke.exe"
    if ($LASTEXITCODE) { throw 'Vulkan smoke test failed.' }

    if ($Backend -eq 'gx2') {
        cl.exe @flags /DBOOM_TEST_SOFTWARE_BC /DBOOM_TEST_METAL_DEPTH "$PSScriptRoot/../tests/vulkan/gx2-smoke.c" /Fo"$out/software-bc.obj" /Fe"$out/software-bc.exe" @libs
        if ($LASTEXITCODE) { throw 'Software BC test build failed.' }
        & "$out/software-bc.exe"
        if ($LASTEXITCODE) { throw 'Software BC test failed.' }
    }
}
