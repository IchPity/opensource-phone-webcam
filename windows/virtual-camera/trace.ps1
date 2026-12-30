#Requires -RunAsAdministrator
<#
.SYNOPSIS
Shows what the virtual camera does inside the camera service of Windows.

.DESCRIPTION
"trace.ps1 start" begins to record. Then use the camera in any program. "trace.ps1 stop" ends the recording and prints it.
#>
param(
    [Parameter(Mandatory)][ValidateSet('start', 'stop')][string]$Action
)

$ErrorActionPreference = 'Stop'
$session = 'OpenSourcePhoneWebcam'
$provider = '{d53ccc38-6af3-5047-2683-d1b19f4eb779}'
$file = "$env:TEMP\$session"

function Invoke-Tool([string]$Name, [string[]]$Arguments) {
    $output = & $Name $Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Name failed: $output" }
}

if ($Action -eq 'start') {
    Invoke-Tool logman start, $session, -p, $provider, -o, "$file.etl", -ets
    return
}

Invoke-Tool logman stop, $session, -ets
Invoke-Tool tracerpt "$file.etl", -o, "$file.xml", -of, XML, -y
$events = ([xml](Get-Content "$file.xml" -Raw)).Events.Event | Where-Object { $_.System.Provider.Guid -eq $provider }
foreach ($event in $events) {
    $time = ([datetime]$event.System.TimeCreated.SystemTime).ToString('HH:mm:ss.fff')
    $values = $event.EventData.Data | Where-Object Name | ForEach-Object { "$($_.Name)=$($_.InnerText.Trim())" }
    "$time  $($event.RenderingInfo.Task)  $($values -join ', ')"
}
Remove-Item "$file.etl", "$file.xml"
