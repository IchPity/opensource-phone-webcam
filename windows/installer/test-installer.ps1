<#
.SYNOPSIS
Tests the installer: a first installation, a failed and a successful update, a repair and the removal, first without
pages and then by clicking through them. On ARM it tests that the installer refuses.

.DESCRIPTION
Only for machines that exist for tests, because in the end the program is removed with all its data.

.PARAMETER Installer
The installer to test.

.PARAMETER OlderInstaller
The same installer, built with the version 0.0.1.

.PARAMETER Tool
PhoneWebcam.VirtualCamera.Tool.exe, which stands for another program that uses the camera.

.PARAMETER Results
Folder for the logs of Windows Installer, the pictures from the camera and those of the pages.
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

# The window of Windows Installer that is open right now, with our pages or its own questions
function Get-Page {
    $installers = (Get-Process msiexec -ErrorAction SilentlyContinue).Id
    [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition) |
        Where-Object { $_.Current.ProcessId -in $installers } | Select-Object -First 1
}

function Save-Screen([string]$File) {
    $size = [Windows.Forms.SystemInformation]::VirtualScreen.Size
    $picture = [Drawing.Bitmap]::new($size.Width, $size.Height)
    [Drawing.Graphics]::FromImage($picture).CopyFromScreen(0, 0, 0, 0, $size)
    $picture.Save("$Results\$File.png")
}

