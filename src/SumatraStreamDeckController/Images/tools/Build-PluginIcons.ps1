<#
.SYNOPSIS
Renders the plugin icon's SVG source into the raster files that need it.

.DESCRIPTION
Key, dial and category icons are SVG and used as they are. The plugin icon (Stream Deck's plugin list and
Marketplace) has to be PNG, and the exe's icon has to be ICO, so this script renders Images/plugin/sumatra.svg into:

  Images/plugin/sumatra.png      256 x 256
  Images/plugin/sumatra@2x.png   512 x 512
  Images/plugin/sumatra.ico      16, 24, 32, 48, 64, 128 and 256 px (PNG entries)

Each size is rendered from the SVG by a headless Microsoft Edge or Google Chrome (nothing to install on Windows), so
small sizes are drawn for their size rather than scaled down. Run it after changing sumatra.svg and commit the
results; the build only copies them. See ../docs/ICON_STYLE_GUIDE.md for how the icons are drawn.

.PARAMETER Browser
Path to msedge.exe or chrome.exe, when neither is in its usual place.
#>
[CmdletBinding()]
param(
    [string]$Browser
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$pluginDir = Join-Path $PSScriptRoot '..\plugin' | Resolve-Path
$source = Join-Path $pluginDir 'sumatra.svg'
$icoSizes = 16, 24, 32, 48, 64, 128, 256
# Large enough for the biggest size; headless browsers don't make windows smaller than a few hundred pixels.
$canvas = 512

function Find-Browser {
    if ($Browser) { return $Browser }

    $candidates = @(
        "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
        "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
        "$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
        "${env:ProgramFiles(x86)}\Google\Chrome\Application\chrome.exe"
        "$env:LOCALAPPDATA\Google\Chrome\Application\chrome.exe"
    )
    $found = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $found) { throw 'Microsoft Edge or Google Chrome not found; pass its path with -Browser.' }
    return $found
}

# Renders the SVG at $size x $size px with a transparent background and returns it as a bitmap.
function Render-Svg([string]$browser, [string]$work, [int]$size) {
    $html = Join-Path $work "render$size.html"
    $png = Join-Path $work "render$size.png"
    $svgUrl = ([Uri]$source).AbsoluteUri
    Set-Content -Path $html -Encoding utf8 -Value ("<!DOCTYPE html><html><body style=`"margin:0;background:transparent`">" +
        "<img src=`"$svgUrl`" width=`"$size`" height=`"$size`" style=`"display:block`"></body></html>")

    # A separate profile, so an open browser window isn't reused (it would ignore the headless flags).
    $arguments = @(
        '--headless', '--disable-gpu', '--hide-scrollbars', '--allow-file-access-from-files',
        '--default-background-color=00000000', "--window-size=$canvas,$canvas", '--force-device-scale-factor=1',
        "--user-data-dir=`"$(Join-Path $work 'profile')`"", "--screenshot=`"$png`"", "`"$(([Uri]$html).AbsoluteUri)`""
    )
    $process = Start-Process -FilePath $browser -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if (-not $process.WaitForExit(60000)) {
        Stop-Process -Id $process.Id -Force
        throw "The browser didn't finish rendering $size px within a minute."
    }
    if (-not (Test-Path $png)) { throw "The browser didn't write a screenshot for $size px." }

    # The image sits in the top-left corner of the screenshot; cut it out.
    $full = [Drawing.Bitmap]::new($png)
    try {
        # The far corner lies outside the image: fully transparent there shows the background really was left out.
        if ($full.GetPixel($canvas - 1, $canvas - 1).A -ne 0) { throw 'The browser drew an opaque background.' }
        return $full.Clone([Drawing.Rectangle]::new(0, 0, $size, $size), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    }
    finally {
        $full.Dispose()
    }
}

function Get-PngBytes([Drawing.Bitmap]$bitmap) {
    $stream = [IO.MemoryStream]::new()
    try {
        $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
        return , $stream.ToArray()
    }
    finally {
        $stream.Dispose()
    }
}

# An ICO file whose entries are PNG images, as Windows has read since Vista.
function Write-Ico([string]$path, [hashtable]$pngs) {
    $sizes = $pngs.Keys | Sort-Object
    $stream = [IO.File]::Create($path)
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([uint16]0)              # reserved
        $writer.Write([uint16]1)              # type: icon
        $writer.Write([uint16]$sizes.Count)

        $offset = 6 + 16 * $sizes.Count
        foreach ($size in $sizes) {
            $data = $pngs[$size]
            $dimension = if ($size -ge 256) { 0 } else { $size }   # 0 means 256
            $writer.Write([byte]$dimension)   # width
            $writer.Write([byte]$dimension)   # height
            $writer.Write([byte]0)            # colours in palette: none
            $writer.Write([byte]0)            # reserved
            $writer.Write([uint16]1)          # colour planes
            $writer.Write([uint16]32)         # bits per pixel
            $writer.Write([uint32]$data.Length)
            $writer.Write([uint32]$offset)
            $offset += $data.Length
        }

        foreach ($size in $sizes) {
            $writer.Write($pngs[$size])
        }
    }
    finally {
        $writer.Dispose()
    }
}

$browserPath = Find-Browser
$work = Join-Path ([IO.Path]::GetTempPath()) ("sumatra-icons-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null

try {
    $pngs = @{}
    foreach ($size in ($icoSizes + 512 | Sort-Object -Unique)) {
        $bitmap = Render-Svg $browserPath $work $size
        try {
            $pngs[$size] = Get-PngBytes $bitmap
        }
        finally {
            $bitmap.Dispose()
        }
        Write-Host "Rendered $size px"
    }

    [IO.File]::WriteAllBytes((Join-Path $pluginDir 'sumatra.png'), $pngs[256])
    [IO.File]::WriteAllBytes((Join-Path $pluginDir 'sumatra@2x.png'), $pngs[512])
    $icoPngs = @{}
    foreach ($size in $icoSizes) { $icoPngs[$size] = $pngs[$size] }
    Write-Ico (Join-Path $pluginDir 'sumatra.ico') $icoPngs

    Write-Host "Wrote sumatra.png, sumatra@2x.png and sumatra.ico to $pluginDir"
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
