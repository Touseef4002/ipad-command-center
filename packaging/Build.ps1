param([string]$CertificateThumbprint, [version]$Version = '0.1.0.0')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$stage = Join-Path $root ("artifacts\stage-" + [Guid]::NewGuid().ToString('N'))
$tools = Join-Path $root '.local\tools'
$path = Join-Path $tools 'microsoft.windows.sdk.buildtools\10.0.28000.3231\bin\10.0.28000.0\x64'
if (!(Test-Path "$path\makeappx.exe")) {
    dotnet package download Microsoft.Windows.SDK.BuildTools@10.0.28000.3231 --output $tools
    if ($LASTEXITCODE) { throw 'SDK tool download failed' }
}
dotnet publish "$root\host" -r win-x64 -c Release --self-contained false -o $stage -p:DebugType=None
if ($LASTEXITCODE) { throw 'Publish failed' }
Copy-Item -LiteralPath "$PSScriptRoot\Assets" -Recurse -Destination $stage
[xml]$manifest = Get-Content -LiteralPath "$PSScriptRoot\AppxManifest.xml" -Raw
$manifest.Package.Identity.Version = $Version.ToString(4)
if ($CertificateThumbprint) {
    if ($CertificateThumbprint -notmatch '^[0-9a-fA-F]{40}$') { throw 'Invalid certificate thumbprint' }
    $certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint"
    $manifest.Package.Identity.Publisher = $certificate.Subject
}
$manifest.Save("$stage\AppxManifest.xml")
$out = Join-Path $root "artifacts\CommandCenter-$Version.msix"
& "$path\makeappx.exe" pack /o /d $stage /p $out
if ($LASTEXITCODE) { throw 'Package validation failed' }
if ($CertificateThumbprint) {
    & "$path\signtool.exe" sign /sha1 $CertificateThumbprint /fd SHA256 $out
    if ($LASTEXITCODE) { throw 'Signing failed' }
    & "$path\signtool.exe" verify /pa $out
    if ($LASTEXITCODE) { throw 'Signature verification failed' }
} else {
    Write-Warning 'Unsigned validation package only. Provide a trusted code-signing certificate to install.'
}
Get-FileHash -Algorithm SHA256 -LiteralPath $out
