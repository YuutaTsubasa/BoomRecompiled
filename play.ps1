# Play the recompiled Rise of Lyric in a window.
# Needs the game files in __ROMs__ (disc image, disc key, Wii U common key) and a built __work__\rol\gen.
# Keyboard: Z/Space = A, X/Backspace = B, C = X, V = Y, Q/E = L/R, 1/3 = ZL/ZR, Enter = +, Tab = -,
# arrows = D-pad, WASD = left stick, F2 = show/hide the GamePad screen. A game controller also works.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$roms = Join-Path $root '__ROMs__'
$exe = Join-Path $root '__work__\rol\gen\bin\Release\net11.0\RiseOfLyric.exe'
if (-not (Test-Path $exe)) { throw "Not built yet: $exe" }
$wux = Get-ChildItem $roms -Filter '*.wux' | Select-Object -First 1
$discKey = Get-ChildItem $roms -Filter '*.disckey' | Select-Object -First 1
$commonKey = Join-Path $roms 'wiiu-common.key'
$runDir = Join-Path $root '__work__\rol\run'
New-Item -ItemType Directory -Force $runDir | Out-Null
Push-Location $runDir
try {
    & $exe --rpx ..\code\WiiULauncher.rpx --wux $wux.FullName --disc-key $discKey.FullName --common-key $commonKey --log play.log
}
finally {
    Pop-Location
}
