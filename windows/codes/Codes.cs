// Draftline Codes: the owner's program that makes access codes. It is not part of the app.
// The private key is made on this computer the first time, and is locked to this Windows account.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("Draftline Codes")]
[assembly: AssemblyCompany("DTCE")]

static class Codes
{
    static string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static string KeyFile { get { return Path.Combine(Dir, "key.dat"); } }
    static string ListFile { get { return Path.Combine(Dir, "Codes given.csv"); } }

    static CngKey Open(byte[] blob) { return CngKey.Import(blob, CngKeyBlobFormat.EccPrivateBlob); }
    static CngKey LoadKey() { var b = ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser); try { return Open(b); } finally { Array.Clear(b, 0, b.Length); } }
    static void KeepKey(byte[] blob)
    {
        if (File.Exists(KeyFile)) throw new IOException("There is already a key here.");
        File.WriteAllBytes(KeyFile, ProtectedData.Protect(blob, null, DataProtectionScope.CurrentUser));
    }
    static void NewKey()
    {
        var p = new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.AllowPlaintextExport };
        using (var k = CngKey.Create(CngAlgorithm.ECDsaP256, null, p)) { var b = k.Export(CngKeyBlobFormat.EccPrivateBlob); try { KeepKey(b); } finally { Array.Clear(b, 0, b.Length); } }
    }

    // ----- the copy of the key, locked with a password -----
    static byte[][] Keys(string password, byte[] salt) { using (var d = new Rfc2898DeriveBytes(password, salt, 600000, HashAlgorithmName.SHA256)) return new[] { d.GetBytes(32), d.GetBytes(32) }; }
    static byte[] Lock(byte[] plain, string password)
    {
        var salt = new byte[16]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(salt);
        var k = Keys(password, salt); var o = new MemoryStream(); o.Write(Encoding.ASCII.GetBytes("DLKEY1"), 0, 6); o.Write(salt, 0, 16);
        using (var a = Aes.Create()) { a.Key = k[0]; o.Write(a.IV, 0, 16); using (var e = a.CreateEncryptor()) { var c = e.TransformFinalBlock(plain, 0, plain.Length); o.Write(c, 0, c.Length); } }
        using (var h = new HMACSHA256(k[1])) { var t = h.ComputeHash(o.ToArray()); o.Write(t, 0, 32); }
        return o.ToArray();
    }
    static byte[] Unlock(byte[] f, string password)
    {
        if (f.Length < 86 || Encoding.ASCII.GetString(f, 0, 6) != "DLKEY1") throw new InvalidDataException("This is not a copy of the Draftline key.");
        var salt = new byte[16]; Array.Copy(f, 6, salt, 0, 16); var iv = new byte[16]; Array.Copy(f, 22, iv, 0, 16); var k = Keys(password, salt);
        using (var h = new HMACSHA256(k[1])) { var t = h.ComputeHash(f, 0, f.Length - 32); int d = 0; for (int i = 0; i < 32; i++) d |= t[i] ^ f[f.Length - 32 + i]; if (d != 0) throw new InvalidDataException("The password is wrong, or the file is damaged."); }
        using (var a = Aes.Create()) { a.Key = k[0]; a.IV = iv; using (var e = a.CreateDecryptor()) return e.TransformFinalBlock(f, 38, f.Length - 70); }
    }

    static string Csv(string s) { s = (s ?? "").Replace("\r", " ").Replace("\n", " "); if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s; return "\"" + s.Replace("\"", "\"\"") + "\""; }

    static string Password(IWin32Window w, string title, bool twice)
    {
        using (var f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), Font = new Font("Segoe UI", 9.75f), ClientSize = new Size(380, twice ? 200 : 140) })
        {
            var a = new TextBox { UseSystemPasswordChar = true, Location = new Point(20, 42), Size = new Size(340, 26) }; var b = new TextBox { UseSystemPasswordChar = true, Location = new Point(20, 102), Size = new Size(340, 26), Visible = twice };
            var ok = new Button { Text = "OK", Location = new Point(170, twice ? 150 : 90), Size = new Size(90, 32) }; var no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(270, twice ? 150 : 90), Size = new Size(90, 32) };
            f.Controls.AddRange(new Control[] { new Label { Text = twice ? "New password (12 letters or more):" : "Password:", Location = new Point(18, 18), Size = new Size(340, 22) }, a, new Label { Text = "The same password again:", Location = new Point(18, 78), Size = new Size(340, 22), Visible = twice }, b, ok, no });
            f.AcceptButton = ok; f.CancelButton = no;
            ok.Click += (s, e) =>
            {
                if (twice && a.Text.Length < 12) { MessageBox.Show(f, "Use 12 letters or more."); return; }
                if (twice && a.Text != b.Text) { MessageBox.Show(f, "The two passwords are not the same."); return; }
                f.DialogResult = DialogResult.OK;
            };
            return f.ShowDialog(w) == DialogResult.OK ? a.Text : null;
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        // /init makes the key once and writes only the public part, which goes inside the app.
        if (args.Length == 2 && args[0] == "/init")
        {
            if (!File.Exists(KeyFile)) NewKey();
            using (var k = LoadKey()) File.WriteAllText(args[1], Convert.ToBase64String(k.Export(CngKeyBlobFormat.EccPublicBlob)));
            return 0;
        }
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(Window()); return 0;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static Form Window()
    {
        var f = new Form { Text = "Draftline Codes", FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false, StartPosition = FormStartPosition.CenterScreen, AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), Font = new Font("Segoe UI", 9.75f), BackColor = Color.White, ClientSize = new Size(520, 510) };
        try { f.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Func<string, int, Label> lab = (t, y) => new Label { Text = t, Location = new Point(22, y), Size = new Size(470, 22) };
        var name = new TextBox { Location = new Point(24, 42), Size = new Size(470, 26), AccessibleName = "Name" };
        var pc = new TextBox { Location = new Point(24, 106), Size = new Size(470, 31), Font = new Font("Consolas", 14f), AccessibleName = "Computer code" };
        var opt = new[] { "1 month", "3 months", "6 months", "9 months", "12 months", "5 years", "No end" }; var months = new[] { 1, 3, 6, 9, 12, 60, 0 }; var radio = new RadioButton[opt.Length];
        for (int i = 0; i < opt.Length; i++) radio[i] = new RadioButton { Text = opt[i], Location = new Point(24 + i % 4 * 118, 176 + i / 4 * 28), Size = new Size(114, 26), Checked = i == 0 };
        var make = new Button { Text = "Make code", Location = new Point(24, 244), Size = new Size(470, 38) };
        var res = new TextBox { Multiline = true, ReadOnly = true, Location = new Point(24, 316), Size = new Size(470, 76), Font = new Font("Consolas", 10f), BackColor = Color.FromArgb(242, 244, 247), AccessibleName = "Access code" };
        var info = new Label { Location = new Point(22, 398), Size = new Size(350, 44) };
        var copy = new Button { Text = "Copy code", Enabled = false, Location = new Point(384, 400), Size = new Size(110, 34) };
        var list = new Button { Text = "Codes given", Location = new Point(24, 460), Size = new Size(110, 32) };
        var back = new Button { Text = "Back up key…", Location = new Point(144, 460), Size = new Size(120, 32) };
        var rest = new Button { Text = "Restore key…", Location = new Point(274, 460), Size = new Size(120, 32) };
        f.Controls.AddRange(new Control[] { lab("Name of the person:", 18), name, lab("Computer code they sent (example AB12C-D34EF):", 82), pc, lab("How long:", 152), make, lab("Access code to send back:", 292), res, info, copy, list, back, rest });
        f.Controls.AddRange(radio); for (int i = 0; i < radio.Length; i++) radio[i].TabIndex = 3;
        name.TabIndex = 1; pc.TabIndex = 2; make.TabIndex = 4; res.TabIndex = 5; copy.TabIndex = 6; list.TabIndex = 7; back.TabIndex = 8; rest.TabIndex = 9;
        f.AcceptButton = make;
        Action<string> bad = t => MessageBox.Show(f, t, "Draftline Codes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Action clear = () => { res.Text = ""; info.Text = ""; copy.Enabled = false; copy.Text = "Copy code"; };
        name.TextChanged += (s, e) => clear(); pc.TextChanged += (s, e) => clear(); foreach (var r in radio) r.CheckedChanged += (s, e) => clear();
        make.Click += (s, e) =>
        {
            try
            {
                var c = LicenseCode.ReadComputerCode(pc.Text);
                if (c == null) { bad("The computer code is not complete or has a typing mistake."); pc.Focus(); return; }
                if (!File.Exists(KeyFile)) { bad("The key is not here. Use Restore key."); return; }
                var now = DateTime.UtcNow; int m = months[Array.FindIndex(radio, x => x.Checked)]; DateTime? end = m == 0 ? (DateTime?)null : now.AddMonths(m);
                string code; using (var k = LoadKey()) code = LicenseCode.Make(k, c, now, end);
                string till = end == null ? "No end" : end.Value.ToLocalTime().ToString("yyyy-MM-dd");
                if (!File.Exists(ListFile)) File.WriteAllText(ListFile, "Date,Name,Computer code,Until,Access code\r\n", new UTF8Encoding(true));
                File.AppendAllText(ListFile, string.Join(",", DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Csv(name.Text), c, till, code) + "\r\n", new UTF8Encoding(false));
                res.Text = code; copy.Enabled = true; copy.Text = "Copy code"; info.Text = "Works only on " + c + ".\n" + (end == null ? "It has no end." : "Works until " + till + ".");
            }
            catch (Exception ex) { bad("No code was made: " + ex.Message); }
        };
        copy.Click += (s, e) => { try { Clipboard.SetText(res.Text); copy.Text = "Copied"; } catch (Exception) { res.Focus(); res.SelectAll(); } };
        list.Click += (s, e) => { if (File.Exists(ListFile)) try { System.Diagnostics.Process.Start(ListFile); } catch (Exception ex) { bad(ex.Message); } else bad("No code has been made yet."); };
        back.Click += (s, e) =>
        {
            try
            {
                if (!File.Exists(KeyFile)) { bad("The key is not here."); return; }
                var w = Password(f, "Back up key", true); if (w == null) return;
                using (var d = new SaveFileDialog { FileName = "Draftline key copy.dlkey", Filter = "Draftline key (*.dlkey)|*.dlkey" })
                    if (d.ShowDialog(f) == DialogResult.OK)
                    {
                        var b = ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser); byte[] o; try { o = Lock(b, w); } finally { Array.Clear(b, 0, b.Length); }
                        File.WriteAllBytes(d.FileName, o); MessageBox.Show(f, "Saved. Keep this file and its password in a safe place, such as a USB drive.", "Draftline Codes");
                    }
            }
            catch (Exception ex) { bad(ex.Message); }
        };
        rest.Click += (s, e) =>
        {
            try
            {
                if (File.Exists(KeyFile)) { bad("The key is already here. There is nothing to restore."); return; }
                using (var d = new OpenFileDialog { Filter = "Draftline key (*.dlkey)|*.dlkey" })
                    if (d.ShowDialog(f) == DialogResult.OK)
                    {
                        var w = Password(f, "Restore key", false); if (w == null) return;
                        var b = Unlock(File.ReadAllBytes(d.FileName), w); try { using (Open(b)) { } KeepKey(b); } finally { Array.Clear(b, 0, b.Length); }
                        MessageBox.Show(f, "The key is back. You can make codes again.", "Draftline Codes");
                    }
            }
            catch (Exception ex) { bad(ex.Message); }
        };
        return f;
    }
}
