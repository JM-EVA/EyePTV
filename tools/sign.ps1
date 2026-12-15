<#
Ondertekent één bestand met een code-signing-certificaat uit je eigen certificaatopslag (CurrentUser\My); wordt door installer.ps1 aangeroepen.
  tools\sign.ps1 -File pad\naar\bestand.exe [-Thumbprint ...]
Zonder -Thumbprint wordt $env:EYEPTV_SIGN_THUMBPRINT gebruikt. Het certificaat en zijn sleutel blijven op deze pc; zet ze nooit in de repo.
#>
param([Parameter(Mandatory)][string]$File, [string]$Thumbprint = $env:EYEPTV_SIGN_THUMBPRINT)
$ErrorActionPreference = 'Stop'
if (-not $Thumbprint) { throw 'Geen certificaat opgegeven: gebruik -Thumbprint of zet EYEPTV_SIGN_THUMBPRINT.' }
$cert = Get-Item "Cert:\CurrentUser\My\$Thumbprint"
$result = Set-AuthenticodeSignature -FilePath $File -Certificate $cert -HashAlgorithm SHA256 -TimestampServer 'http://timestamp.digicert.com'
if ($result.Status -eq 'HashMismatch' -or -not $result.SignerCertificate) { throw "Ondertekenen mislukt voor ${File}: $($result.StatusMessage)" }
