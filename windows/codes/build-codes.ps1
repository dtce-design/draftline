# Builds "Draftline Codes.exe", the owner's program that makes access codes. It is not part of the app.
# Run windows\build-windows.ps1 once before this (it makes the icon).
param([string]$Out = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Draftline Codes'))
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path; $win = Split-Path -Parent $here
New-Item -ItemType Directory -Force $Out | Out-Null
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:winexe /optimize+ /platform:x64 "/out:$Out\Draftline Codes.exe" "/win32icon:$win\Draftline.ico" `
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Security.dll /reference:System.Core.dll "$here\Codes.cs" "$win\LicenseCode.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }
"Built $Out\Draftline Codes.exe"
