# Makes the Microsoft Store package (MSIX) of the Windows app.
# Run .\windows\build-windows.ps1 first. Needs the Windows SDK (GitHub's Windows runners have it).
# Output: dist\Draftline2D_<version>_x64.msix and the .msixbundle for the Store, not signed: the Store signs it.
param([string]$Version, [switch]$LayoutOnly)
$ErrorActionPreference = 'Stop'
$here   = Split-Path -Parent $MyInvocation.MyCommand.Path
$root   = Split-Path -Parent $here
$dist   = Join-Path $root 'dist'
$app    = Join-Path $dist 'Draftline-Windows'
$layout = Join-Path $env:TEMP 'draftline-msix'   # a short path: the icon names are long
$exe    = Join-Path $app 'Draftline.exe'
if (-not (Test-Path $exe)) { throw 'Run windows\build-windows.ps1 first.' }
if (-not $Version) { $Version = ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -split '\.')[0..2] -join '.' }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version '$Version' must look like 1.2.3" }

if (Test-Path $layout) { Remove-Item -Recurse -Force $layout }
$img = Join-Path $layout 'Images'
New-Item -ItemType Directory -Force $img | Out-Null
Copy-Item $exe, (Join-Path $app '*.dll') $layout
Copy-Item -Recurse (Join-Path $app 'app') $layout

[xml]$m = Get-Content -LiteralPath (Join-Path $here 'AppxManifest.xml') -Raw
$m.Package.Identity.Version = "$Version.0"
$m.Save((Join-Path $layout 'AppxManifest.xml'))

Add-Type -AssemblyName System.Drawing
$logo = [Drawing.Image]::FromFile((Join-Path $root 'icons\icon-512.png'))
function New-Tile([string]$name, [int]$w, [int]$h, [double]$part) {
  $b = New-Object Drawing.Bitmap $w, $h
  $g = [Drawing.Graphics]::FromImage($b)
  $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
  $s = [Math]::Min($w, $h) * $part
  $g.DrawImage($logo, [single](($w - $s) / 2), [single](($h - $s) / 2), [single]$s, [single]$s)
  $g.Dispose(); $b.Save((Join-Path $img $name), [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}
foreach ($sc in 100, 200) {
  $k = $sc / 100; $x = ".scale-$sc.png"
  New-Tile "StoreLogo$x" (50 * $k) (50 * $k) 1
  New-Tile "Square44x44Logo$x" (44 * $k) (44 * $k) 1
  New-Tile "Square71x71Logo$x" (71 * $k) (71 * $k) 0.66
  New-Tile "Square150x150Logo$x" (150 * $k) (150 * $k) 0.6
  New-Tile "Square310x310Logo$x" (310 * $k) (310 * $k) 0.5
  New-Tile "Wide310x150Logo$x" (310 * $k) (150 * $k) 0.6
}
# Taskbar and Start icons, without a coloured plate behind them.
foreach ($t in 16, 24, 32, 48, 256) {
  New-Tile "Square44x44Logo.targetsize-$t.png" $t $t 1
  New-Tile "Square44x44Logo.targetsize-${t}_altform-unplated.png" $t $t 1
  New-Tile "Square44x44Logo.targetsize-${t}_altform-lightunplated.png" $t $t 1
}
$logo.Dispose()
if ($LayoutOnly) { "Layout: $layout"; return }

$bin = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue |
  Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $bin) { throw 'makeappx.exe was not found. Install the Windows SDK, or let the GitHub workflow "Windows app" make the package.' }
$sdk = $bin.DirectoryName

$cfg = Join-Path $dist 'priconfig.xml'
& "$sdk\makepri.exe" createconfig /cf $cfg /dq en-US /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri createconfig failed' }
[xml]$c = Get-Content -LiteralPath $cfg -Raw      # one resources.pri with every size in it
$p = $c.resources.SelectSingleNode('packaging'); if ($p) { [void]$c.resources.RemoveChild($p) }
$c.Save($cfg)
& "$sdk\makepri.exe" new /pr $layout /cf $cfg /mn "$layout\AppxManifest.xml" /of "$layout\resources.pri" /o | Out-Null
if ($LASTEXITCODE) { throw 'makepri new failed' }

$out = Join-Path $dist "Draftline2D_$Version.0_x64.msix"
& "$sdk\makeappx.exe" pack /d $layout /p $out /o | Select-Object -Last 3
if ($LASTEXITCODE) { throw 'makeappx failed' }
"Built $out"

# The first version in the Store was a bundle, so every update must be a bundle too.
$one = Join-Path $env:TEMP 'draftline-bundle'
if (Test-Path $one) { Remove-Item -Recurse -Force $one }
New-Item -ItemType Directory -Force $one | Out-Null
Copy-Item $out $one
$bundle = Join-Path $dist "Draftline2D_$Version.0_x64.msixbundle"
& "$sdk\makeappx.exe" bundle /d $one /p $bundle /bv "$Version.0" /o | Select-Object -Last 3
if ($LASTEXITCODE) { throw 'makeappx bundle failed' }
"Built $bundle"
