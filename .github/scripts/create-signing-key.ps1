<#
.SYNOPSIS
Creates the key that signs the Android app and stores it in the settings of the repository on GitHub. Needed only once.

.DESCRIPTION
Android installs an update only if it is signed with the same key as the installed app. So the key must never get lost:
Keep a copy of the folder that this script creates in a safe place outside of this PC. And nobody else may get it,
because with it they could make an app that looks like an update of this one.

Needs the GitHub CLI, signed in as the owner of the repository, and Android Studio or a JDK.

.PARAMETER Folder
Where the key and its password are stored on this PC.
#>
param([string]$Folder = "$([Environment]::GetFolderPath('MyDocuments'))\OpenSource Phone Webcam signing key")

$ErrorActionPreference = 'Stop'
$keytool = @(
    "$env:JAVA_HOME\bin\keytool.exe"
    "$env:ProgramFiles\Android\Android Studio\jbr\bin\keytool.exe"
    (Get-Command keytool -ErrorAction SilentlyContinue).Source
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $keytool) { throw 'Install Android Studio first.' }

Push-Location "$PSScriptRoot\..\.."
try {
    $secrets = gh secret list --json name --jq '.[].name'
    if ($LASTEXITCODE -ne 0) { throw 'Install the GitHub CLI from https://cli.github.com and sign in with: gh auth login' }
    if ($secrets -contains 'ANDROID_KEYSTORE') { throw 'The repository already has a key. A new one would make updates impossible for everybody who has the app.' }
    if (Test-Path $Folder) { throw "$Folder already exists. If it contains the key, do not replace it." }

    $random = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($random)
    $env:KEY_PASSWORD = [BitConverter]::ToString($random) -replace '-'
    New-Item $Folder -ItemType Directory | Out-Null
    & $keytool -genkeypair -keystore "$Folder\signing-key.p12" -storetype PKCS12 -storepass:env KEY_PASSWORD -alias phone-webcam `
        -keyalg RSA -keysize 4096 -validity 36500 -dname 'CN=OpenSource Phone Webcam'
    if ($LASTEXITCODE -ne 0) { throw 'keytool could not create the key.' }
    Set-Content "$Folder\password.txt" $env:KEY_PASSWORD

    [Convert]::ToBase64String([IO.File]::ReadAllBytes("$Folder\signing-key.p12")) | gh secret set ANDROID_KEYSTORE
    if ($LASTEXITCODE -ne 0) { throw 'GitHub did not accept the key.' }
    $env:KEY_PASSWORD | gh secret set ANDROID_KEYSTORE_PASSWORD
    if ($LASTEXITCODE -ne 0) { throw 'GitHub did not accept the password.' }
}
finally {
    $env:KEY_PASSWORD = $null
    Pop-Location
}
Write-Host "Done. Now copy this folder to a safe place outside of this PC: $Folder"
