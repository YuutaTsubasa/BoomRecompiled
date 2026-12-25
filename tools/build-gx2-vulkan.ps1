param([string]$OutputDirectory, [switch]$Test)
& "$PSScriptRoot/build-vulkan.ps1" -Backend gx2 @PSBoundParameters
