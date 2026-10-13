param(
    [string]$OutputDirectory,
    [string]$ArtifactsPath
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $projectRoot 'artifacts\exe' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$ownsBuildCache = -not $ArtifactsPath
$cacheParent = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'codex-work'))
if ($ownsBuildCache) { $ArtifactsPath = Join-Path $cacheParent ('aurora-publish-' + [Guid]::NewGuid().ToString('N')) }
$ArtifactsPath = [IO.Path]::GetFullPath($ArtifactsPath)

try {
    & dotnet publish (Join-Path $projectRoot 'src\ClearDesk.Desktop\ClearDesk.Desktop.csproj') `
        -c Release -r win-x64 --self-contained true --artifacts-path $ArtifactsPath `
        -o $OutputDirectory --nologo `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'Aurora executable publishing failed.' }
    $application = Join-Path $OutputDirectory 'Aurora.exe'
    if (-not (Test-Path -LiteralPath $application -PathType Leaf)) { throw 'Aurora.exe was not produced.' }
    Get-Item -LiteralPath $application | Select-Object FullName, Length
} finally {
    # Only remove a uniquely allocated cache owned by this invocation.
    if ($ownsBuildCache -and (Test-Path -LiteralPath $ArtifactsPath)) {
        $resolvedCache = (Resolve-Path -LiteralPath $ArtifactsPath).ProviderPath
        if ([IO.Path]::GetDirectoryName($resolvedCache) -ne $cacheParent -or
            [IO.Path]::GetFileName($resolvedCache) -notmatch '^aurora-publish-[0-9a-f]{32}$') {
            throw 'Refusing to remove an unexpected build cache path.'
        }
        Remove-Item -LiteralPath $resolvedCache -Recurse -Force
    }
}
