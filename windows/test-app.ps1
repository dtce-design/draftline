# Starts the built Windows app with the internet cut off and checks the main things:
# opening files, the one-window rule, Ctrl+S, DWG and PDF readers, fonts, closing, and autosave.
# Uses its own data folder, so real drawings are not touched. Run after build-windows.ps1.
# Run it from a normal (not administrator) PowerShell: WebView2 ignores the test settings otherwise.
param([string]$Exe = (Join-Path (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)) 'dist\Draftline-Windows\Draftline.exe'),
  [string]$Dwg = '') # a DWG from another program, for a fuller test; a copy is used
$ErrorActionPreference = 'Stop'
$bad = 0
function Check([string]$what, $ok, $more = '') { if ($ok) { "PASS  $what" } else { $script:bad++; "FAIL  $what  $more" } }
$d  = Join-Path $env:TEMP ('dltest-' + [guid]::NewGuid().ToString('N').Substring(0, 8))    # AppData: opened as a copy
$pd = Join-Path $env:USERPROFILE ('dltest-' + [guid]::NewGuid().ToString('N').Substring(0, 8)) # normal folder: opened directly
New-Item -ItemType Directory $d, $pd | Out-Null
$dxf = "0`nSECTION`n2`nENTITIES`n0`nLINE`n8`n0`n10`n0`n20`n0`n11`n100`n21`n50`n0`nENDSEC`n0`nEOF`n"
$name = 'Plano Ni' + [char]0xF1 + 'o'
$a = Join-Path $pd "$name.dxf"; $b = Join-Path $d 'Second.dxf'
[IO.File]::WriteAllText($a, $dxf); [IO.File]::WriteAllText($b, $dxf); $h0 = (Get-FileHash $a).Hash
$env:WEBVIEW2_USER_DATA_FOLDER = Join-Path $d 'wv'
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--remote-debugging-port=9333 --remote-allow-origins=* --host-resolver-rules="MAP * ~NOTFOUND , EXCLUDE 127.0.0.1"'
$ct = [Threading.CancellationToken]::None
function Connect {
  foreach ($i in 1..60) {
    Start-Sleep -Milliseconds 500
    try { $t = (Invoke-RestMethod http://127.0.0.1:9333/json) | Where-Object { $_.type -eq 'page' -and $_.url -like '*index.html*' } | Select-Object -First 1 } catch { $t = $null }
    if ($t) { Start-Sleep 4; $script:ws = New-Object Net.WebSockets.ClientWebSocket; try { $ws.ConnectAsync($t.webSocketDebuggerUrl, $ct).Wait(); return } catch { } } # the page was just replaced: look again
  }
  # Say what is on screen instead, so a failed run can be understood.
  Get-Process Draftline, msedgewebview2 -ErrorAction SilentlyContinue | Select-Object Id, Name, MainWindowTitle | Out-Host
  try { Invoke-RestMethod http://127.0.0.1:9333/json | Out-Host } catch { "debug port: $_" | Out-Host }
  Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
  $root = [Windows.Automation.AutomationElement]::RootElement
  foreach ($w in $root.FindAll('Children', (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::ProcessIdProperty, $p1.Id)))) {
    foreach ($x in $w.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) { if ($x.Current.Name) { "  on screen: $($x.Current.Name)" | Out-Host } }
  }
  throw 'The app page did not start.'
}
$script:n = 0
function Cdp($m, $pa) {
  $script:n++; $y = [Text.Encoding]::UTF8.GetBytes((@{ id = $script:n; method = $m; params = $pa } | ConvertTo-Json -Depth 6 -Compress))
  $ws.SendAsync([ArraySegment[byte]]$y, 'Text', $true, $ct).Wait()
  while ($true) {
    $ms = New-Object IO.MemoryStream
    do { $buf = New-Object byte[] 65536; $r = $ws.ReceiveAsync([ArraySegment[byte]]$buf, $ct).Result; $ms.Write($buf, 0, $r.Count) } until ($r.EndOfMessage)
    $o = [Text.Encoding]::UTF8.GetString($ms.ToArray()) | ConvertFrom-Json
    if ($o.id -eq $script:n) { return $o }
  }
}
function Ev($e) { (Cdp 'Runtime.evaluate' @{ expression = $e; awaitPromise = $true; returnByValue = $true }).result.result.value }
function Save-Now { foreach ($t in 'rawKeyDown', 'keyUp') { [void](Cdp 'Input.dispatchKeyEvent' @{ type = $t; key = 's'; code = 'KeyS'; windowsVirtualKeyCode = 83; modifiers = 2 }) } }
$tabs = "[...document.querySelectorAll('#ftabs .ftn')].map(x=>x.textContent).join('|')"
$p1 = $null
try {
  $p1 = Start-Process $Exe -ArgumentList "`"$a`"" -PassThru; Connect
  Check 'no internet in this test' ((Ev "fetch('https://github.com',{mode:'no-cors'}).then(()=>'online',()=>'offline')") -eq 'offline')
  Check 'the Start page shows the trial or the access code' ((Ev "document.querySelector('#sver').textContent+'|'+document.querySelector('#stLic').hidden") -match '(Free trial: \d+ days? left|Full version.*)\|false$') (Ev "document.querySelector('#sver').textContent")
  Check 'opens the file it was started with' ((Ev $tabs) -like "*$name*") (Ev $tabs)
  # Ctrl+O shows the Windows Open window; a file picked there is saved back to its own folder too.
  $o = Join-Path $pd 'Picked.dxf'; [IO.File]::WriteAllText($o, $dxf); $ho = (Get-FileHash $o).Hash
  [void](Ev "document.querySelector('#startup').hidden=true")
  foreach ($t in 'rawKeyDown', 'keyUp') { [void](Cdp 'Input.dispatchKeyEvent' @{ type = $t; key = 'o'; code = 'KeyO'; windowsVirtualKeyCode = 79; modifiers = 2 }) }
  Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
  $ae = [Windows.Automation.AutomationElement]; $dlg = $null
  foreach ($i in 1..20) {
    Start-Sleep -Milliseconds 500
    $dlg = $ae::RootElement.FindFirst('Descendants', (New-Object Windows.Automation.AndCondition((New-Object Windows.Automation.PropertyCondition($ae::ProcessIdProperty, $p1.Id)), (New-Object Windows.Automation.PropertyCondition($ae::ClassNameProperty, '#32770')))))
    if ($dlg) { break }
  }
  if ($dlg) {
    Start-Sleep 1
    $box = $null
    foreach ($i in 1..20) { # the file name box is the edit field with the lowest place in the window
      $box = $dlg.FindAll('Descendants', (New-Object Windows.Automation.PropertyCondition($ae::ClassNameProperty, 'Edit'))) | Where-Object { -not $_.Current.IsOffscreen } | Sort-Object { $_.Current.BoundingRectangle.Top } | Select-Object -Last 1
      if ($box) { break }; Start-Sleep -Milliseconds 500
    }
    Add-Type -Namespace DlT -Name U -MemberDefinition '[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, string l); [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);'
    [void][DlT.U]::SendMessage([IntPtr]$box.Current.NativeWindowHandle, 12, [IntPtr]::Zero, $o); Start-Sleep 1 # WM_SETTEXT
    [void][DlT.U]::PostMessage([IntPtr]$dlg.Current.NativeWindowHandle, 0x111, [IntPtr]1, [IntPtr]::Zero); Start-Sleep 3 # the Open button
  }
  Check 'the Windows Open window opens a file' ((Ev $tabs) -like '*Picked*') (Ev $tabs)
  Save-Now; foreach ($i in 1..20) { Start-Sleep -Milliseconds 500; if ((Get-FileHash $o).Hash -ne $ho) { break } }
  $ob = [IO.Path]::ChangeExtension($o, '.bak')
  Check 'a picked file is saved to its own folder' ((Get-FileHash $o).Hash -ne $ho -and (Test-Path $ob) -and (Get-FileHash $ob).Hash -eq $ho)
  Remove-Item $ob -ErrorAction SilentlyContinue
  $p2 = Start-Process $Exe -ArgumentList "`"$b`"" -PassThru; [void]$p2.WaitForExit(8000); Start-Sleep 2
  Check 'a second file opens in the same window' ($p2.HasExited -and (Ev $tabs) -like '*Second*') (Ev $tabs)
  [void](Ev "[...document.querySelectorAll('#ftabs .ft')].find(x=>/Plano/.test(x.textContent)).click()"); Start-Sleep 1
  Save-Now
  foreach ($i in 1..20) { Start-Sleep -Milliseconds 500; $changed = (Get-FileHash $a).Hash -ne $h0; if ($changed) { break } }
  Check 'Ctrl+S saves to the same file' ($changed -and [IO.File]::ReadAllText($a) -match 'LINE')
  $bk = [IO.Path]::ChangeExtension($a, '.bak')
  Check 'the original is kept as .bak' ((Test-Path $bk) -and (Get-FileHash $bk).Hash -eq $h0)
  Save-Now; Start-Sleep 3
  Check 'a second save makes no second .bak' (@(Get-ChildItem $pd -Filter *.bak).Count -eq 1)
  if ($Dwg) {
    $w = Join-Path $pd 'From other.dwg'; Copy-Item $Dwg $w; (Get-Item $w).IsReadOnly = $false; $hw = (Get-FileHash $w).Hash
    $p2 = Start-Process $Exe -ArgumentList "`"$w`"" -PassThru; [void]$p2.WaitForExit(8000)
    foreach ($i in 1..40) { Start-Sleep 1; if ((Ev $tabs) -like '*From other*') { break } }; Start-Sleep 3
    Save-Now; Start-Sleep 3
    $q = Ev "document.querySelector('#modal').hidden?'':document.querySelector('#mt').textContent+' '+document.querySelector('#mhtml').textContent"
    if ($q) { "      asked: $q"; [void](Ev "document.querySelector('#mok').click()") }
    foreach ($i in 1..40) { Start-Sleep 1; if ((Get-FileHash $w).Hash -ne $hw) { break } }
    $wb = [IO.Path]::ChangeExtension($w, '.bak')
    Check 'an opened DWG is saved to the same file' ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($w), 0, 6) -eq 'AC1015' -and (Get-FileHash $w).Hash -ne $hw) (Ev "document.querySelector('#hist').textContent.slice(-400)")
    Check 'its original is kept as .bak' ((Test-Path $wb) -and (Get-FileHash $wb).Hash -eq $hw)
    Copy-Item $w (Join-Path $env:TEMP 'draftline-test-saved.dwg') -Force
    [void](Ev "[...document.querySelectorAll('#ftabs .ft')].find(x=>/Plano/.test(x.textContent)).click()"); Start-Sleep 1
  }
  $r = Ev "import(new URL('libredwg/dist/libredwg-web.js',document.baseURI).href).then(m=>m.LibreDwg.create()).then(()=>'ok',e=>''+e)"
  Check 'DWG reader' ($r -eq 'ok') $r
  # Save as DWG, then open that file again with the reader: the line must still be there.
  $r = Ev "(async()=>{let got=null;const pk=window.showSaveFilePicker;window.showSaveFilePicker=async()=>({name:'Saved.dwg',createWritable:async()=>({write:async b=>{got=b},close:async()=>{}})});const ci=document.querySelector('#ci');ci.focus();ci.value='SAVEAS';ci.dispatchEvent(new Event('input',{bubbles:true}));ci.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',code:'Enter',bubbles:true,cancelable:true}));for(let i=0;i<20&&!got;i++)await new Promise(r=>setTimeout(r,300));window.showSaveFilePicker=pk;if(!got)return 'nothing was saved';const b=new Uint8Array(await got.arrayBuffer()),l=await (await import(new URL('libredwg/dist/libredwg-web.js',document.baseURI).href)).LibreDwg.create();const t=new TextDecoder().decode(l.dwg_write_dxf(b.buffer));return String.fromCharCode(...b.slice(0,6))+' '+(/AcDbLine\b/.test(t)?'line':'no line')})().catch(e=>''+e)"
  Check 'DWG writer' ($r -eq 'AC1015 line') $r
  $r = Ev "(async()=>{let o=null;const pk=window.showSaveFilePicker;window.showSaveFilePicker=async x=>{o=x;throw new DOMException('','AbortError')};const ci=document.querySelector('#ci');ci.focus();ci.value='SAVEAS';ci.dispatchEvent(new Event('input',{bubbles:true}));ci.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',code:'Enter',bubbles:true,cancelable:true}));await new Promise(r=>setTimeout(r,800));window.showSaveFilePicker=pk;return o?[!!o.startIn,JSON.stringify(o.types).includes('.json')].join():'no'})()"
  Check 'Save As starts in the folder of the file, and offers no JSON' ($r -eq 'true,false') $r
  $pdf = '%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 100]>>endobj\ntrailer<</Root 1 0 R>>'
  $r = Ev "(async()=>{const m=await import(new URL('offline/pdfjs/pdf.min.js',document.baseURI).href);m.GlobalWorkerOptions.workerSrc=new URL('offline/pdfjs/pdf.worker.min.js',document.baseURI).href;const d=await m.getDocument({data:new TextEncoder().encode('$pdf')}).promise;return 'pages '+d.numPages})().catch(e=>''+e)"
  Check 'PDF reader' ($r -eq 'pages 1') $r
  $r = Ev "Promise.all(['400 14px `"IBM Plex Sans`"','600 14px `"IBM Plex Sans`"','400 14px `"IBM Plex Mono`"'].map(f=>document.fonts.load(f))).then(x=>x.map(y=>y.length).join(),e=>''+e)"
  Check 'fonts' ($r -match '^[1-9]\d*,[1-9]\d*,[1-9]\d*$') $r
  $r = Ev "''+window.DL_FONTS.length"
  $n = [int]($r -replace '\D', '')
  $r2 = Ev "(async()=>{[...document.querySelectorAll('button')].find(b=>/Text styles/.test(b.title+b.ariaLabel+b.textContent)).click();await new Promise(r=>setTimeout(r,2500));const c=document.querySelectorAll('#mhtml [data-y=font] optgroup')[2].children.length;[...document.querySelectorAll('#modal button')].find(b=>b.textContent.trim()==='Close').click();return ''+c})().catch(e=>''+e)"
  Check "Text Style lists the fonts on this computer ($r2 of $n)" ($n -gt 20 -and $r2 -match '^\d+$' -and [int]$r2 -ge $n * 0.95) "$r / $r2"
  $r = Ev "performance.getEntriesByType('resource').map(x=>x.name).filter(x=>!x.startsWith(location.origin)&&!x.startsWith('https://github.com')&&/^http/.test(x)).join(' ')"
  Check 'nothing is asked from the internet' (-not $r) $r
  [void]$p1.CloseMainWindow()
  Check 'closes' ($p1.WaitForExit(15000))
  $p1 = Start-Process $Exe -PassThru; Connect
  Check 'drawings are still there after reopening' ((Ev $tabs) -like '*Second*') (Ev $tabs)
  [void](Ev "document.querySelector('#startup').hidden=true")
  [void](Ev "[...document.querySelectorAll('#ftabs .ft')].find(x=>/Picked/.test(x.textContent)).click()"); Start-Sleep 1
  $before = (Get-Item $o).LastWriteTimeUtc; Save-Now
  foreach ($i in 1..20) { Start-Sleep -Milliseconds 500; if ((Get-Item $o).LastWriteTimeUtc -ne $before) { break } }
  Check 'after reopening the app, Ctrl+S still saves to the same file' ((Get-Item $o).LastWriteTimeUtc -ne $before) (Ev "document.querySelector('#hist').textContent.slice(-300)")
  [void]$p1.CloseMainWindow(); [void]$p1.WaitForExit(15000)
}
finally {
  if ($p1 -and -not $p1.HasExited) { Stop-Process -Id $p1.Id -Force }
  Start-Sleep 2; Remove-Item -Recurse -Force $d, $pd -ErrorAction SilentlyContinue
}
if ($bad) { throw "$bad check(s) failed" }
'All checks passed.'
