<#
Publiceert EyePTV.
  tools\publish.ps1                 -> publish\ (heeft de .NET 10 Desktop-runtime op de pc nodig)
  tools\publish.ps1 -SelfContained  -> dist\EyePTV-win-x64.zip (draait zonder .NET; uitpakken en EyePTV.exe starten)
Sluit eerst een draaiende EyePTV netjes af.
#>
param([switch]$SelfContained)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')
Get-Process EyePTV -ErrorAction SilentlyContinue | ForEach-Object { $_.CloseMainWindow() | Out-Null; $_.WaitForExit(15000) | Out-Null }
if ($SelfContained) {
    $out = 'dist\EyePTV'
    if (Test-Path dist) { Remove-Item dist -Recurse -Force }
    dotnet publish src/IptvPlayer.Desktop -c Release -r win-x64 --self-contained true -o $out
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    Compress-Archive -Path "$out\*" -DestinationPath dist\EyePTV-win-x64.zip
    "Klaar: dist\EyePTV-win-x64.zip ({0:N0} MB)" -f ((Get-Item dist\EyePTV-win-x64.zip).Length / 1MB)
} else {
    dotnet publish src/IptvPlayer.Desktop -c Release -r win-x64 --self-contained false -o publish
}
