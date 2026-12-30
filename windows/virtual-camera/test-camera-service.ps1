#Requires -RunAsAdministrator
<#
.SYNOPSIS
Tests the virtual camera inside the camera service of Windows.

.DESCRIPTION
Registers the DLL on this PC, runs the tests that need this, and removes the DLL again.

.PARAMETER Folder
The folder with the built files. By default the release build for this PC.
#>
param(
    [string]$Folder = "$PSScriptRoot\$(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'ARM64' } else { 'x64' })\Release"
)

$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\register.ps1" -Dll "$Folder\PhoneWebcam.VirtualCamera.dll"
try {
    & "$PSScriptRoot\trace.ps1" start
    & "$Folder\PhoneWebcam.VirtualCamera.Tests.exe" service
    $result = $LASTEXITCODE
    $trace = & "$PSScriptRoot\trace.ps1" stop
}
finally {
    & "$PSScriptRoot\register.ps1" -Unregister
}

if ($result -ne 0) {
    'What the camera did:'
    $trace
    'What the camera service wrote into its log:'
    Get-WinEvent 'Microsoft-Windows-MF-FrameServer/Camera_FrameServer' -MaxEvents 50 -ErrorAction SilentlyContinue |
        Sort-Object TimeCreated | ForEach-Object { "$($_.TimeCreated.ToString('HH:mm:ss.fff'))  $($_.Message)" }
}
exit $result
