#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('sc','fi','rol')][string]$Game,
    [Parameter(Mandatory)][string]$Image,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_.-]+$')][string]$Serial,
    [string]$DiscKey,
    [string]$CommonKey,
    [switch]$Preview
)
$ErrorActionPreference = 'Stop'
if ($env:CI -or $env:GITHUB_ACTIONS -or $env:TF_BUILD -or $env:JENKINS_URL) {
    throw 'Game preparation is local only.'
}

$root = Split-Path -Parent $PSScriptRoot
$package = if ($Preview) { 'org.boomrecompiled.preview' } else { 'org.boomrecompiled.dev' }
$Game = $Game.ToLowerInvariant()
if ($Game -eq 'rol' -and ([IO.Path]::GetExtension($Image) -ne '.wux' -or !(Test-Path -LiteralPath $Image -PathType Leaf))) {
    throw 'Mobile Export requires a WUX and both keys.'
}
$target = "files/__work__/$Game"
$stage = "$target/incoming"

function Assert-AppClosed {
    $processes = & adb -s $Serial shell ps -A -o NAME
    if ($LASTEXITCODE) { throw 'Cannot query the selected device.' }
    if ($processes -contains $package -or $processes -contains "${package}:game") {
        throw 'Close Boom Recompiled and the game before importing.'
    }
    if ($Preview) {
        $path = & adb -s $Serial shell pm path $package
        if ($LASTEXITCODE -or !$path) { throw 'Install the preview APK and open it once before importing.' }
        return
    }
    & adb -s $Serial shell run-as $package id | Out-Null
    if ($LASTEXITCODE) { throw 'Install the local developer APK first.' }
}

function Send-PreviewImport {
    $token = [guid]::NewGuid().ToString('N')
    $provider = "content://$package.import"
    $info = [Diagnostics.ProcessStartInfo]::new('adb')
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $info.StandardInputEncoding = [Text.UTF8Encoding]::new($false)
    foreach ($arg in @('-s', $Serial, 'shell', '-T', 'content', 'write', '--uri', "$provider/$Game/$token")) {
        $info.ArgumentList.Add($arg)
    }

    # Frame each private input in the fixed ImportFiles order. No path is sent to the device.
    $process = [Diagnostics.Process]::Start($info)
    try {
        try {
            $output = $process.StandardInput.BaseStream
            foreach ($inputPath in $files.Values) {
                $stream = [IO.File]::OpenRead($inputPath)
                try {
                    $length = [BitConverter]::GetBytes([Net.IPAddress]::HostToNetworkOrder($stream.Length))
                    $digest = [Security.Cryptography.SHA256]::HashData($stream)
                    $stream.Position = 0
                    $output.Write($length, 0, $length.Length)
                    $output.Write($digest, 0, $digest.Length)
                    $stream.CopyTo($output)
                } finally { $stream.Dispose() }
            }
        } finally { $process.StandardInput.Close(); $process.WaitForExit() }
        if ($process.ExitCode) { throw 'USB import transfer failed.' }
    } finally { $process.Dispose() }

    # ADB can report success when the provider rejected the stream.
    foreach ($attempt in 1..15) {
        $result = & adb -s $Serial shell content call --uri $provider --method installed --arg "${Game}:$token"
        if (!$LASTEXITCODE -and $result -match 'installed=true') { return }
        Start-Sleep -Milliseconds 600
    }
    throw 'Import not confirmed. Check free space, close the app and try again.'
}

function Send-PrivateFile([string]$Path, [string]$Name) {
    $file = Get-Item -LiteralPath $Path
    if ($file.Length -le 0) { throw "Missing data for $Name." }
    $info = [Diagnostics.ProcessStartInfo]::new('adb')
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $command = "run-as $package sh -c 'cat > $stage/$Name'"
    foreach ($arg in @('-s', $Serial, 'exec-in', $command)) { $info.ArgumentList.Add($arg) }
    $stream = $file.OpenRead()
    try {
        $process = [Diagnostics.Process]::Start($info)
        try {
            try { $stream.CopyTo($process.StandardInput.BaseStream) }
            finally { $process.StandardInput.Close(); $process.WaitForExit() }
            if ($process.ExitCode) { throw "Transfer failed for $Name." }
        } finally { $process.Dispose() }
        $stream.Position = 0
        $expected = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
    } finally { $stream.Dispose() }
    $actual = & adb -s $Serial shell run-as $package sha256sum "$stage/$Name"
    if ($LASTEXITCODE -or ($actual -split '\s+')[0] -ne $expected) { throw "Verification failed for $Name." }
}

Assert-AppClosed
$source = (Get-Item -LiteralPath $Image).FullName
$dir = Join-Path $root "__work__/$Game"
$files = [ordered]@{}
if ($Game -eq 'rol') {
    if (!$DiscKey) { $DiscKey = [IO.Path]::ChangeExtension($source, '.disckey') }
    if (!$CommonKey) { $CommonKey = Join-Path (Split-Path $source) 'wiiu-common.key' }
    $files['image.wux'] = $source
    $files['image.disckey'] = $DiscKey
    $files['wiiu-common.key'] = $CommonKey
    $files['code/WiiULauncher.rpx'] = Join-Path $dir 'code/WiiULauncher.rpx'
} else {
    $files['image.cci'] = $source
    $files['code.bin'] = Join-Path $dir 'code.bin'
    $files['exheader.bin'] = Join-Path $dir 'exheader.bin'
}
& "$root/scripts/build-game.ps1" -Game $Game -Image $source -DiscKey $DiscKey -CommonKey $CommonKey
$profile = (Get-Content -Raw "$root/config/games.json" | ConvertFrom-Json).$Game
$assembly = "gen/bin/Release/net11.0/$($profile.assembly).dll"
$files[$assembly] = Join-Path $dir $assembly
Assert-AppClosed
if ($Preview) {
    Send-PreviewImport
    Write-Host "Imported $($profile.assembly). Select its panel in Boom Recompiled."
    return
}
$folders = @("$target/gen/bin/Release/net11.0", "$stage/gen/bin/Release/net11.0")
if ($Game -eq 'rol') { $folders += @("$target/code", "$stage/code") }
& adb -s $Serial shell run-as $package mkdir -p @folders
if ($LASTEXITCODE) { throw 'Cannot prepare private storage.' }
foreach ($file in $files.GetEnumerator()) { Send-PrivateFile $file.Value $file.Key }

# Only replace the fixed game inputs after every upload verifies. Never touch play/ or run/.
Assert-AppClosed
foreach ($name in $files.Keys) {
    & adb -s $Serial shell run-as $package mv "$stage/$name" "$target/$name"
    if ($LASTEXITCODE) { throw "Cannot install $name. Repeat the import before playing." }
}
# Switch a developer install back to the verified ADB inputs after a picker import.
& adb -s $Serial shell run-as $package rm -f "files/__work__/imports/$Game/active"
if ($LASTEXITCODE) { throw 'Cannot activate the developer import.' }
Write-Host "Imported $($profile.assembly). Select its panel in Boom Recompiled."
