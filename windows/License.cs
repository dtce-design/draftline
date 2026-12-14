// The 15-day trial and the access code of the Windows app.
// The first day, the last day used and the code are kept in two places, so an update or a new installation does not lose them.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

static class License
{
    public const int TrialDays = 15;
    // Only checks codes. The private key that makes them stays with the owner.
#if LICTEST
    static string PublicKey { get { return Environment.GetEnvironmentVariable("DLT_KEY"); } }
    static DateTime Now { get { return DateTime.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("DLT_CLOCK")), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal); } }
#else
    const string PublicKey = "RUNTMSAAAAABQWv/pNw55o6liotD/mNzARc5rQnqyW53gF/A56AgRwxRqfWZES1STY5M/84qVUntnOLU67/qp3lZGpfAuN1X";
    static DateTime Now { get { return DateTime.UtcNow; } }
#endif

    static string[] files;
    static DateTime start, seen;
    static string code = "";
    public static string Computer = "";

    public static void Load(string dataDir)
    {
        string user = "user", id = null;
        try { user = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; } catch { }
        try
        {
            using (var r = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
            using (var k = r.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography")) id = k == null ? null : k.GetValue("MachineGuid") as string;
        }
        catch { }
        Computer = LicenseCode.ComputerCode(id ?? Environment.MachineName);
        string shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DTCE", "Draftline");
#if LICTEST
        shared = Environment.GetEnvironmentVariable("DLT_SHARED");
#endif
        string mine; using (var h = SHA256.Create()) mine = BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(user)), 0, 6).Replace("-", "").ToLowerInvariant();
        files = new[] { Path.Combine(dataDir, "license.dat"), Path.Combine(shared, "license-" + mine + ".dat") };

        DateTime now = Now; start = DateTime.MaxValue; seen = DateTime.MinValue; DateTime best = DateTime.MinValue;
        foreach (var f in files)
            try
            {
                if (!File.Exists(f)) continue;
                var p = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(f), null, DataProtectionScope.CurrentUser)).Split('\n');
                var a = new DateTime(long.Parse(p[0], CultureInfo.InvariantCulture), DateTimeKind.Utc); var b = new DateTime(long.Parse(p[1], CultureInfo.InvariantCulture), DateTimeKind.Utc);
                if (a < start) start = a;
                if (b > seen) seen = b;
                DateTime end; var got = LicenseCode.Check(p[2], Computer, PublicKey, now, out end);
                if (p[2] != "" && got != LicenseCode.Result.Wrong && end > best) { best = end; code = p[2]; }
                else if (p[2] != "" && code == "") code = p[2];
            }
            catch (Exception) { }   // damaged or from another Windows account: the other place is used
        if (start == DateTime.MaxValue) start = now;
        if (now > seen) seen = now;
        Save();
    }

    static void Save()
    {
        byte[] b;
        try { b = ProtectedData.Protect(Encoding.UTF8.GetBytes(start.Ticks.ToString(CultureInfo.InvariantCulture) + "\n" + seen.Ticks.ToString(CultureInfo.InvariantCulture) + "\n" + code), null, DataProtectionScope.CurrentUser); }
        catch (CryptographicException) { return; }
        foreach (var f in files) try { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, b); } catch (Exception) { }
    }

    // Setting the clock back does not give more days. A small difference is normal.
    static DateTime Today { get { var now = Now; return now < seen.AddDays(-1) ? seen : now; } }

    static bool CodeGood(out DateTime end) { end = DateTime.MinValue; return code != "" && LicenseCode.Check(code, Computer, PublicKey, Today, out end) == LicenseCode.Result.Good; }
    static int TrialLeft { get { return Math.Max(0, (int)Math.Ceiling((start.AddDays(TrialDays) - Today).TotalDays)); } }
    public static bool Allowed { get { DateTime e; return CodeGood(out e) || TrialLeft > 0; } }

    static string Days(int n) { return n == 1 ? "1 day" : n + " days"; }
    static string Date(DateTime end) { return end.AddSeconds(-1).ToString("MMMM d, yyyy", CultureInfo.InvariantCulture); }

    // One line for the Start page.
    public static string Status
    {
        get
        {
            DateTime end;
            if (CodeGood(out end)) return end == DateTime.MaxValue ? "Full version" : "Full version until " + Date(end);
            return TrialLeft > 0 ? "Free trial: " + Days(TrialLeft) + " left" : "The free trial has ended";
        }
    }

    // True when the code was accepted and kept; otherwise why tells what to do.
    public static bool Enter(string text, out string why)
    {
        DateTime end; why = null;
        switch (LicenseCode.Check(text, Computer, PublicKey, Today, out end))
        {
            case LicenseCode.Result.Good:
                DateTime old; if (CodeGood(out old) && old > end) { why = "The code you already have lasts longer, so it was kept."; return false; }
                code = text.Trim(); Save(); return true;
            case LicenseCode.Result.Ended: why = "This code ended on " + Date(end) + ". Ask for a new one."; return false;
            default: why = "This code does not work on this computer. Copy the whole code, and check that it was made for " + Computer + "."; return false;
        }
    }

    // The window for the code. Returns true when the app may be used.
    public static bool Ask(IWin32Window owner)
    {
        bool locked = !Allowed; DateTime end; bool full = CodeGood(out end);
        using (var f = new Form { Text = "Draftline 2D access", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), Font = new Font("Segoe UI", 9.75f), BackColor = Color.White, ClientSize = new Size(500, 372) })
        {
            f.SuspendLayout();
            string ended = code != "" ? "Your access code has ended" : "Your " + TrialDays + "-day free trial has ended";
            var title = new Label { Text = locked ? ended : Status, Font = new Font("Segoe UI Semibold", 14f), Location = new Point(22, 18), Size = new Size(456, 32) };
            var note = new Label { Text = locked ? "Enter an access code to keep using Draftline. Your drawings are safe and stay on this computer." : full ? "You can enter a new code here." : "You can use everything during the trial. Enter an access code to keep using Draftline after it.", Location = new Point(24, 54), Size = new Size(452, 42) };
            var l1 = new Label { Text = "1. Send this computer code to DTCE:", Location = new Point(24, 106), Size = new Size(452, 22) };
            var pc = new TextBox { Text = Computer, ReadOnly = true, BackColor = Color.FromArgb(242, 244, 247), Font = new Font("Consolas", 15f), Location = new Point(26, 130), Size = new Size(330, 31), TextAlign = HorizontalAlignment.Center, TabIndex = 4, AccessibleName = "Computer code" };
            var copy = new Button { Text = "Copy", Location = new Point(366, 129), Size = new Size(108, 33), TabIndex = 1 };
            var l2 = new Label { Text = "2. Paste the access code you received:", Location = new Point(24, 178), Size = new Size(452, 22) };
            var box = new TextBox { Multiline = true, Location = new Point(26, 202), Size = new Size(448, 66), Font = new Font("Consolas", 10f), TabIndex = 0, AccessibleName = "Access code" };
            var msg = new Label { Location = new Point(24, 274), Size = new Size(452, 40), ForeColor = Color.FromArgb(176, 32, 32) };
            var ok = new Button { Text = "Unlock", Location = new Point(250, 322), Size = new Size(108, 34), TabIndex = 2 };
            var no = new Button { Text = locked ? "Exit" : "Close", Location = new Point(366, 322), Size = new Size(108, 34), DialogResult = DialogResult.Cancel, TabIndex = 3 };
            copy.Click += (s, e) => { try { Clipboard.SetText(Computer); copy.Text = "Copied"; } catch (Exception) { pc.Focus(); pc.SelectAll(); } };
            ok.Click += (s, e) =>
            {
                string why;
                if (box.Text.Trim() == "") { msg.Text = "Paste the access code first."; box.Focus(); return; }
                if (!Enter(box.Text, out why)) { msg.Text = why; box.Focus(); return; }
                MessageBox.Show(f, "Thank you. " + Status + ".", "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Information);
                f.DialogResult = DialogResult.OK;
            };
            f.Controls.AddRange(new Control[] { title, note, l1, pc, copy, l2, box, msg, ok, no });
            f.AcceptButton = ok; f.CancelButton = no; f.ActiveControl = box;
            f.ResumeLayout(false); f.PerformLayout();
            f.ShowDialog(owner);
        }
        return Allowed;
    }
}
