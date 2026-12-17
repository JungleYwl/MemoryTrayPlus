# Run from an interactive Windows desktop with the Windows SDK installed.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$Thumbprint,
    [ValidateSet('CurrentUser','LocalMachine')][string]$StoreLocation = 'CurrentUser',
    [Parameter(Mandatory)][ValidatePattern('^https://[^\s]+$')][string]$TimestampUrl
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cert = Get-ChildItem "Cert:\$StoreLocation\My" -CodeSigningCert |
    Where-Object { $_.Thumbprint -eq $Thumbprint }
if (!$cert -or !$cert.HasPrivateKey -or $cert.NotBefore -gt (Get-Date) -or
    $cert.NotAfter -le (Get-Date) -or $cert.Subject -eq $cert.Issuer -or !$cert.Verify()) {
    throw 'A valid trusted code signing certificate with an accessible private key is required.'
}
$sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$tool = Get-ChildItem "$sdk\*\x64\signtool.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
if (!$tool) { throw 'Install the Windows SDK signing tools.' }

& (Join-Path $root 'build.ps1') -Test
$output = Join-Path $root 'artifacts'
$app = Join-Path $output 'MemoryTrayPlus.exe'
$version = (Get-Item -LiteralPath $app).VersionInfo.ProductVersion
$destination = Join-Path $output "signed-$version"
if (Test-Path -LiteralPath $destination) { throw "Output already exists at $destination" }
$stage = Join-Path $output ('.stage-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $stage)
$copy = Join-Path $stage 'MemoryTrayPlus.exe'
$sums = Join-Path $stage 'SHA256SUMS.txt'
try {
    Copy-Item -LiteralPath $app -Destination $copy
    $store = @('/s','My')
    if ($StoreLocation -eq 'LocalMachine') { $store += '/sm' }
    & $tool.FullName sign @store /sha1 $Thumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $copy
    if ($LASTEXITCODE) { throw 'Signing or timestamping failed.' }
    & $tool.FullName verify /pa /v /tw $copy
    if ($LASTEXITCODE) { throw 'SignTool verification failed.' }
    $signature = Get-AuthenticodeSignature -LiteralPath $copy
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or
        $signature.SignerCertificate.Thumbprint -ne $Thumbprint) {
        throw 'Invalid signature, unexpected publisher or missing timestamp.'
    }
    $digest = (Get-FileHash -Algorithm SHA256 -LiteralPath $copy).Hash.ToLowerInvariant()
    "$digest  MemoryTrayPlus.exe" | Set-Content -LiteralPath $sums -Encoding ASCII
    [IO.Directory]::Move($stage, $destination)
    Write-Host "Verified release in $destination"
} finally {
    foreach ($path in $copy,$sums,$stage) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
}
