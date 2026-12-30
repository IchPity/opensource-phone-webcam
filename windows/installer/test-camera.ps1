<#
.SYNOPSIS
Tests everything together: a simulated phone, the installed program, the camera service of Windows, and ffmpeg, which
stands for any other program that uses the camera.

.DESCRIPTION
The simulated phone paints a number into every picture. ffmpeg has to find these numbers in the pictures of the camera.
Only for machines that exist for tests, because it installs the program and replaces its settings.

.PARAMETER Installer
The installer to test.

.PARAMETER Simulator
PhoneWebcam.Simulator.exe

.PARAMETER Results
Folder for a picture from the camera and the log of the program.
#>
#Requires -Version 7 -RunAsAdministrator
param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$Simulator,
    [string]$Results = 'camera-test'
)

$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'This test replaces the settings of the program, so it only runs in CI.' }

$camera = 'OpenSource Phone Webcam (Windows Virtual Camera)'
$app = "$env:ProgramFiles\OpenSource Phone Webcam\PhoneWebcam.exe"
$data = "$env:LOCALAPPDATA\OpenSourcePhoneWebcam"
$phoneData = "$env:RUNNER_TEMP\phone"
$fps = 30
$Installer, $Simulator = Convert-Path $Installer, $Simulator
$Results = (New-Item $Results -ItemType Directory -Force).FullName

function Step([string]$Text) { Write-Host "`n$Text" -ForegroundColor Cyan }

function Confirm-That([bool]$Condition, [string]$Text) {
    if (-not $Condition) { throw "Not true: $Text" }
    Write-Host "  ok  $Text"
}

function Wait-Until([scriptblock]$Condition, [string]$Text, [int]$Seconds = 30) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not (& $Condition)) {
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw "Not within $Seconds seconds: $Text" }
        Start-Sleep -Milliseconds 100
    }
    Write-Host "  ok  $Text, after $($clock.Elapsed.TotalSeconds.ToString('0.0')) s"
}

