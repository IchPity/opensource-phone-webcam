# Lets desktop apps use the camera on a machine that exists for tests. Windows Server forbids it by default.
if (-not $env:CI) { throw 'This is only for CI. On a PC, its user decides: Settings > Privacy & security > Camera.' }

foreach ($key in 'webcam', 'webcam\NonPackaged') {
    $path = "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\$key"
    if (-not (Test-Path $path)) { New-Item $path -Force | Out-Null }
    Write-Host "$key was '$((Get-Item $path).GetValue('Value'))' and is now 'Allow'."
    Set-ItemProperty $path Value Allow
}
