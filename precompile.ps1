# Optional Windows x64 ReadyToRun cache for locally generated Release builds.
[CmdletBinding()]
param(
    [ValidateSet('sc', 'fi', 'rol')]
    [string[]] $Game = @('sc', 'fi', 'rol'),
    [switch] $Force
)
$ErrorActionPreference = 'Stop'
$work = Join-Path $PSScriptRoot '__work__'
$names = @{ sc = 'ShatteredCrystal'; fi = 'FireAndIce'; rol = 'RiseOfLyric' }

function Get-CrossgenCompiler {
    $packages = $env:NUGET_PACKAGES
    if (!$packages) { $packages = Join-Path $env:USERPROFILE '.nuget\packages' }
    $compiler = Join-Path $packages "microsoft.netcore.app.crossgen2.win-x64\$version\tools\crossgen2.exe"
    if (!(Test-Path -LiteralPath $compiler)) {
        $tools = New-Item -ItemType Directory -Force -Path "$work\launcher\tools"
        $project = Join-Path $tools.FullName 'Crossgen.csproj'
        @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>
  <ItemGroup>
    <PackageDownload Include="Microsoft.NETCore.App.Crossgen2.win-x64" Version="[$version]" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project
        dotnet restore $project --packages $packages | Out-Host
        if ($LASTEXITCODE) { throw 'Could not restore the .NET ReadyToRun compiler.' }
    }
    return $compiler
}

$runtime = dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft.NETCore.App 11\.0\.\d+ ' } | Select-Object -Last 1
if ($runtime -notmatch '^Microsoft.NETCore.App (11\.0\.\d+) \[(.+)\]$') { throw 'Install the .NET 11 x64 runtime.' }
$version = $Matches[1]
$framework = Join-Path $Matches[2] $version
foreach ($id in $Game) {
    $name = $names[$id]
    $bin = Join-Path $work "$id\gen\bin\Release\net11.0"
    if (!(Test-Path -LiteralPath "$bin\$name.exe")) { Write-Warning "Skipping $id (no Release build)"; continue }
    $out = Join-Path $work "$id\ready"
    New-Item -ItemType Directory -Force -Path $out | Out-Null
    $source = Get-Item -LiteralPath "$bin\$name.dll"
    $compiled = "$out\$name.dll"
    $stamp = "$out\complete.txt"
    $key = "$($source.LastWriteTimeUtc.Ticks)/$($source.Length)"
    $reuse = !$Force -and (Test-Path -LiteralPath $stamp) -and (Test-Path -LiteralPath $compiled) -and
        ([string](Get-Content -LiteralPath $stamp -Raw)).Trim() -eq "$key/$((Get-Item -LiteralPath $compiled).Length)"
    # Mark incomplete until the assembly and all its dependencies are in place.
    Set-Content -LiteralPath $stamp -Value 'pending' -Encoding ascii
    if (!$reuse) {
        Write-Host "Precompiling $name..."
        $compiler = Get-CrossgenCompiler
        $refs = Get-ChildItem -LiteralPath $bin -Filter '*.dll' | Where-Object BaseName -ne $name |
            ForEach-Object { "-r:$($_.FullName)" }
        & $compiler $source.FullName "-r:$framework\*.dll" @refs -O --parallelism:6 -o "$compiled.tmp"
        if ($LASTEXITCODE) { throw "Compilation failed for $name" }
        Move-Item -LiteralPath "$compiled.tmp" -Destination $compiled -Force
    }
    Get-ChildItem -LiteralPath $bin | Where-Object { $_.Name -ne $source.Name -and $_.Extension -ne '.pdb' } |
        Copy-Item -Destination $out -Recurse -Force
    Set-Content -LiteralPath $stamp -Value "$key/$((Get-Item -LiteralPath $compiled).Length)" -Encoding ascii
    Write-Host "$name ready"
}
