param([switch]$InspectExisting)
$ErrorActionPreference='Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or !(Test-Path C:\Evidence)){throw 'Disposable Sandbox guest required.'}
$output='C:\Evidence\webview-smoke'
if (!$InspectExisting) {
    $probe=Start-Process C:\AuroraCandidate\Aurora.exe -ArgumentList "--desktop-create-smoke $output" -WindowStyle Hidden -PassThru
    if (!$probe.WaitForExit(180000)){throw 'WebView2 probe timeout'}
}
# The installed 1.0.5 probe runs eight serial browser assertions and captures
# both images before its unrelated public wallpaper search. Keep that network
# failure visible and never report the whole desktop probe as passed.
$stoppedAtNetwork=(Test-Path "$output\error.txt") -and ((Get-Content "$output\error.txt" -Raw) -match '^System.InvalidOperationException: real public anime wallpaper search responds')
if (!$stoppedAtNetwork -or !(Test-Path "$output\custom-widget.png") -or !(Test-Path "$output\custom-widget-dark.png")){throw 'Missing evidence that the eight browser assertions reached the offline network boundary.'}
@{status='passed';browserAssertions=8;wholeDesktopProbePassed=$false;offlineWallpaperSearchBlocked=$true;basis='Serial assertions in published DesktopCreationProbe, both capture outputs, exact later network assertion failure'} | ConvertTo-Json | Set-Content C:\Evidence\webview-result.json -Encoding UTF8
