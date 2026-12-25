param(
    [string]$OutputDirectory = "$PSScriptRoot/../__work__/android-vulkan/out",
    [string]$Ndk = $env:ANDROID_NDK_HOME,
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
if (!$Ndk) { $Ndk = "$env:ANDROID_HOME/ndk/29.0.13599879" }
if (!(Test-Path "$Ndk/ndk-build.cmd")) { throw 'Pass -Ndk with a Windows Android NDK 29 directory.' }
$compiler = "$Ndk/toolchains/llvm/prebuilt/windows-x86_64/bin/clang++.exe"
$cache = (New-Item -ItemType Directory -Force "$PSScriptRoot/../__work__/android-vulkan").FullName.Replace('\','/')
$out = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
if ($cache -match '\s' -or $Ndk -match '\s') { throw 'ndk-build needs a checkout and NDK path without spaces.' }

# Make cannot resolve some of the NDK's nested SPIR-V paths beyond MAX_PATH.
# Build from an ignored, local source copy. Invalidate it when the NDK changes.
$shader = "$cache/shaderc"
$revision = (Get-FileHash "$Ndk/source.properties").Hash
if (!(Test-Path "$cache/revision.txt") -or (Get-Content "$cache/revision.txt" -Raw).Trim() -ne $revision) {
    if (Test-Path $shader) { throw "Use a fresh __work__/android-vulkan cache for this NDK." }
    Copy-Item -LiteralPath "$Ndk/sources/third_party/shaderc" -Destination $shader -Recurse
    Set-Content "$cache/revision.txt" $revision
}

# Use the individual archives. Shaderc's combined archive recipe expects a POSIX shell.
$names = 'glslang','OGLCompiler','OSDependent','shaderc','shaderc_util','SPIRV','HLSL','SPIRV-Tools','SPIRV-Tools-opt'
& "$Ndk/ndk-build.cmd" -j4 NDK_PROJECT_PATH=null "APP_BUILD_SCRIPT=$shader/Android.mk" APP_PLATFORM=android-33 APP_ABI=arm64-v8a APP_STL=c++_static "APP_CPPFLAGS=-ffile-prefix-map=$shader=shaderc" "NDK_OUT=$cache/obj" "NDK_LIBS_OUT=$cache/libs" APP_OPTIM=release APP_SHORT_COMMANDS=true @names
if ($LASTEXITCODE) { throw 'NDK Shaderc build failed.' }

$flags = @('--target=aarch64-linux-android33', '-std=c11', '-O2', '-Wall', '-Wextra', '-Werror',
    '-fvisibility=hidden', "-I$shader/libshaderc/include", '-x', 'c')
$libs = @('-x', 'none', '-static-libstdc++', '-Wl,--exclude-libs,ALL', '-Wl,--no-undefined',
    '-Wl,-z,max-page-size=16384', '-Wl,--gc-sections', '-s', '-lvulkan', '-llog')
$libs += $names | ForEach-Object { "$cache/obj/local/arm64-v8a/lib$_.a" }
foreach ($backend in 'ctr','gx2') {
    $module = if ($backend -eq 'ctr') { 'libboom_vulkan.so' } else { 'libboom_gx2.so' }
    $defines = @()
    if ($backend -eq 'gx2') { $defines += '-DGX2' }
    & $compiler @flags @defines -shared -fPIC "-Wl,-soname,$module" "$PSScriptRoot/../src/Boom.Vulkan/runtime.c" @libs -o "$out/$module"
    if ($LASTEXITCODE) { throw "Failed to build $module." }

    if ($Test) {
        & $compiler @flags -fPIE -pie "$PSScriptRoot/../tests/vulkan/$backend-smoke.c" @libs -o "$out/$backend-smoke"
        if ($LASTEXITCODE) { throw "Failed to build $backend-smoke." }
    }
}

if ($Test) {
    & $compiler @flags -DBOOM_TEST_SOFTWARE_BC -fPIE -pie "$PSScriptRoot/../tests/vulkan/gx2-smoke.c" @libs -o "$out/gx2-bc-smoke"
    if ($LASTEXITCODE) { throw 'Failed to build GX2 software BC test.' }
}
