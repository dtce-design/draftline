# Installs Draftline 2D for the current user (no administrator rights needed).
#   Install:   powershell -ExecutionPolicy Bypass -File install.ps1
#   Uninstall: powershell -ExecutionPolicy Bypass -File install.ps1 -Uninstall
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$src     = Split-Path -Parent $MyInvocation.MyCommand.Path
$dest    = Join-Path $env:LOCALAPPDATA 'Programs\Draftline'
$exe     = Join-Path $dest 'Draftline.exe'
$menu    = Join-Path ([Environment]::GetFolderPath('Programs')) 'Draftline 2D.lnk'
$desk    = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Draftline 2D.lnk'
$prog    = 'HKCU:\Software\Classes\Draftline.Drawing'
$uninst  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Draftline'
$exts    = '.dwg', '.dxf'

Get-Process Draftline -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force

if ($Uninstall) {
  Remove-Item $menu, $desk -Force -ErrorAction SilentlyContinue
  foreach ($e in $exts) { Remove-ItemProperty "HKCU:\Software\Classes\$e\OpenWithProgids" -Name 'Draftline.Drawing' -ErrorAction SilentlyContinue }
  Remove-Item $prog, $uninst -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item $dest -Recurse -Force -ErrorAction SilentlyContinue
  Write-Host 'Draftline 2D was removed. Your drawings and settings in %LOCALAPPDATA%\Draftline were kept.'
  return
}

if (-not (Test-Path (Join-Path $src 'Draftline.exe'))) { throw 'Run this from the folder that holds Draftline.exe.' }
if ($src.TrimEnd('\') -ne $dest) {
  if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
  New-Item -ItemType Directory -Force $dest | Out-Null
  Copy-Item "$src\*" $dest -Recurse -Force
}

$sh = New-Object -ComObject WScript.Shell
foreach ($l in $menu, $desk) {
  $s = $sh.CreateShortcut($l); $s.TargetPath = $exe; $s.WorkingDirectory = $dest; $s.IconLocation = "$exe,0"; $s.Description = 'Draftline 2D'; $s.Save()
}

# "Open with > Draftline 2D" for DWG and DXF files (does not change the default program).
New-Item "$prog\shell\open\command" -Force | Out-Null
Set-ItemProperty $prog -Name '(default)' -Value 'Draftline drawing'
Set-ItemProperty "$prog\shell\open\command" -Name '(default)' -Value "`"$exe`" `"%1`""
New-Item "$prog\DefaultIcon" -Force | Out-Null
Set-ItemProperty "$prog\DefaultIcon" -Name '(default)' -Value "$exe,0"
foreach ($e in $exts) {
  New-Item "HKCU:\Software\Classes\$e\OpenWithProgids" -Force | Out-Null
  New-ItemProperty "HKCU:\Software\Classes\$e\OpenWithProgids" -Name 'Draftline.Drawing' -Value '' -PropertyType String -Force | Out-Null
}

# Entry in Settings > Apps, so it can be uninstalled from there.
New-Item $uninst -Force | Out-Null
$vals = @{ DisplayName = 'Draftline 2D'; DisplayVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion; Publisher = 'DTCE'; DisplayIcon = "$exe,0"; InstallLocation = $dest
           UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$dest\install.ps1`" -Uninstall"; NoModify = 1; NoRepair = 1 }
foreach ($k in $vals.Keys) { New-ItemProperty $uninst -Name $k -Value $vals[$k] -Force | Out-Null }

Write-Host "Draftline 2D is installed. Open it from the Start menu or the desktop shortcut."
