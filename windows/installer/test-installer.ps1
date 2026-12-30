<#
.SYNOPSIS
Tests the installer: a first installation, a failed and a successful update, a repair, and the removal.

.DESCRIPTION
Only for machines that exist for tests, because in the end the program is removed with all its data.

.PARAMETER Installer
The installer to test.

.PARAMETER OlderInstaller
The same installer, built with the version 0.0.1.

.PARAMETER Tool
PhoneWebcam.VirtualCamera.Tool.exe, which creates the camera and reads its pictures.

.PARAMETER Results
Folder for the logs of Windows Installer and the pictures from the camera.
#>
#Requires -Version 7 -RunAsAdministrator
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$OlderInstaller,
    [Parameter(Mandatory)][string]$Tool,
    [string]$Results = 'installer-test'
)

$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'This test removes the program with all its data, so it only runs in CI.' }

$name = 'OpenSource Phone Webcam'
$folder = "$env:ProgramFiles\$name"
$app = "$folder\PhoneWebcam.exe"
$class = 'HKLM:\Software\Classes\CLSID\{124d9465-cbc4-4f96-b4b9-20078afe19f4}'
$shortcut = "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\$name.lnk"
$data = "$env:LOCALAPPDATA\OpenSourcePhoneWebcam"
$autostart = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$version = [version](Split-Path $Installer -LeafBase).Split('-')[-1]
$Installer, $OlderInstaller, $Tool = Convert-Path $Installer, $OlderInstaller, $Tool
$Results = (New-Item $Results -ItemType Directory -Force).FullName
$started = @()

function Step([string]$Text) {
    Write-Host "`n$Text" -ForegroundColor Cyan
    $script:step = $Text -replace '\W+', '-'
}

function Confirm-That([bool]$Condition, [string]$Text) {
    if (-not $Condition) { throw "Not true: $Text" }
    Write-Host "  ok  $Text"
}

function Wait-Until([scriptblock]$Condition, [string]$Text, [int]$Seconds = 60) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while (-not (& $Condition)) {
        if ((Get-Date) -gt $deadline) { throw "Not within $Seconds seconds: $Text" }
        Start-Sleep -Milliseconds 100
    }
    Write-Host "  ok  $Text"
}

function Invoke-Installer([string]$Arguments, [int]$ExitCode = 0) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process msiexec "$Arguments /qn /norestart /l*v `"$Results\$step.log`"" -PassThru
    if (-not $process.WaitForExit(300000)) { throw 'The installer hangs.' }
    Confirm-That ($process.ExitCode -eq $ExitCode) "msiexec ended with $($process.ExitCode) after $([int]$clock.Elapsed.TotalSeconds) s, expected was $ExitCode"
}

function Get-Entry {
    Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq $name }
}

function Get-CameraDll { (Get-Item "$class\InprocServer32").GetValue('') }

function Test-Locked([string]$File) {
    try {
        [IO.File]::Open($File, 'Open', 'ReadWrite', 'None').Dispose()
        $false
    }
    catch [IO.IOException], [UnauthorizedAccessException] { $true }
}

function Confirm-Installed([version]$Expected) {
    $entries = @(Get-Entry)
    Confirm-That ($entries.Count -eq 1 -and $entries[0].DisplayVersion -eq $Expected) "the only installed version is $Expected"
    Confirm-That ((Get-Item $app).VersionInfo.FileVersion.StartsWith("$Expected")) "the program has the version $Expected"
    Confirm-That ((New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath -eq $app) 'the start menu leads to it'
    Confirm-That ((Get-CameraDll).StartsWith("$folder\") -and (Test-Path (Get-CameraDll))) "the camera is registered as $(Get-CameraDll)"
}

# In a console of its own, because the installer closes such a program by sending Ctrl+C to its whole console
function Start-Tool([string]$Arguments, [string]$Output) {
    $process = Start-Process $Tool $Arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput $Output
    $script:started += $process
    $process
}

function Start-Camera {
    $create = Start-Tool 'create 600' "$Results\$step-create.txt"
    Wait-Until { $create.HasExited -or (Select-String 'The camera exists' "$Results\$step-create.txt") } 'the camera was created'
    Confirm-That (-not $create.HasExited) 'the camera stays'
}

function Stop-Started {
    $script:started | Where-Object { -not $_.HasExited } | ForEach-Object { $_.Kill(); $_.WaitForExit() }
    $script:started = @()
}

function Confirm-CameraWorks {
    Start-Camera
    & $Tool watch 2 --picture "$Results\$step.bmp" | Out-Host
    Confirm-That ($LASTEXITCODE -eq 0 -and (Test-Path "$Results\$step.bmp")) 'another program gets all pictures from the camera'
    Stop-Started
}

function Start-Everything {
    $script:started += Start-Process $app -PassThru
    Start-Camera
    Start-Tool 'watch 600' "$Results\$step-watch.txt" | Out-Null
    Wait-Until { Test-Locked (Get-CameraDll) } 'the camera service uses the DLL'
    Wait-Until { Get-Process PhoneWebcam -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 } 'the program shows its window'
}

function Get-UserData {
    Get-ChildItem $data -Recurse -File | ForEach-Object { "$($_.FullName) $((Get-FileHash $_).Hash)" }
    (Get-ItemProperty $autostart).OpenSourcePhoneWebcam
}

function Confirm-UserDataKept {
    Confirm-That ((Get-UserData) -join "`n" -eq $userData) 'the settings of the user are unchanged'
}

