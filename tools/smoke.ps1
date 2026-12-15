<#
Rooktest van de draaiende app (Windows, UI Automation): start de gepubliceerde EyePTV, opent elk scherm,
meet geheugen en reactie en controleert dat er geen nieuwe fout in error.log komt.
Gebruik:  powershell -File tools\smoke.ps1 [-Exe publish\EyePTV.exe] [-Screenshots map]
Raakt geen gegevens aan en leest niets uit %APPDATA%\IptvPlayer behalve de lengte van error.log.
#>
param(
    [string]$Exe = (Join-Path $PSScriptRoot '..\publish\EyePTV.exe'),
    [string]$Screenshots = ''
)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
$ErrorActionPreference = 'Stop'
$log = Join-Path $env:APPDATA 'IptvPlayer\error.log'
$logBefore = if (Test-Path $log) { (Get-Item $log).Length } else { 0 }

Get-Process EyePTV -ErrorAction SilentlyContinue | ForEach-Object { $_.CloseMainWindow() | Out-Null; $_.WaitForExit(15000) | Out-Null }
$proc = Start-Process (Resolve-Path $Exe) -PassThru
$sw = [Diagnostics.Stopwatch]::StartNew()
while (-not $proc.MainWindowHandle -or $proc.MainWindowHandle -eq 0) { Start-Sleep -Milliseconds 200; $proc.Refresh(); if ($sw.Elapsed.TotalSeconds -gt 30) { throw 'Geen venster binnen 30 s' } }
$startSec = [math]::Round($sw.Elapsed.TotalSeconds, 1)
Start-Sleep -Seconds 6

$root = [Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
$failures = @()
foreach ($screen in 'Home', 'Kanalen', 'Films', 'Series', 'Gids', 'Sport', 'Opnames', 'Downloads', 'Beheer', 'Home') {
    $cond = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $screen)
    $btn = $root.FindFirst('Descendants', $cond)
    if (-not $btn) { $failures += "knop '$screen' niet gevonden"; continue }
    $btn.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2
    $proc.Refresh()
    $mb = [int]($proc.WorkingSet64 / 1MB)
    if (-not $proc.Responding) { $failures += "reageert niet op '$screen'" }
    if ($Screenshots) {
        New-Item -ItemType Directory -Force $Screenshots | Out-Null
        $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds
        $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
        [Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
        $bmp.Save((Join-Path (Resolve-Path $Screenshots) "$screen.png"))
    }
    '{0,-10} {1,5} MB  threads {2}' -f $screen, $mb, $proc.Threads.Count
}
$logAfter = if (Test-Path $log) { (Get-Item $log).Length } else { 0 }
if ($logAfter -gt $logBefore) { $failures += 'error.log is tijdens de test gegroeid' }
"venster na $startSec s"
if ($failures) { $failures | ForEach-Object { "FOUT: $_" }; exit 1 } else { 'Rooktest geslaagd' }
