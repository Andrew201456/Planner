$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.Drawing
# Generate the Win32 shell icon from the same artwork as the installed web app.
$icon = [Drawing.Image]::FromFile((Resolve-Path '..\dist\icon-512.png').Path)
$images = @()
$sizes = 16,20,24,32,40,48,64,96,128,256
foreach ($size in $sizes) {
    $bmp = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($icon,0,0,$size,$size)
    $stream = [IO.MemoryStream]::new()
    $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $images += ,$stream.ToArray()
    $stream.Dispose()
    $g.Dispose()
    $bmp.Dispose()
}
$icon.Dispose()
$writer = [IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\Planner.ico"))
try {
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]$sizes.Length)
    $offset = 6 + 16 * $sizes.Length
    for ($i=0; $i -lt $sizes.Length; $i++) {
        $size = [byte]($sizes[$i] % 256)
        $writer.Write($size)
        $writer.Write($size)
        $writer.Write([int16]0)
        $writer.Write([int16]1)
        $writer.Write([int16]32)
        $writer.Write([int]$images[$i].Length)
        $writer.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($bytes in $images) { $writer.Write([byte[]]$bytes) }
} finally { $writer.Dispose() }

$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /nowarn:0649 /codepage:65001 /lib:"$fx\WPF" /r:System.Drawing.dll,System.Windows.Forms.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Security.dll,System.Web.Extensions.dll /win32icon:Planner.ico /resource:Planner.xaml,Planner.xaml /resource:..\dist\icon-512.png,Planner.png /out:Planner.exe Planner.cs Studio.cs Views.cs Reminders.cs
if ($LASTEXITCODE) { throw 'Planner Desktop compilation failed' }
if (Test-Path .\Smoke.cs) {
    & "$fx\csc.exe" /nologo /target:exe /main:Smoke /platform:x64 /optimize+ /nowarn:0649 /codepage:65001 /lib:"$fx\WPF" /r:System.Drawing.dll,System.Windows.Forms.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Security.dll,System.Web.Extensions.dll /win32icon:Planner.ico /resource:Planner.xaml,Planner.xaml /resource:..\dist\icon-512.png,Planner.png /out:Smoke.exe Planner.cs Studio.cs Views.cs Reminders.cs Smoke.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    .\Smoke.exe
    if ($LASTEXITCODE) { throw 'UI tests failed' }
}
