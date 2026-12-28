param(
    [string]$Project = 'Boom.*',
    [switch]$Summary
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$targets = @("$root/BoomRecompiled.slnx")
if ($Project -ne 'Boom.*') {
    $targets = @(Get-ChildItem -Path "$root/src","$root/tests" -Directory |
        Where-Object Name -like $Project |
        ForEach-Object { Get-ChildItem -LiteralPath $_.FullName -Filter '*.csproj' -File } |
        Select-Object -ExpandProperty FullName)
    if (!$targets.Count) { throw "No matching projects for $Project" }
}

$diagnostics = @{}
$failed = $false
foreach ($target in $targets) {
    $lines = dotnet build $target -c Release --no-incremental -m:1 -v:q -clp:NoSummary -p:GenerateFullPaths=true
    $code = $LASTEXITCODE
    foreach ($line in $lines) {
        if ($line -match '^(.+\.cs\(\d+,\d+\)): error (YTS\d+):') {
            $key = "$($Matches[1]) $($Matches[2])"
            if (!$Summary -and !$diagnostics.ContainsKey($key)) { Write-Host $line }
            $diagnostics[$key] = $Matches[2]
        } else {
            Write-Host $line
        }
    }
    if ($code) { $failed = $true }
}
$diagnostics.Values | Group-Object | Sort-Object Name | Format-Table Name, Count
if ($failed -or $diagnostics.Count) {
    throw "Build failed. Found $($diagnostics.Count) unique YTS diagnostics before the build stopped."
}
Write-Host 'Build passed. Unique YTS diagnostics  0'
