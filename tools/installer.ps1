<#
Bouwt de installer (Velopack): dist\releases\EyePTV-win-Setup.exe plus de bestanden voor automatische updates.
  tools\installer.ps1 -Version 1.0.1
Publiceren (doet dit script niet): maak een GitHub Release op https://github.com/JM-EVA/EyePTV en zet daar de inhoud van
dist\releases bij (of: dotnet vpk upload github --repoUrl ... --publish --tag v1.0.1 -o dist\releases). De app zoekt bij het starten
naar nieuwere versies in die releases en vraagt dan of ze geïnstalleerd mogen worden.
#>
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
Get-Process EyePTV -ErrorAction SilentlyContinue | ForEach-Object { $_.CloseMainWindow() | Out-Null; $_.WaitForExit(15000) | Out-Null }
if (Test-Path dist\installer) { Remove-Item dist\installer -Recurse -Force }
dotnet publish src/IptvPlayer.Desktop -c Release -r win-x64 --self-contained true -p:Version=$Version -o dist\installer\app
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet tool restore | Out-Null
dotnet vpk pack --packId EyePTV --packTitle EyePTV --packVersion $Version --packDir dist\installer\app --mainExe EyePTV.exe `
    --icon src\IptvPlayer.Desktop\Assets\app.ico -o dist\releases
