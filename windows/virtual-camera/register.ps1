# Installs or removes the virtual camera for local testing.
#   register.ps1               copy the build output to Program Files and register it
#   register.ps1 -Unregister   unregister and delete the copy
# Asks for administrator rights, because Windows only loads cameras registered machine-wide.
param([switch]$Unregister)

$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Unregister) { $arguments += ' -Unregister' }
    $process = Start-Process powershell.exe -Verb RunAs -ArgumentList $arguments -Wait -PassThru
    if ($process.ExitCode -eq 0) { Write-Host 'Done.' } else { Write-Host "Failed with exit code $($process.ExitCode)." }
    exit $process.ExitCode
}

try {
    $source = Join-Path $PSScriptRoot 'x64\Release'
    $target = Join-Path $env:ProgramFiles 'OpenSourcePhoneWebcam'
    $dll = Join-Path $target 'VCamSampleSource.dll'

    # The camera services keep the DLL loaded; stop them so it can be replaced or deleted.
    Stop-Service FrameServer, FrameServerMonitor -Force -ErrorAction SilentlyContinue

    if ($Unregister) {
        if (Test-Path $dll) {
            $result = Start-Process regsvr32.exe -ArgumentList "/u /s `"$dll`"" -Wait -PassThru
            if ($result.ExitCode -ne 0) { throw "regsvr32 failed with exit code $($result.ExitCode)" }
            Remove-Item $target -Recurse -Force
        }
    }
    else {
        New-Item -ItemType Directory -Force $target | Out-Null
        Copy-Item (Join-Path $source 'VCamSampleSource.dll'), (Join-Path $source 'VCamSample.exe') $target -Force
        $result = Start-Process regsvr32.exe -ArgumentList "/s `"$dll`"" -Wait -PassThru
        if ($result.ExitCode -ne 0) { throw "regsvr32 failed with exit code $($result.ExitCode)" }
    }
}
catch {
    Write-Host $_
    Start-Sleep -Seconds 10
    exit 1
}
