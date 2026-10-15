param(
    [Parameter(Mandatory)][string]$CandidateDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$ArtifactsPath,
    [string[]]$BaseExecutables=@()
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'candidate-common.ps1')
$watch=[Diagnostics.Stopwatch]::StartNew()
$candidate=[IO.Path]::GetFullPath($CandidateDirectory)
$output=[IO.Path]::GetFullPath($OutputDirectory)
if(-not $BaseExecutables.Count){
    $installed=Join-Path $env:LOCALAPPDATA 'Programs/Aurora/Aurora.exe'
    if(Test-Path -LiteralPath $installed -PathType Leaf){$BaseExecutables=@($installed)}
}
$lock=Open-CandidateLock $candidate
try {
    & dotnet run --project (Join-Path $PSScriptRoot '../tools/Aurora.UpdatePack/Aurora.UpdatePack.csproj') -c Release --artifacts-path ([IO.Path]::GetFullPath($ArtifactsPath)) -- $candidate $output @BaseExecutables
    if($LASTEXITCODE){throw 'Client update package generation failed.'}
    foreach($name in @('deploy-client-updates.sh','aurora-updates.conf','aurora-public-updates.conf','prune-releases.py','validate-client-package.py')){
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('server/'+$name)) -Destination $output
    }
    $lines=foreach($file in Get-ChildItem -LiteralPath $output -File|Sort-Object Name){(Get-CandidateFileHash $file.FullName).Hash.ToLowerInvariant()+'  '+$file.Name}
    [IO.File]::WriteAllText((Join-Path $output 'package.sha256'),($lines -join "`n")+"`n",[Text.UTF8Encoding]::new($false))
    Write-Host ('Update package: {0:N2}s' -f $watch.Elapsed.TotalSeconds)
} finally { $lock.Dispose() }
