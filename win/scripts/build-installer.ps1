param(
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$PayloadDirectory,
    [Parameter(Mandatory)][string]$RuntimeInstaller,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$TestIdentity
)
$ErrorActionPreference = 'Stop'
$payload = [IO.Path]::GetFullPath($PayloadDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory)
$runtime = [IO.Path]::GetFullPath($RuntimeInstaller)
$app = Join-Path $payload 'Aurora.exe'
if (!(Test-Path -LiteralPath $app)) { throw 'Published self-contained Aurora.exe required.' }
$signature = Get-AuthenticodeSignature -LiteralPath $runtime
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw 'A valid Microsoft-signed WebView2 installer is required.' }
$version = (Get-Item -LiteralPath $app).VersionInfo.ProductVersion.Split('+')[0]
if ($version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw 'Invalid version.' }
New-Item -ItemType Directory -Force -Path $output | Out-Null
$arguments = @('/Qp', "/DPayloadDir=$payload", "/DRuntimeInstaller=$runtime", "/DPackageVersion=$version", "/O$output")
if ($TestIdentity) { $arguments += @('/DPackageId=Aurora.Installer.Validation', '/DPackageName=Aurora Installer Validation', '/DRuntimeMutex=Local\AuroraInstallerValidation') }
& $Compiler @arguments (Join-Path $PSScriptRoot '../installer/Aurora.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
Get-ChildItem -LiteralPath $output -Filter '*Setup*.exe' | Select-Object FullName,Length
