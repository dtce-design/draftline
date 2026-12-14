# Builds index.html for the Store / web version from src/draftline.html
# (or ../draftline.html). Run it again after every change to draftline.html.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcFile = Join-Path $here 'src\draftline.html'
if (-not (Test-Path $srcFile)) { $srcFile = Join-Path $here '..\draftline.html' }
$src = [IO.File]::ReadAllText($srcFile)
# Lines only the Claude viewer uses.
$src = $src -replace '(?m)^<meta name="claude:[^>]*>\r?\n', ''

$head = @'
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<meta name="theme-color" content="#1b2027">
<meta name="description" content="2D drafting with a ribbon, command line, object snaps, layers, blocks, dimensions, paper-space layouts and AutoLISP. Opens DWG and DXF, saves DXF, exports PDF.">
<link rel="manifest" href="manifest.webmanifest">
<link rel="icon" type="image/png" href="icons/favicon-32.png">
<link rel="apple-touch-icon" href="icons/apple-touch-icon.png">
<style>html,body{margin:0;padding:0}body{font:14px "Segoe UI",system-ui,sans-serif;background:#13171c;color:#e9eef4}img{max-width:100%}[hidden]:not([hidden=until-found i]){display:none!important}</style>
'@

$tail = @'
<script>
{
  // Offline support.
  if ('serviceWorker' in navigator && location.protocol !== 'file:') {
    navigator.serviceWorker.register('sw.js').catch(err => console.warn('Offline cache not available:', err));
  }
  // Files opened with Draftline from File Explorer (.dwg, .dxf, .json, .lsp).
  const openFiles = files => {
    if (!files.length) return;
    const dt = new DataTransfer();
    files.forEach(f => dt.items.add(f));
    const st = document.getElementById('startup'); if (st) st.hidden = true;
    const input = document.getElementById('fopen');
    input.files = dt.files;
    input.dispatchEvent(new Event('change'));
  };
  if ('launchQueue' in window) {
    launchQueue.setConsumer(async params => {
      if (params.files && params.files.length) openFiles(await Promise.all(params.files.map(h => h.getFile())));
    });
  }
  // The Windows app (Draftline.exe) sends files it was started with.
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', ev => {
      const m = ev.data, h = ev.additionalObjects && ev.additionalObjects[0];
      if (m && m.type === 'openHandle' && h && h.getFile) {
        // Files in protected folders (mail attachments, for example) cannot be used directly: ask for a copy.
        h.getFile().then(f => window.draftlineOpen([f], [h], [m.path]), () => window.chrome.webview.postMessage({ type: 'copy', id: m.id }));
        return;
      }
      if (!m || m.type !== 'open' || typeof m.name !== 'string' || typeof m.b64 !== 'string') return;
      const bin = atob(m.b64), u = new Uint8Array(bin.length);
      for (let i = 0; i < bin.length; i++) u[i] = bin.charCodeAt(i);
      openFiles([new File([u], m.name)]);
    });
  }
  // ?shot opens straight on the drawing (used for Store screenshots).
  if (/[?&]shot/.test(location.search)) { const s = document.getElementById('startup'); if (s) s.hidden = true; }
  // The Claude "Install app" button has no use outside Claude.
  const b = document.getElementById('bApp'); if (b) b.remove();
}
</script>
</body>
</html>
'@

[IO.File]::WriteAllText((Join-Path $here 'index.html'), $head + $src + "`n" + $tail, (New-Object Text.UTF8Encoding $false))

# New cache name so installed copies pick up the new version.
$sw = Join-Path $here 'sw.js'
$stamp = Get-Date -Format 'yyyyMMddHHmmss'
[IO.File]::WriteAllText($sw, ([IO.File]::ReadAllText($sw) -replace "const VERSION = '[^']*';", "const VERSION = 'draftline-$stamp';"), (New-Object Text.UTF8Encoding $false))
"Built index.html and set the cache version to draftline-$stamp"
