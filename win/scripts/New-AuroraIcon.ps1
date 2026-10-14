param([string]$OutputPath = (Join-Path $PSScriptRoot '../src/ClearDesk.Desktop/Assets/Aurora.ico'))
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell -STA.' }
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$sourcePath = Join-Path $PSScriptRoot '../src/ClearDesk.Desktop/Assets/AuroraBrand.xaml'
$resources = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText($sourcePath))
$mark = $resources['AuroraMark']
$frames = foreach ($size in 16,20,24,32,40,48,64,128,256) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $context.DrawRoundedRectangle([Windows.Media.BrushConverter]::new().ConvertFromString('#292A2F'), $null,
        [Windows.Rect]::new(0,0,$size,$size), $size * 0.22, $size * 0.22)
    $context.DrawImage($mark, [Windows.Rect]::new($size * 0.125,$size * 0.19,$size * 0.75,$size * 0.75))
    $context.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer = [IO.MemoryStream]::new()
    try { $encoder.Save($buffer); [pscustomobject]@{ Size = $size; Bytes = $buffer.ToArray() } }
    finally { $buffer.Dispose() }
}
$destination = [IO.Path]::GetFullPath($OutputPath)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
$stream = [IO.File]::Create($destination)
$writer = [IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $edge = if ($frame.Size -eq 256) { 0 } else { $frame.Size }
        $writer.Write([byte]$edge); $writer.Write([byte]$edge)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length); $writer.Write([uint32]$offset)
        $offset += $frame.Bytes.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
}
finally { $writer.Dispose(); $stream.Dispose() }
Write-Output "Aurora icon: $destination (9 sizes)"
