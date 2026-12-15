<#
Bouwt de installer (Velopack): dist\releases\EyePTV-win-Setup.exe plus de bestanden voor automatische updates.
  tools\installer.ps1 -Version 1.0.1
Publiceren (doet dit script niet): maak een GitHub Release op https://github.com/JM-EVA/EyePTV en zet daar de inhoud van
dist\releases bij (of: dotnet vpk upload github --repoUrl ... --publish --tag v1.0.1 -o dist\releases). De app zoekt bij het starten
naar nieuwere versies in die releases en vraagt dan of ze geïnstalleerd mogen worden.
Ondertekenen (aanbevolen, dan verdwijnt de SmartScreen-waarschuwing en is een aangepaste Setup.exe te zien): geef met -SignParams de
parameters van signtool door, bijvoorbeeld  -SignParams '/a /fd sha256 /tr http://timestamp.digicert.com /td sha256 /n "Naam op het certificaat"'.
Het certificaat (code signing) moet je zelf aanschaffen; zet de sleutel nooit in deze repo.
Met een certificaat in je eigen opslag (ook een zelfondertekend): -Thumbprint <duimafdruk>; dan gebruikt het script tools\sign.ps1.
#>
param([Parameter(Mandatory)][string]$Version, [string]$SignParams, [string]$Thumbprint)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
Get-Process EyePTV -ErrorAction SilentlyContinue | ForEach-Object { $_.CloseMainWindow() | Out-Null; $_.WaitForExit(15000) | Out-Null }
if (Test-Path dist\installer) { Remove-Item dist\installer -Recurse -Force }
dotnet publish src/IptvPlayer.Desktop -c Release -r win-x64 --self-contained true -p:Version=$Version -o dist\installer\app
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet tool restore | Out-Null
dotnet vpk pack --packId EyePTV --packTitle EyePTV --packVersion $Version --packDir dist\installer\app --mainExe EyePTV.exe `
    --icon src\IptvPlayer.Desktop\Assets\app.ico -o dist\releases $(if ($SignParams) { '--signParams', $SignParams } elseif ($Thumbprint) { '--signTemplate', "powershell -NoProfile -File `"$PSScriptRoot\sign.ps1`" -Thumbprint $Thumbprint -File {{file}}" })
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if (-not $SignParams -and -not $Thumbprint) { Write-Warning 'Niet ondertekend: Windows toont een waarschuwing en een aangepaste Setup.exe valt niet op. Zie -SignParams.' }
# Zet deze controlesom in de releasetekst, dan kan iedereen de download controleren.
Get-ChildItem dist\releases -Filter *Setup.exe | ForEach-Object { "$($_.Name)  SHA256 $((Get-FileHash $_.FullName -Algorithm SHA256).Hash)" }
