param(
    [string]$WorkDirectory = "$PSScriptRoot/../__work__",
    [ValidateSet('rol','sc','fi')][string[]]$Game = @('rol','sc','fi')
)
$ErrorActionPreference = 'Stop'
$work = (Resolve-Path -LiteralPath $WorkDirectory).Path
$games = @{ rol = 'RiseOfLyric'; sc = 'ShatteredCrystal'; fi = 'FireAndIce' }
$built = @{}
foreach ($id in ($Game | Select-Object -Unique)) {
    $dir = Join-Path $work $id
    $bin = Join-Path $dir 'gen/bin/Release/net11.0'
    $exe = "$($games[$id]).exe"
    if (!(Test-Path -LiteralPath "$bin/$exe" -PathType Leaf)) {
        Write-Warning "Skipping $id. Build $exe locally first."
        continue
    }

    $backend = if ($id -eq 'rol') { 'gx2' } else { 'ctr' }
    $module = if ($id -eq 'rol') { 'boom_gx2.dll' } else { 'boom_vulkan.dll' }
    $out = Join-Path $work "$backend-vulkan"
    if (!$built[$backend]) {
        & "$PSScriptRoot/build-vulkan.ps1" -Backend $backend -OutputDirectory $out -Test
        $built[$backend] = $true
    }

    foreach ($target in $bin, "$dir/ready") {
        if (!(Test-Path -LiteralPath "$target/$exe" -PathType Leaf)) { continue }

        Copy-Item -LiteralPath "$out/$module", "$out/shaderc_shared.dll" -Destination $target -Force
        Write-Host "Installed $module and Shaderc for $target/$exe"
    }
}
if (!$built.Count) { throw 'No local Windows game builds found.' }
