param(
    [string]$AnalyzerRoot = (Join-Path $PSScriptRoot '../../Codex/Analyzers'),
    [string]$Project = 'Boom.*',
    [switch]$Summary
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$targets = Join-Path $PSScriptRoot 'Yts.targets'
$check = [guid]::NewGuid().ToString('N')
$own = @{}
$linked = @{}
$external = @('BoomTriedRemake','FreeRidersRemake') | ForEach-Object {
    [IO.Path]::GetFullPath((Join-Path $root "../$_")) + [IO.Path]::DirectorySeparatorChar
}
$projects = @(Get-ChildItem -Path "$root/src/$Project/*.csproj" -File)
if (!$projects.Count) { throw "No matching projects for $Project" }

dotnet build "$AnalyzerRoot/src/Yts.Analyzers.csproj" -c Release --no-restore -m:1 -v:q
if ($LASTEXITCODE) { throw 'Build the local analyzer first.' }
$dll = (Resolve-Path "$AnalyzerRoot/src/bin/Release/net11.0/Yts.Analyzers.dll").Path
dotnet build "$root/BoomRecompiled.slnx" --no-restore -m:1 -c Release -v:q
if ($LASTEXITCODE) { throw 'The solution must build before analysis.' }

foreach ($item in $projects) {
    $options = @(
        '--no-dependencies', '--no-restore', '-m:1', '-v:q', '-clp:NoSummary',
        '-p:GenerateFullPaths=true', '-p:RunAnalyzers=true', '-p:RunAnalyzersDuringBuild=true',
        "-p:CustomAfterMicrosoftCommonTargets=$targets", "-p:YtsAnalyzerPath=$dll", "-p:YtsCheckId=$check"
    )
    $lines = dotnet build $item.FullName -c Release @options
    $exit = $LASTEXITCODE
    $found = 0
    $before = $own.Count
    foreach ($line in $lines) {
        if ($line -notmatch '^(.+\.cs)\((\d+,\d+)\): error (YTS\d+):') {
            if ($line -match '\b(error|AD0001|CS8032|CS8034|CS9057)\b') { throw $line }
            if ($line -match '\bwarning\b') { Write-Warning $line }
            continue
        }
        $found++
        $path = [IO.Path]::GetFullPath($Matches[1])
        $key = "$path($($Matches[2])) $($Matches[3])"
        if ($path.StartsWith($external[0], [StringComparison]::OrdinalIgnoreCase) -or
            $path.StartsWith($external[1], [StringComparison]::OrdinalIgnoreCase)) {
            $linked[$key] = $true
            continue
        }
        if (!$Summary -and !$own.ContainsKey($key)) { Write-Host $line }
        $own[$key] = $Matches[3]
    }
    if ($exit -and !$found) { throw "No analyzer results for $item" }
    Write-Host "$($item.BaseName)  $($own.Count - $before) unique local diagnostics"
}
$own.Values | Group-Object | Sort-Object Name | Format-Table Name, Count
Write-Host "Unique diagnostics  $($own.Count) local, $($linked.Count) external (excluded)"
if ($own.Count) { exit 1 }
