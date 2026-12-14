# Gets the files that make the Windows app work without internet, once, into windows\offline:
# the IBM Plex fonts (OFL-1.1) and the PDF reader pdf.js (Apache-2.0), from the npm registry.
# Each download must match its published SHA-512, or the build stops.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$off  = Join-Path $here 'offline'
if (Test-Path (Join-Path $off 'done.txt')) { return }
if (Test-Path $off) { Remove-Item -Recurse -Force $off }
$tmp = Join-Path $env:TEMP ('dl-off-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
function Get-Pack([string]$url, [string]$sha, [string]$name) {
  $d = Join-Path $tmp $name; New-Item -ItemType Directory -Force $d | Out-Null
  $f = Join-Path $tmp "$name.tgz"
  Invoke-WebRequest $url -OutFile $f -UseBasicParsing
  $a = [Security.Cryptography.SHA512]::Create(); $s = [IO.File]::OpenRead($f)
  try { $got = [Convert]::ToBase64String($a.ComputeHash($s)) } finally { $s.Dispose() }
  if ($got -ne $sha) { throw "$name does not match its checksum" }
  & "$env:SystemRoot\System32\tar.exe" -xf $f -C $d
  if ($LASTEXITCODE) { throw "$name could not be unpacked" }
  Join-Path $d 'package'
}
$r = 'https://registry.npmjs.org'
$pdf  = Get-Pack "$r/pdfjs-dist/-/pdfjs-dist-4.10.38.tgz" '/Y3fcFrXEAsMjJXeL9J8+ZG9U01LbuWaYypvDW2ycW1jL269L3js3DVBjDJ0Up9Np1uqDXsDrRihHANhZOlwdQ==' 'pdfjs'
$sans = Get-Pack "$r/@fontsource/ibm-plex-sans/-/ibm-plex-sans-5.3.1.tgz" 'hoPG0UApEs3Ih291ylTaf0nRsX8XJOC6xixDJrjyycEUtsNaEG7u4d2YSljBtxfeMtyBJYITGZXq2ssa1J4nQA==' 'sans'
$mono = Get-Pack "$r/@fontsource/ibm-plex-mono/-/ibm-plex-mono-5.3.2.tgz" 'FTiS2Eikv25AeMo5qslJhEAV4VWzREQE37VzgXCd3ekccNCGaegEhJdj+rPTvAIxNbshImF1GzOcLFQR9d6T/w==' 'mono'

# .js, not .mjs: Windows does not always know the type of .mjs files, and then the reader does not start.
$p = Join-Path $off 'pdfjs'; New-Item -ItemType Directory -Force $p | Out-Null
Copy-Item "$pdf\build\pdf.min.mjs" "$p\pdf.min.js"
Copy-Item "$pdf\build\pdf.worker.min.mjs" "$p\pdf.worker.min.js"
Copy-Item "$pdf\LICENSE" "$p\LICENSE"

$css = ''
foreach ($x in @($sans, 'sans', @(400, 500, 600)), @($mono, 'mono', @(400, 500))) {
  $to = Join-Path $off "fonts\$($x[1])\files"; New-Item -ItemType Directory -Force $to | Out-Null
  Copy-Item "$($x[0])\LICENSE" (Split-Path $to)
  foreach ($w in $x[2]) {
    Copy-Item "$($x[0])\files\*-$w-normal.woff2" $to
    Copy-Item "$($x[0])\$w.css" (Split-Path $to)
    $css += "@import '$($x[1])/$w.css';`n"
  }
}
[IO.File]::WriteAllText((Join-Path $off 'fonts\fonts.css'), $css)
[IO.File]::WriteAllText((Join-Path $off 'done.txt'), "pdfjs-dist 4.10.38`nibm-plex-sans 5.3.1`nibm-plex-mono 5.3.2`n")
Remove-Item -Recurse -Force $tmp
"Offline files are in $off"
