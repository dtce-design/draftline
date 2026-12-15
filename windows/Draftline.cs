// Draftline 2D for Windows: its own program and window. All of the app is in the
// "app" folder next to this program; the drawing area is shown with WebView2, a part of Windows.
// The version comes from APPVER in src\draftline.html (see build-windows.ps1).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Draftline 2D")]
[assembly: AssemblyProduct("Draftline 2D")]
[assembly: AssemblyCompany("DTCE")]
[assembly: AssemblyDescription("2D drafting")]

static class Program
{
    const string Host = "app.draftline";

    // Sharp text and drawings at any display scaling (125%, 150%, 4K screens):
    // tell Windows the app draws at the real resolution itself (per-monitor DPI aware),
    // instead of letting Windows stretch a 100% image, which looks blurry.
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFamilyName(ref int length, StringBuilder name);
    static void UseRealResolution()
    {
        try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }   // per monitor v2 (Windows 10 1703+)
        try { if (SetProcessDpiAwareness(2) == 0) return; } catch { }                 // per monitor (Windows 8.1+)
        try { SetProcessDPIAware(); } catch { }                                         // system DPI (older)
    }

    // The Store version keeps its data in its own package folder; the zip version in %LOCALAPPDATA%\Draftline.
    static string PackageFamily()
    {
        try { int n = 256; var sb = new StringBuilder(n); if (GetCurrentPackageFamilyName(ref n, sb) == 0) return sb.ToString(); } catch { }
        return null;
    }

    static string DataDir, PipeName;

    [STAThread]
    static void Main(string[] args)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), pkg = PackageFamily();
        DataDir = pkg != null ? Path.Combine(local, "Packages", pkg, "LocalState") : Path.Combine(local, "Draftline");
        PipeName = "Draftline2D-" + (pkg != null ? "store" : "desktop") + "-" + Process.GetCurrentProcess().SessionId + "-" + Environment.UserName;

        License.Load(DataDir);
        var files = new List<string>();
        foreach (var a in args) { try { files.Add(Path.GetFullPath(a)); } catch { } }

        // One window only: two copies would overwrite each other's autosave. A second start hands its files to the first.
        bool first;
        using (var mutex = new Mutex(true, "Local\\" + PipeName, out first))
        {
            if (!first && HandOver(files)) return;
            UseRealResolution();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(files, first));
            GC.KeepAlive(mutex);
        }
    }

    static bool HandOver(List<string> files)
    {
        try
        {
            using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
            {
                c.Connect(4000);
                AllowSetForegroundWindow(-1);
                using (var w = new StreamWriter(c, new UTF8Encoding(false))) foreach (var f in files) w.WriteLine(f);
            }
            return true;
        }
        catch { return false; }
    }

    class MainForm : Form
    {
        readonly WebView2 web = new WebView2();
        readonly List<string> waiting;
        bool ready, mayClose, asking;
        // 0: the main window. A drawing tab dragged out of a window opens in a window of its own (1, 2, ...).
        readonly int win; readonly string move;
        static int nextWin = 1;
        static readonly List<MainForm> windows = new List<MainForm>();
        static MainForm main;
        static Task<CoreWebView2Environment> shared;

        public MainForm(List<string> files, bool listen) : this(files, listen, 0, null) { }
        MainForm(List<string> files, bool listen, int win, string move)
        {
            waiting = files; this.win = win; this.move = move;
            windows.Add(this); if (win == 0) main = this;
            FormClosed += (s, e) => windows.Remove(this);
            Text = "Draftline 2D";
            BackColor = Color.FromArgb(0x13, 0x17, 0x1c);
            float k = 1f;
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = Math.Max(1f, g.DpiX / 96f); } catch { }
            ClientSize = new Size((int)(1440 * k), (int)(900 * k));
            MinimumSize = new Size((int)(900 * k), (int)(600 * k));
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            var wa = Screen.PrimaryScreen.WorkingArea;
            if (Width > wa.Width || Height > wa.Height) WindowState = FormWindowState.Maximized;
            if (win == 0) LoadPlace();
            else
            {
                // Where the tab was let go, kept on the screen.
                Size = new Size((int)(1100 * k), (int)(740 * k));
                var sc = Screen.FromPoint(Cursor.Position).WorkingArea;
                StartPosition = FormStartPosition.Manual;
                Location = new Point(Math.Max(sc.Left, Math.Min(Cursor.Position.X - 120, sc.Right - Width)), Math.Max(sc.Top, Math.Min(Cursor.Position.Y - 20, sc.Bottom - Height)));
                if (Width > sc.Width || Height > sc.Height) WindowState = FormWindowState.Maximized;
            }
            web.Dock = DockStyle.Fill;
            web.DefaultBackgroundColor = BackColor;
            Controls.Add(web);
            Load += async (s, e) => { if (listen) Listen(); await Start(); };
            FormClosing += OnClosingForm;
        }

        // Dark title bar, to match the app.
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
        }

        async Task Start()
        {
            if (win == 0 && !License.Allowed && !License.Ask(this)) { Quit(); return; }
            string appDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app");
            if (!File.Exists(Path.Combine(appDir, "index.html")))
            {
                MessageBox.Show(this, "The app folder is missing next to Draftline.exe. Reinstall Draftline.", "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Quit(); return;
            }
            CoreWebView2Environment env;
            // All windows share one WebView2 folder, so they share the autosave and the remembered files.
            try { if (shared == null) shared = CoreWebView2Environment.CreateAsync(null, Path.Combine(DataDir, "WebView2")); env = await shared; await web.EnsureCoreWebView2Async(env); }
            catch (WebView2RuntimeNotFoundException)
            {
                if (MessageBox.Show(this, "Draftline needs the WebView2 Runtime from Microsoft. It is part of Windows 11, but it is missing on this computer. Open the download page?", "Draftline 2D", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
                Quit(); return;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Draftline could not start: " + ex.Message, "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Quit(); return;
            }
            var core = web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
#if !DEBUG
            core.Settings.AreDevToolsEnabled = false;
#endif
            core.SetVirtualHostNameToFolderMapping(Host, appDir, CoreWebView2HostResourceAccessKind.Allow);
            core.DocumentTitleChanged += (s, e) => { var t = core.DocumentTitle; Text = string.IsNullOrEmpty(t) ? "Draftline 2D" : t; };
            core.NewWindowRequested += (s, e) => { e.Handled = true; OpenExternal(e.Uri); };
            core.NavigationStarting += (s, e) =>
            {
                Uri u;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out u) && u.Host != Host && (u.Scheme == "http" || u.Scheme == "https"))
                { e.Cancel = true; OpenExternal(e.Uri); }
            };
            // Saving to a file the user picked, and paste, need no extra question in a desktop program.
            core.PermissionRequested += (s, e) =>
            {
                Uri u;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out u) && u.Host == Host &&
                    (e.PermissionKind == CoreWebView2PermissionKind.FileReadWrite || e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead))
                    e.State = CoreWebView2PermissionState.Allow;
            };
            core.WebMessageReceived += OnPageMessage;
            core.NavigationCompleted += (s, e) => { if (e.IsSuccess && !ready) { ready = true; SendWaiting(); web.Focus(); } };
            // The fonts installed on this computer, by the names other Windows programs show.
            var fonts = new StringBuilder();
            using (var all = new System.Drawing.Text.InstalledFontCollection())
                foreach (var x in all.Families) if (x.Name.Length > 0) fonts.Append(fonts.Length > 0 ? "," : "").Append(Json(x.Name));
            // The full names, for the few fonts that the page cannot find by the short name.
            var full = new StringBuilder();
            foreach (var root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                try
                {
                    using (var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"))
                        if (k != null) foreach (var v in k.GetValueNames())
                            foreach (var one in Regex.Replace(v, @"\s*\([^()]*\)$", "").Split(new[] { " & " }, StringSplitOptions.RemoveEmptyEntries))
                                full.Append(full.Length > 0 ? "," : "").Append(Json(one.Trim()));
                }
                catch { }
            await core.AddScriptToExecuteOnDocumentCreatedAsync("if(location.hostname==='" + Host + "'){window.DL_HOST=1;window.DL_FONTS=[" + fonts + "];window.DL_FULL=[" + full + "];window.DL_LIC=" + Json(License.Status) + ";window.DL_WIN=" + win + ";window.DL_MOVE=" + (move == null ? "null" : Json(move)) + "}");
            // The version in the address makes sure an updated app never shows an old kept copy.
            core.Navigate("https://" + Host + "/index.html?v=" + Application.ProductVersion);
        }

        // ----- opening files -----

        void Listen()
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        var got = new List<string>();
                        using (var p = new NamedPipeServerStream(PipeName, PipeDirection.In, 1))
                        {
                            p.WaitForConnection();
                            using (var r = new StreamReader(p, Encoding.UTF8)) { string l; while ((l = r.ReadLine()) != null) if (l.Length > 0) got.Add(l); }
                        }
                        BeginInvoke((Action)(() =>
                        {
                            if (WindowState == FormWindowState.Minimized) WindowState = wasMax ? FormWindowState.Maximized : FormWindowState.Normal;
                            Activate(); SetForegroundWindow(Handle);
                            waiting.AddRange(got); SendWaiting();
                        }));
                    }
                    catch (InvalidOperationException) { return; }   // the window is gone
                    catch { Thread.Sleep(500); }
                }
            });
            t.IsBackground = true; t.Start();
        }

        // Files from File Explorer ("Open with Draftline", double-click, or dropped on the icon).
        void SendWaiting()
        {
            if (!ready || waiting.Count == 0) return;
            var paths = waiting.ToArray(); waiting.Clear();
            foreach (var p in paths)
            {
                try
                {
                    if (!File.Exists(p)) { MessageBox.Show(this, "File not found: " + p, "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Warning); continue; }
                    try
                    {
                        // With a handle, Ctrl+S writes back to the same file.
                        bool ro = (File.GetAttributes(p) & FileAttributes.ReadOnly) != 0;
                        var h = web.CoreWebView2.Environment.CreateWebFileSystemFileHandle(p, ro ? CoreWebView2FileSystemHandlePermission.ReadOnly : CoreWebView2FileSystemHandlePermission.ReadWrite);
                        sent.Add(p);
                        web.CoreWebView2.PostWebMessageAsJson("{\"type\":\"openHandle\",\"id\":" + (sent.Count - 1) + ",\"path\":" + Json(p) + "}", new List<object> { h });
                    }
                    catch (Exception)
                    {
                        // Older WebView2: send a copy of the file.
                        SendCopy(p);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not open " + p + ": " + ex.Message, "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        readonly List<string> sent = new List<string>();
        void SendCopy(string p)
        {
            web.CoreWebView2.PostWebMessageAsJson("{\"type\":\"open\",\"name\":" + Json(Path.GetFileName(p)) + ",\"b64\":\"" + Convert.ToBase64String(File.ReadAllBytes(p)) + "\"}");
        }

        // The page could not use a file directly and asks for a copy. Only files this program was told to open are sent.
        void OnPageMessage(object s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            Uri u;
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out u) || u.Host != Host) return;
            if (e.WebMessageAsJson == "{\"type\":\"openDialog\"}") { BeginInvoke((Action)OpenDialog); return; }
            var w = Regex.Match(e.WebMessageAsJson, "^\\{\"type\":\"(detach|moved)\",\"tok\":\"([0-9-]{1,60})\"\\}$");
            if (w.Success)
            {
                string tok = w.Groups[2].Value;
                if (w.Groups[1].Value == "detach") BeginInvoke((Action)(() => new MainForm(new List<string>(), false, nextWin++, tok).Show()));
                else foreach (var f in windows.ToArray()) if (f.ready && f.web.CoreWebView2 != null) f.web.CoreWebView2.PostWebMessageAsJson("{\"type\":\"detached\",\"tok\":" + Json(tok) + "}");
                return;
            }
            if (e.WebMessageAsJson == "{\"type\":\"license\"}")
            {
                BeginInvoke((Action)(() => { License.Ask(this); web.CoreWebView2.PostWebMessageAsJson("{\"type\":\"lic\",\"text\":" + Json(License.Status) + "}"); web.Focus(); }));
                return;
            }
            var k = Regex.Match(e.WebMessageAsJson, "^\\{\"type\":\"bak\",\"n\":(\\d{1,6}),\"path\":\"((?:[^\"\\\\]|\\\\.)*)\"\\}$");
            if (k.Success) { KeepOriginal(k.Groups[1].Value, Regex.Replace(k.Groups[2].Value, "\\\\(u([0-9a-fA-F]{4})|.)", x => x.Groups[2].Success ? ((char)Convert.ToInt32(x.Groups[2].Value, 16)).ToString() : x.Groups[1].Value)); return; }
            var m = Regex.Match(e.WebMessageAsJson, "^\\{\"type\":\"copy\",\"id\":(\\d{1,6})\\}$");
            int i;
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out i) || i >= sent.Count) return;
            try { SendCopy(sent[i]); }
            catch (Exception ex) { var msg = "Could not open " + sent[i] + ": " + ex.Message; BeginInvoke((Action)(() => MessageBox.Show(this, msg, "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Warning))); }
        }

        // Before a drawing from another program is replaced, its original is copied beside it: Plan.dwg -> Plan.bak.
        // An older .bak file is never replaced.
        void KeepOriginal(string n, string p)
        {
            string name = null, err = null;
            try
            {
                if (!Path.IsPathRooted(p) || !File.Exists(p) || !Regex.IsMatch(p, "\\.(dwg|dxf)$", RegexOptions.IgnoreCase)) throw new IOException("the place of the file is not known");
                for (int i = 1; i < 1000 && name == null; i++)
                {
                    var to = Path.ChangeExtension(p, i == 1 ? ".bak" : "." + i + ".bak");
                    if (File.Exists(to)) continue;
                    File.Copy(p, to, false);
                    name = Path.GetFileName(to);
                }
                if (name == null) throw new IOException("too many .bak files");
            }
            catch (Exception ex) { name = null; err = ex.Message; }
            web.CoreWebView2.PostWebMessageAsJson("{\"type\":\"bak\",\"n\":" + n + (name != null ? ",\"name\":" + Json(name) : ",\"err\":" + Json(err)) + "}");
        }

        // The usual Windows Open window. The program then knows the folder of every file, so Save can go back to it.
        void OpenDialog()
        {
            using (var d = new OpenFileDialog { Title = "Open", Multiselect = true, RestoreDirectory = true, Filter = "Drawings (*.dwg, *.dxf)|*.dwg;*.dxf;*.json|AutoLISP (*.lsp)|*.lsp" })
                if (d.ShowDialog(this) == DialogResult.OK) { waiting.AddRange(d.FileNames); SendWaiting(); }
            web.Focus();
        }

        static string Json(string s)
        {
            var b = new StringBuilder("\"");
            foreach (char c in s) if (c == '"' || c == '\\' || c < 32 || c > 126) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c);
            return b.Append('"').ToString();
        }

        // ----- closing -----

        // Keeps the autosave up to date, then asks only when the page itself would ask (unsaved drawings).
        // Another window hands its drawings to the main window, where they come back as tabs.
        async Task Park()
        {
            if (!ready || web.CoreWebView2 == null) return;
            try
            {
                await web.CoreWebView2.ExecuteScriptAsync("window.dlParked=0;window.dlPark&&window.dlPark()");
                for (int i = 0; i < 50; i++) { if (await web.CoreWebView2.ExecuteScriptAsync("window.dlParked") == "1") return; await Task.Delay(100); }
            }
            catch { }
        }

        async void OnClosingForm(object sender, FormClosingEventArgs e)
        {
            if (win == 0) SavePlace();
            if (mayClose || !ready || web.CoreWebView2 == null) return;
            if (win > 0 && e.CloseReason != CloseReason.WindowsShutDown)
            {
                e.Cancel = true;
                if (asking) return;
                asking = true;
                await Park();
                mayClose = true; Close();
                if (main != null && main.ready && !main.IsDisposed && main.web.CoreWebView2 != null) main.web.CoreWebView2.PostWebMessageAsJson("{\"type\":\"merge\"}");
                return;
            }
            if (e.CloseReason == CloseReason.WindowsShutDown) { try { var t = web.CoreWebView2.ExecuteScriptAsync("dispatchEvent(new Event('pagehide'))"); } catch { } return; }
            e.Cancel = true;
            if (asking) return;
            asking = true;
            try
            {
                string r = "false";
                try
                {
                    var t = web.CoreWebView2.ExecuteScriptAsync("(()=>{dispatchEvent(new Event('pagehide'));const e=new Event('beforeunload',{cancelable:true});dispatchEvent(e);return e.defaultPrevented})()");
                    if (await Task.WhenAny(t, Task.Delay(5000)) == t) r = t.Result; else r = "true";
                }
                catch { }
                if (r == "true" && MessageBox.Show(this, "Some drawings have changes that are not saved to a file. Close Draftline anyway?", "Draftline 2D", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                // The other windows keep their drawings; they are tabs here the next time Draftline starts.
                foreach (var f in windows.ToArray()) if (f != this && !f.IsDisposed) { await f.Park(); f.mayClose = true; f.Close(); }
                Quit();
            }
            finally { asking = false; }
        }

        void Quit() { mayClose = true; BeginInvoke((Action)Close); }

        // ----- window size and place, kept between runs -----

        bool wasMax;
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (WindowState != FormWindowState.Minimized) wasMax = WindowState == FormWindowState.Maximized; }
        static string PlaceFile { get { return Path.Combine(DataDir, "window.txt"); } }
        void SavePlace()
        {
            try
            {
                var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(PlaceFile, string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4}", r.X, r.Y, r.Width, r.Height, wasMax ? 1 : 0));
            }
            catch { }
        }
        void LoadPlace()
        {
            try
            {
                if (!File.Exists(PlaceFile)) return;
                var v = Array.ConvertAll(File.ReadAllText(PlaceFile).Split(' '), s => int.Parse(s, CultureInfo.InvariantCulture));
                var r = new Rectangle(v[0], v[1], v[2], v[3]);
                bool seen = false;
                foreach (var sc in Screen.AllScreens) { var i = Rectangle.Intersect(sc.WorkingArea, r); if (i.Width > 200 && i.Height > 100) seen = true; }
                if (!seen || r.Width < 400 || r.Height < 300) return;
                StartPosition = FormStartPosition.Manual; Bounds = r;
                WindowState = v[4] == 1 ? FormWindowState.Maximized : FormWindowState.Normal;
            }
            catch { }
        }

        static void OpenExternal(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http" && u.Scheme != "mailto")) return;
            try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { }
        }
    }
}
