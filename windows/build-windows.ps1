# Builds the Windows app (Draftline.exe + app folder) and a zip to share it.
# In the repository: run .\build.ps1 first, then .\windows\build-windows.ps1
# Output: dist\Draftline-Windows\ and dist\Draftline-Windows.zip
$ErrorActionPreference = 'Stop'
$here  = Split-Path -Parent $MyInvocation.MyCommand.Path
$root  = Split-Path -Parent $here
$store = if (Test-Path (Join-Path $root 'index.html')) { $root } else { Join-Path $root 'draftline-store' }
$dist  = Join-Path $root 'dist'
$out   = Join-Path $dist 'Draftline-Windows'
$lib   = Join-Path $here 'lib'

# WebView2 SDK from NuGet (Microsoft), downloaded once into windows\lib.
if (-not (Test-Path (Join-Path $lib 'WebView2Loader.dll'))) {
  $ver = '1.0.4370.26'
  $tmp = Join-Path $env:TEMP "webview2-$ver"
  New-Item -ItemType Directory -Force $tmp, $lib | Out-Null
  Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$ver/microsoft.web.webview2.$ver.nupkg" -OutFile "$tmp\wv2.zip" -UseBasicParsing
  Expand-Archive "$tmp\wv2.zip" "$tmp\x" -Force
  Copy-Item "$tmp\x\lib\net462\Microsoft.Web.WebView2.Core.dll", "$tmp\x\lib\net462\Microsoft.Web.WebView2.WinForms.dll", "$tmp\x\runtimes\win-x64\native\WebView2Loader.dll" $lib
}

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force $out, (Join-Path $out 'app') | Out-Null

& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'make-ico.ps1') -src (Join-Path $store 'icons\icon-512.png') -out (Join-Path $here 'Draftline.ico')

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /optimize+ /platform:x64 "/out:$out\Draftline.exe" "/win32icon:$here\Draftline.ico" `
  "/reference:$lib\Microsoft.Web.WebView2.Core.dll" "/reference:$lib\Microsoft.Web.WebView2.WinForms.dll" `
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "$here\Draftline.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }
Copy-Item "$lib\*.dll" $out

foreach ($f in 'index.html', 'manifest.webmanifest', 'sw.js', 'privacy.html') { Copy-Item (Join-Path $store $f) (Join-Path $out 'app') }
foreach ($d in 'icons', 'libredwg') { Copy-Item -Recurse (Join-Path $store $d) (Join-Path $out 'app') }
Copy-Item (Join-Path $here 'install.ps1'), (Join-Path $here 'Install Draftline.cmd') $out

$zip = Join-Path $dist 'Draftline-Windows.zip'
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip
"Built $out and $zip"