# Waits for a page of the installer with this text, saves a picture of it, and clicks a button there
function Use-Page([string]$Content, [string]$Button) {
    $script:parts = @()
    try {
        Wait-Until {
            $page = Get-Page
            if ($page) { $script:parts = @($page.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) }
            ($parts.Current.Name -like "*$Content*") -and ($parts | Where-Object { $_.Current.Name -eq $Button -and $_.Current.IsEnabled })
        } "there is a page with `"$Content`""
    }
    catch {
        Write-Host "The page says: $($parts.Current.Name -join ' | ')"
        throw
    }
    finally {
        $script:pages++
        Save-Screen "page-$pages"
    }
    $control = $parts | Where-Object { $_.Current.Name -eq $Button } | Select-Object -First 1
    $control.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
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
    $script:started += Start-Process $Tool $Arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput $Output
}

function Stop-Started {
    $script:started | Where-Object { -not $_.HasExited } | ForEach-Object { $_.Kill(); $_.WaitForExit() }
    $script:started = @()
}

function Start-App {
    $script:started += Start-Process $app -PassThru
    Wait-Until { Get-Process PhoneWebcam -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 } 'the program shows its window'
    Wait-Until { "$(& $Tool watch 1)" -like "*$name (Windows Virtual Camera)*" } 'other programs find its camera'
}

function Start-Everything {
    Start-App
    Start-Tool 'watch 600' "$Results\$step-watch.txt"
    Wait-Until { Test-Locked (Get-CameraDll) } 'the camera service uses the DLL'
}

function Confirm-CameraWorks {
    Start-App
    & $Tool watch 2 --picture "$Results\$step.bmp" | Out-Host
    Confirm-That ($LASTEXITCODE -eq 0 -and (Test-Path "$Results\$step.bmp")) 'another program gets all pictures from the camera'
    Stop-Started
}

# What an update must not touch: the identity by which phones know this PC, the paired phones, files that do not belong
# to the program, and the start with Windows. Everything else may change, for example the log.
function Get-UserData {
    "Identity: $((Get-FileHash "$data\identity.cer").Hash), key $(Get-ProgramKey)"
    (Get-Content "$data\settings.json" -Raw | ConvertFrom-Json).phones | ForEach-Object { "Paired phone: $($_.name), $($_.fingerprint)" }
    "Foreign file: $((Get-FileHash "$data\foreign.txt").Hash)"
    "Start with Windows: $((Get-ItemProperty $autostart).OpenSourcePhoneWebcam)"
}

function Get-ProgramKey {
    certutil -user -csp 'Microsoft Software Key Storage Provider' -key |
        Select-String 'OpenSourcePhoneWebcam-\w+' | ForEach-Object { $_.Matches.Value }
}

function Confirm-UserDataKept {
    $changes = Compare-Object $userData @(Get-UserData)
    $changes | ForEach-Object { Write-Host "  $($_.SideIndicator -eq '<=' ? 'before' : 'now   ')  $($_.InputObject)" }
    Confirm-That (-not $changes) 'the identity, the paired phones, foreign files and the start with Windows are unchanged'
    Confirm-That (-not (Select-String 'Cannot (read|save)' "$data\log.txt")) 'the program can read and save its settings'
}

if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') {
    Step 'Not for ARM'
    Invoke-Installer "/i `"$Installer`"" -ExitCode 1603
    Confirm-That (Select-String 'does not work on PCs with an ARM processor' "$Results\$step.log" -Quiet) 'it says why'
    Step 'Not for ARM, in German'
    Invoke-Installer "/i `"$Installer`" TRANSFORMS=:1031" -ExitCode 1603
    Confirm-That (Select-String 'noch nicht auf PCs mit ARM-Prozessor' "$Results\$step.log" -Quiet) 'it says why in German'
    Confirm-That (-not (Get-Entry) -and -not (Test-Path $folder) -and -not (Test-Path $class)) 'nothing was installed'
    exit
}

Step 'First installation'
Start-Service FrameServer
$service = (Get-CimInstance Win32_Service -Filter "Name='FrameServer'").ProcessId
Invoke-Installer "/i `"$OlderInstaller`""
Confirm-Installed 0.0.1
Confirm-That ((Get-CimInstance Win32_Service -Filter "Name='FrameServer'").ProcessId -eq $service) 'other cameras were not interrupted'

Step 'First start'
New-Item $data -ItemType Directory | Out-Null
Set-Content "$data\foreign.txt" 'Not from this program'
@{ phones = @(@{ fingerprint = '0123456789abcdef' * 4; name = 'Test phone' }) } | ConvertTo-Json -Depth 3 | Set-Content "$data\settings.json"
Confirm-CameraWorks
if (-not (Test-Path $autostart)) { New-Item $autostart | Out-Null }
Set-ItemProperty $autostart OpenSourcePhoneWebcam "`"$app`" --background"
$userData = @(Get-UserData)
$userData | ForEach-Object { Write-Host "  $_" }
Confirm-That ($userData.Count -eq 4) 'everything to compare is there'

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
Confirm-UserDataKept # The new version has started by now, so it accepts the identity of the older one
Invoke-Installer "/x $((Get-Entry).PSChildName)"
Stop-Started
Confirm-That (-not (Get-Entry)) 'no version is installed'
Confirm-That (-not (Test-Path $folder)) 'the folder of the program is gone'
Confirm-That (-not (Test-Path $class)) 'the camera is no longer registered'
Confirm-That (-not (Test-Path $shortcut)) 'the start menu entry is gone'
Confirm-That (-not (Test-Path $data)) 'the settings of the user are gone'
Confirm-That ('OpenSourcePhoneWebcam' -notin (Get-Item $autostart).Property) 'the program no longer starts with Windows'
Start-Service FrameServer
Confirm-That ((Get-Service FrameServer).Status -eq 'Running') 'the camera service still runs'

# From here on like a person in Austria, who clicks
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Set-Culture de-AT
$pages = 0

Step 'Installation page by page'
$setup = Start-Process msiexec "/i `"$OlderInstaller`"" -PassThru
Use-Page 'Dein Handy wird zur Webcam' 'Installieren'
Use-Page 'Jetzt brauchst du noch die App auf deinem Handy' 'Schließen'
Confirm-That ($setup.WaitForExit(30000) -and $setup.ExitCode -eq 0) 'the installer has ended'
Confirm-Installed 0.0.1
Wait-Until { Get-Process PhoneWebcam -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 } 'the program has started from the last page'

Step 'Update page by page while the program runs'
$setup = Start-Process msiexec "/i `"$Installer`"" -PassThru
Use-Page 'Deine Einstellungen und gekoppelten Handys bleiben erhalten' 'Aktualisieren'
Use-Page 'Diese Programme müssen geschlossen werden' 'OK'
Use-Page 'Alles hat geklappt' 'Schließen'
Confirm-That (-not ($parts.Current.Name -like '*App auf deinem Handy*')) 'it does not ask for the app on the phone again'
Confirm-That ($setup.WaitForExit(30000) -and $setup.ExitCode -eq 0) 'the installer has ended'
Confirm-Installed $version
Wait-Until { Get-Process PhoneWebcam -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 } 'the new version has started from the last page'

Step 'Removal as in the Windows settings while the program runs'
$setup = Start-Process msiexec "/x $((Get-Entry).PSChildName)" -PassThru
# Here Windows asks with its own windows, first in the language of the system
Use-Page 'Are you sure you want to uninstall this product?' 'Yes'
Use-Page 'Die folgenden Anwendungen sollten geschlossen werden' 'OK'
Confirm-That ($setup.WaitForExit(30000) -and $setup.ExitCode -eq 0) 'the installer has ended'
Confirm-That (-not (Get-Entry) -and -not (Test-Path $folder) -and -not (Test-Path $data)) 'the program and the settings of the user are gone'
