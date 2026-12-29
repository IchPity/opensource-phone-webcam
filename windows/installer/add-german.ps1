<#
.SYNOPSIS
Puts the German texts into the English installer, so that one file shows both languages.

.DESCRIPTION
An installer can contain changes to itself, each under the number of a language. Windows applies the one that fits the
language of the user. Here this is the difference between the English and the German installer.
#>
param(
    [Parameter(Mandatory)][string]$English,
    [Parameter(Mandatory)][string]$German,
    [Parameter(Mandatory)][string]$Library
)

$ErrorActionPreference = 'Stop'
Add-Type -Path $Library
$germanLanguages = 1031, 3079, 2055, 4103, 5127 # Germany, Austria, Switzerland, Luxembourg, Liechtenstein
$English, $German = Convert-Path $English, $German
$transform = "$German.mst"
$source = $target = $null
try {
    $target = New-Object WixToolset.Dtf.WindowsInstaller.Database $English, ([WixToolset.Dtf.WindowsInstaller.DatabaseOpenMode]::Transact)
    $source = New-Object WixToolset.Dtf.WindowsInstaller.Database $German, ([WixToolset.Dtf.WindowsInstaller.DatabaseOpenMode]::ReadOnly)
    if ($source.ExecutePropertyQuery('ProductCode') -ne $target.ExecutePropertyQuery('ProductCode')) {
        throw 'The two installers do not belong together.'
    }
    if (-not $source.GenerateTransform($target, $transform)) { throw 'The two installers have the same texts.' }
    $source.CreateTransformSummaryInfo($target, $transform, 'None', 'None')

    foreach ($language in $germanLanguages) {
        $record = New-Object WixToolset.Dtf.WindowsInstaller.Record 1
        $record.SetStream(1, $transform)
        $target.Execute("INSERT INTO ``_Storages`` (``Name``, ``Data``) VALUES ('$language', ?)", $record)
        $record.Close()
    }
    $target.SummaryInfo.Template = "x64;1033,$($germanLanguages -join ',')"
    $target.Commit()
}
finally {
    if ($source) { $source.Close() }
    if ($target) { $target.Close() }
}
