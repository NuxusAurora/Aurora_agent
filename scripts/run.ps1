$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$application = Join-Path $projectRoot 'artifacts\app\ClearDesk.exe'
try {
    if (-not (Test-Path -LiteralPath $application)) {
        $buildOutput = Join-Path $projectRoot 'artifacts\build'
        & dotnet publish (Join-Path $projectRoot 'src\ClearDesk.Desktop\ClearDesk.Desktop.csproj') -c Release --self-contained false --artifacts-path $buildOutput -o (Join-Path $projectRoot 'artifacts\app') --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Build failed. See RUNBOOK.md.' }
    }
    # This is the interactive app the user is opening, not a background helper.
    Start-Process -FilePath $application -WindowStyle Normal
} catch {
    Add-Type -AssemblyName PresentationFramework
    [System.Windows.MessageBox]::Show($_.Exception.Message, 'ClearDesk') | Out-Null
    exit 1
}