function Start-Phone {
    $start = [Diagnostics.ProcessStartInfo]::new($Simulator, "--data `"$phoneData`"")
    $start.RedirectStandardInput = $start.RedirectStandardOutput = $true
    $script:phone = [Diagnostics.Process]::Start($start)
}

# Gives the simulated phone a command and returns its answer, which describes the state of the phone
function Tell-Phone([string]$Word) {
    $phone.StandardInput.WriteLine($Word)
    do {
        $line = $phone.StandardOutput.ReadLine()
        if ($null -eq $line) { throw 'The simulated phone has ended.' }
    } until ($line -match " ${Word}: ")
    $line
}

# How often the program has lost the connection to the phone, according to its log
function Get-Breaks { @(Select-String 'The connection broke' "$data\log.txt").Count }

function Start-Camera([string]$Size, [int]$Seconds) {
    # Every square of the painted number becomes one pixel
    $square = [int][Math]::Floor([int]$Size.Split('x')[1] / 45) -band -bnot 1
    $arguments = "-hide_banner -loglevel warning -y -f dshow -rtbufsize 1G -video_size $Size -framerate $fps -i `"video=$camera`" -t $Seconds " +
        "-fps_mode passthrough -vf crop=$(24 * $square):${square}:${square}:ih-$(2 * $square),scale=24:1:flags=area -pix_fmt gray -f rawvideo numbers.raw " +
        "-ss $($Seconds - 1) -frames:v 1 -update 1 `"$Results\$Size.png`""
    Start-Process ffmpeg $arguments -NoNewWindow -PassThru
}

# Returns the numbers of all pictures that ffmpeg got, -1 for a picture without a number
function Get-Numbers($Process) {
    $Process.WaitForExit()
    Confirm-That ($Process.ExitCode -eq 0) 'ffmpeg could use the camera'
    $pixels = [IO.File]::ReadAllBytes("$PWD\numbers.raw")
    for ($start = 0; $start -lt $pixels.Length; $start += 24) {
        $bits = 0
        foreach ($pixel in $pixels[$start..($start + 23)]) { $bits = $bits * 2 + ($pixel -gt 125 ? 1 : 0) }
        $number = ($bits -shr 4) -band 0xFFFF
        $check = ($number -shr 12) -bxor ($number -shr 8 -band 15) -bxor ($number -shr 4 -band 15) -bxor ($number -band 15)
        (($bits -shr 20) -eq 0b1010 -and $check -eq ($bits -band 15)) ? $number : -1
    }
}

function Confirm-Pictures([int[]]$Numbers, [int]$Seconds) {
    $first = [Array]::FindIndex($Numbers, [Predicate[int]] { $args[0] -ge 0 })
    Write-Host "      $($Numbers.Count) pictures in $Seconds s, the phone from picture $first on: $($Numbers | Where-Object { $_ -ge 0 } | Select-Object -First 1) to $($Numbers[-1])"
    Confirm-That ($Numbers.Count -ge 0.95 * $fps * $Seconds) "the camera keeps $fps pictures per second"
    Confirm-That ($first -ge 0 -and $first -le 3 * $fps) 'the phone is in the picture within 3 seconds'
    $fromPhone = $Numbers[$first..($Numbers.Count - 1)]
    Confirm-That (-1 -notin $fromPhone) 'it stays there'
    $different = @($fromPhone | Select-Object -Unique).Count
    Confirm-That ($different -ge 0.9 * $fromPhone.Count) "at least 90 % are new pictures: $different of $($fromPhone.Count)"
    Confirm-That (-not (Compare-Object $fromPhone ($fromPhone | Sort-Object) -SyncWindow 0)) 'they are in the right order'
}

Step 'Install the program and pair it with the phone'
$setup = Start-Process msiexec "/i `"$Installer`" /qn /norestart" -PassThru
$setup.WaitForExit()
Confirm-That ($setup.ExitCode -eq 0) 'the program is installed'
Start-Phone
$program = Start-Process $app '--background' -PassThru
Wait-Until { (Test-Path "$data\identity.cer") -and (Test-Path "$phoneData\identity.cer") } 'both have created their identity'
Stop-Process $program
$program.WaitForExit()
$phone.StandardInput.WriteLine('quit')
$phone.WaitForExit()
# What pairing stores on both sides
(Get-FileHash "$data\identity.cer").Hash.ToLower() | Set-Content "$phoneData\paired-pcs.txt"
$paired = @{ fingerprint = (Get-FileHash "$phoneData\identity.cer").Hash.ToLower(); name = 'Test phone'; address = '127.0.0.1' }
@{ phones = @($paired) } | ConvertTo-Json -Depth 3 | Set-Content "$data\settings.json"

try {
    Step 'Start both'
    Start-Phone
    $program = Start-Process $app '--background' -PassThru
    Wait-Until { (Tell-Phone info) -match 'connected to' } 'the program connects by itself'
    Wait-Until { "$(ffmpeg -hide_banner -list_devices true -f dshow -i dummy 2>&1)" -like "*$camera*" } 'other programs find the camera'
    Confirm-That ((Tell-Phone info) -match 'camera closed') 'the phone does not film while no program uses the camera'

    foreach ($size in '1280x720', '1920x1080') {
        Step "Use the camera in $size"
        Confirm-Pictures (Get-Numbers (Start-Camera $size 10)) 10
        Wait-Until { (Tell-Phone info) -match 'camera closed' } 'the phone stops filming'
    }

    Step 'Lose the connection while a program uses the camera'
    $watching = Start-Camera '1280x720' 30
    Wait-Until { (Tell-Phone info) -match 'streaming' } 'the phone films'
    $breaks = Get-Breaks
    Tell-Phone drop | Out-Null
    Wait-Until { (Get-Breaks) -eq $breaks + 1 } 'the program notices that the connection broke'
    Wait-Until { (Tell-Phone info) -match 'streaming.*connected to' } 'the phone films again'
    Tell-Phone vanish | Out-Null
    # Only a program that had connected again can lose the connection a second time
    Wait-Until { (Get-Breaks) -eq $breaks + 2 } 'the program notices that the phone is gone'
    Start-Sleep 3 # For so long the cable is pulled
    Confirm-That ((Tell-Phone info) -match 'no PC') 'nobody reaches the phone'
    Tell-Phone on | Out-Null
    Wait-Until { (Tell-Phone info) -match 'streaming.*connected to' } 'the phone films again'
    Confirm-That (-not $watching.HasExited) 'the other program still uses the camera'
    $numbers = Get-Numbers $watching
    Confirm-That ($numbers.Count -ge 0.95 * $fps * 30) "the camera keeps $fps pictures per second all the time"
    Confirm-That (-1 -notin $numbers[(-2 * $fps)..-1]) 'in the end the phone is in the picture again'

    Step 'End the program'
    Confirm-That (-not $program.HasExited) 'the program has run all the time'
    Stop-Process $program
    Wait-Until { "$(ffmpeg -hide_banner -list_devices true -f dshow -i dummy 2>&1)" -notlike "*$camera*" } 'the camera is gone'
}
finally {
    Copy-Item "$data\log.txt" $Results -ErrorAction SilentlyContinue
    Stop-Process $program, $phone -ErrorAction SilentlyContinue
}
