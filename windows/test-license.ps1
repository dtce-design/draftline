# Checks the 15-day trial and the access codes, with a throwaway key, its own folders and its own clock.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$d = Join-Path $env:TEMP ('dllic-' + [guid]::NewGuid().ToString('N').Substring(0, 8)); New-Item -ItemType Directory $d | Out-Null
try {
  [IO.File]::WriteAllText("$d\t.cs", @'
using System; using System.IO; using System.Security.Cryptography; using System.Globalization;
static class T {
  static int bad; static string dir;
  static void Ok(string w, bool b) { if (!b) bad++; Console.WriteLine((b ? "PASS  " : "FAIL  ") + w); }
  static void Clock(DateTime t) { File.WriteAllText(Environment.GetEnvironmentVariable("DLT_CLOCK"), t.ToString("o", CultureInfo.InvariantCulture)); }
  static int Main(string[] a) {
    dir = a[0]; string A = dir + "\\a", B = dir + "\\b", why;
    Environment.SetEnvironmentVariable("DLT_CLOCK", dir + "\\clock"); Environment.SetEnvironmentVariable("DLT_SHARED", B);
    var key = CngKey.Create(CngAlgorithm.ECDsaP256); var other = CngKey.Create(CngAlgorithm.ECDsaP256);
    Environment.SetEnvironmentVariable("DLT_KEY", Convert.ToBase64String(key.Export(CngKeyBlobFormat.EccPublicBlob)));
    var t0 = new DateTime(2026, 12, 20, 3, 0, 0, DateTimeKind.Utc);
    Clock(t0); License.Load(A); Ok("first start: 15 days", License.Status == "Free trial: 15 days left" && License.Allowed);
    Clock(t0.AddDays(14.5)); License.Load(A); Ok("last day", License.Status == "Free trial: 1 day left" && License.Allowed);
    Clock(t0.AddDays(15.01)); License.Load(A); Ok("locked after 15 days", !License.Allowed);
    Clock(t0.AddDays(1)); License.Load(A); Ok("clock set back: still locked", !License.Allowed);
    Clock(t0.AddDays(16)); Directory.Delete(A, true); License.Load(A); Ok("installed again: still locked", !License.Allowed);
    File.WriteAllText(B + "\\" + Path.GetFileName(Directory.GetFiles(B)[0]), "broken"); License.Load(A); Ok("one damaged file: still locked", !License.Allowed);
    var now = t0.AddDays(16); string pc = License.Computer, pc2 = LicenseCode.ComputerCode("another");
    string m = LicenseCode.Make(key, pc, now, now.AddMonths(1)), y = LicenseCode.Make(key, pc.ToLower(), now, now.AddYears(1)), f = LicenseCode.Make(key, pc, now, null);
    Console.WriteLine("      code length " + m.Length);
    Ok("nothing typed", !License.Enter("", out why)); Ok("wrong text", !License.Enter("hello 123", out why));
    Ok("code of another computer", !License.Enter(LicenseCode.Make(key, pc2, now, null), out why) && !License.Allowed);
    Ok("code of another key", !License.Enter(LicenseCode.Make(other, pc, now, null), out why) && !License.Allowed);
    var c = m.ToCharArray(); c[30] = c[30] == '7' ? '8' : '7'; if (c[30] == '-') c[31] = c[31] == '7' ? '8' : '7'; Ok("changed code", !License.Enter(new string(c), out why));
    Ok("1 month code", License.Enter("  " + m.ToLower().Replace("-", " - \r\n"), out why) && License.Allowed); Console.WriteLine("      " + License.Status);
    Clock(now.AddDays(30)); License.Load(A); Ok("still open on day 30", License.Allowed);
    Clock(now.AddDays(33)); License.Load(A); Ok("locked after the month", !License.Allowed);
    Ok("the old code is refused", !License.Enter(m, out why)); Console.WriteLine("      " + why);
    Ok("1 year code", License.Enter(y, out why) && License.Allowed); Console.WriteLine("      " + License.Status);
    Directory.Delete(A, true); License.Load(A); Ok("installed again: code is kept", License.Allowed);
    Ok("no-end code", License.Enter(f, out why) && License.Status == "Full version");
    Ok("a shorter code does not replace it", !License.Enter(y, out why) && License.Status == "Full version");
    Clock(now.AddYears(30)); License.Load(A); Ok("open after 30 years", License.Allowed);
    int miss = 0; foreach (var ch in "0123456789ABCDEFGHJKMNPQRSTVWXYZ") { var q = pc.ToCharArray(); if (q[2] == ch) continue; q[2] = ch; if (LicenseCode.ReadComputerCode(new string(q)) != null) miss++; } Ok("typing mistakes in the computer code are found", miss <= 1);
    Ok("the key is in place", a[1] == "1");
    Console.WriteLine(bad == 0 ? "All trial and code checks passed" : bad + " FAILED"); return bad;
  }
}
'@)
  $real = [regex]::Match([IO.File]::ReadAllText("$here\License.cs"), 'const string PublicKey = "([A-Za-z0-9+/=]{96})"').Success
  & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /define:LICTEST "/out:$d\t.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Security.dll /reference:System.Core.dll "$d\t.cs" "$here\License.cs" "$here\LicenseCode.cs"
  if ($LASTEXITCODE) { throw 'Compile failed' }
  & "$d\t.exe" $d ([int]$real)
  if ($LASTEXITCODE) { throw 'The trial and code checks failed' }
} finally { Remove-Item -Recurse -Force $d }