Step 'First installation'
Start-Service FrameServer
$service = (Get-CimInstance Win32_Service -Filter "Name='FrameServer'").ProcessId
Invoke-Installer "/i `"$OlderInstaller`""
Confirm-Installed 0.0.1
Confirm-That ((Get-CimInstance Win32_Service -Filter "Name='FrameServer'").ProcessId -eq $service) 'other cameras were not interrupted'
Confirm-CameraWorks

New-Item $data -ItemType Directory -Force | Out-Null
Set-Content "$data\test.json" '{ "kept": true }'
if (-not (Test-Path $autostart)) { New-Item $autostart | Out-Null }
Set-ItemProperty $autostart OpenSourcePhoneWebcam "`"$app`" --background"
$userData = (Get-UserData) -join "`n"

Step 'Failed update'
$key = "$class\InprocServer32"
$rule = [Security.AccessControl.RegistryAccessRule]::new('SYSTEM', 'SetValue, Delete', 'Deny')
$access = Get-Acl $key
$access.AddAccessRule($rule)
Set-Acl $key $access
Invoke-Installer "/i `"$Installer`"" -ExitCode 1603
$access.RemoveAccessRuleSpecific($rule)
Set-Acl $key $access
Confirm-Installed 0.0.1
Confirm-UserDataKept
Confirm-CameraWorks

Step 'Update while everything is in use'
Start-Everything
Invoke-Installer "/i `"$Installer`""
Stop-Started
Confirm-Installed $version
Confirm-UserDataKept
Confirm-CameraWorks

Step 'Older version'
Invoke-Installer "/i `"$OlderInstaller`"" -ExitCode 1603
Confirm-Installed $version

Step 'Repair'
Remove-Item $app, $shortcut
Remove-Item $class -Recurse
Invoke-Installer "/f $((Get-Entry).PSChildName)"
Confirm-Installed $version
Confirm-UserDataKept
Confirm-CameraWorks

Step 'Removal while everything is in use'
Start-Everything
Invoke-Installer "/x $((Get-Entry).PSChildName)"
Stop-Started
Confirm-That (-not (Get-Entry)) 'no version is installed'
Confirm-That (-not (Test-Path $folder)) 'the folder of the program is gone'
Confirm-That (-not (Test-Path $class)) 'the camera is no longer registered'
Confirm-That (-not (Test-Path $shortcut)) 'the start menu entry is gone'
Start-Service FrameServer
Confirm-That ((Get-Service FrameServer).Status -eq 'Running') 'the camera service still runs'
