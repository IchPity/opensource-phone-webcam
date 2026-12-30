<#
.SYNOPSIS
Saves pictures of all pages of the installer in both languages, to check them after a change. Installs nothing.

.PARAMETER Folder
Where the pictures go.
#>
param([string]$Folder = "$PSScriptRoot\obj\pages")

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;

public static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("msi", CharSet = CharSet.Unicode)] public static extern int MsiOpenDatabase(string file, IntPtr mode, out int database);
    [DllImport("msi")] public static extern int MsiEnableUIPreview(int database, out int preview);
    [DllImport("msi", CharSet = CharSet.Unicode)] public static extern int MsiPreviewDialog(int preview, string dialog);
    [DllImport("msi")] public static extern int MsiCloseHandle(int handle);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string type, string title);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr window, out Rect place);
    [DllImport("user32")] public static extern bool RedrawWindow(IntPtr window, IntPtr place, IntPtr region, int flags);
    [DllImport("user32")] public static extern bool PrintWindow(IntPtr window, IntPtr canvas, int flags);
}
'@

function Confirm-Success([int]$Result, [string]$What) { if ($Result -ne 0) { throw "$What failed with error $Result." } }

New-Item $Folder -ItemType Directory -Force | Out-Null
$pages = 'StartDlg', 'ChangeDlg', 'PrepareDlg', 'ProgressDlg', 'ExitDialog', 'FatalError', 'UserExit', 'ResumeDlg', 'CancelDlg',
    'ErrorDlg', 'FilesInUse', 'MsiRMFilesInUse', 'OutOfDiskDlg'
foreach ($language in 'en-US', 'de-DE') {
    $database = $preview = 0
    Confirm-Success ([Native]::MsiOpenDatabase((Get-Item "$PSScriptRoot\obj\built\$language\*.msi").FullName, 0, [ref]$database)) 'Opening the installer'
    Confirm-Success ([Native]::MsiEnableUIPreview($database, [ref]$preview)) 'Starting the preview'
    foreach ($page in $pages) {
        Confirm-Success ([Native]::MsiPreviewDialog($preview, $page)) "Showing $page"
        $window = [Native]::FindWindow('MsiDialogCloseClass', [NullString]::Value)
        if ($window -eq 0) { $window = [Native]::FindWindow('MsiDialogNoCloseClass', [NullString]::Value) }
        $place = New-Object Native+Rect
        if (-not [Native]::GetWindowRect($window, [ref]$place)) { throw "$page has no window." }
        [Native]::RedrawWindow($window, 0, 0, 0x185) | Out-Null # everything, now, with all controls
        $picture = New-Object Drawing.Bitmap ($place.Right - $place.Left), ($place.Bottom - $place.Top)
        $graphics = [Drawing.Graphics]::FromImage($picture)
        $canvas = $graphics.GetHdc()
        [Native]::PrintWindow($window, $canvas, 2) | Out-Null
        $graphics.ReleaseHdc($canvas)
        $picture.Save("$Folder\$page-$language.png")
        $graphics.Dispose()
        $picture.Dispose()
    }
    [Native]::MsiPreviewDialog($preview, [NullString]::Value) | Out-Null
    [Native]::MsiCloseHandle($preview) | Out-Null
    [Native]::MsiCloseHandle($database) | Out-Null
}
Write-Host "Saved in $Folder."
