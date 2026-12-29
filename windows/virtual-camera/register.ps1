#Requires -RunAsAdministrator
<#
.SYNOPSIS
Registers the virtual camera of this folder on this PC for testing, or removes it again.

.DESCRIPTION
Windows loads the DLL into its camera services. They only find it if it is registered for the whole machine, and can
only read it from a folder that is open to every account. So this script copies the DLL to Program Files.

.PARAMETER Dll
The DLL to register. By default the release build for this PC.

.PARAMETER Unregister
Remove the registration and the copy.
#>
param(
    [string]$Dll = "$PSScriptRoot\$(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'ARM64' } else { 'x64' })\Release\PhoneWebcam.VirtualCamera.dll",
    [switch]$Unregister
)

$ErrorActionPreference = 'Stop'
$class = 'HKLM:\Software\Classes\CLSID\{124d9465-cbc4-4f96-b4b9-20078afe19f4}'
$folder = "$env:ProgramFiles\OpenSource Phone Webcam Test"
$target = "$folder\PhoneWebcam.VirtualCamera.dll"

$registered = if (Test-Path "$class\InprocServer32") { (Get-Item "$class\InprocServer32").GetValue('') }
if ($registered -and $registered -ne $target) {
    throw "The camera is already registered from $registered. Uninstall OpenSource Phone Webcam first."
}
if (-not $Unregister -and -not (Test-Path $Dll)) {
    throw "$Dll does not exist. Build the solution first, see README.md."
}

# The camera services keep the DLL open until their processes have ended
Stop-Service FrameServer, FrameServerMonitor -Force
$deadline = (Get-Date).AddSeconds(20)
while (Test-Path $target) {
    try {
        Remove-Item $target
    }
    catch {
        if ((Get-Date) -gt $deadline) { throw }
        Start-Sleep -Milliseconds 200
    }
}

if ($Unregister) {
    if (Test-Path $class) { Remove-Item $class -Recurse }
    if (Test-Path $folder) { Remove-Item $folder -Recurse }
    Write-Host 'Removed the virtual camera.'
}
else {
    New-Item $folder -ItemType Directory -Force | Out-Null
    Copy-Item $Dll $target
    New-Item "$class\InprocServer32" -Value $target -Force | Out-Null
    New-ItemProperty "$class\InprocServer32" -Name ThreadingModel -Value Both -Force | Out-Null
    Write-Host "Registered $target."
}
