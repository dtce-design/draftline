// Draftline 2D for Windows: a small window that runs the Draftline web app
// from the "app" folder next to this program, using Microsoft Edge WebView2.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Draftline 2D")]
[assembly: AssemblyProduct("Draftline 2D")]
[assembly: AssemblyDescription("2D drafting")]
[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]

static class Program
{
    const string Host = "app.draftline";

    // Sharp text and drawings at any display scaling (125%, 150%, 4K screens):
    // tell Windows the app draws at the real resolution itself (per-monitor DPI aware),
    // instead of letting Windows stretch a 100% image, which looks blurry.
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static void UseRealResolution()
    {
        try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }   // per monitor v2 (Windows 10 1703+)
        try { if (SetProcessDpiAwareness(2) == 0) return; } catch { }                 // per monitor (Windows 8.1+)
        try { SetProcessDPIAware(); } catch { }                                         // system DPI (older)
    }

    [STAThread]
    static void Main(string[] args)
    {
        UseRealResolution();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm(args));
    }

    class MainForm : Form
    {
        readonly WebView2 web = new WebView2();
        readonly string[] files;
        bool sentFiles;

        public MainForm(string[] args)
        {
            files = args;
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
            web.Dock = DockStyle.Fill;
            web.DefaultBackgroundColor = BackColor;
            Controls.Add(web);
            Load += async (s, e) => await Start();
        }

        async Task Start()
        {
            string appDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app");
            if (!File.Exists(Path.Combine(appDir, "index.html")))
            {
                MessageBox.Show(this, "The app folder is missing next to Draftline.exe. Reinstall Draftline.", "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close(); return;
            }
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Draftline", "WebView2");
            CoreWebView2Environment env;
            try { env = await CoreWebView2Environment.CreateAsync(null, data); }
            catch (Exception)
            {
                if (MessageBox.Show(this, "Draftline needs the Microsoft Edge WebView2 Runtime, which is not installed. Open the download page?", "Draftline 2D", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    OpenExternal("https://developer.microsoft.com/microsoft-edge/webview2/");
                Close(); return;
            }
            await web.EnsureCoreWebView2Async(env);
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
            core.NavigationCompleted += (s, e) => { if (!sentFiles) { sentFiles = true; SendFiles(files); } };
            core.Navigate("https://" + Host + "/index.html");
        }

        // Files given on the command line ("Open with Draftline", or dropped on the icon).
        void SendFiles(string[] paths)
        {
            foreach (var p in paths)
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    var b64 = Convert.ToBase64String(File.ReadAllBytes(p));
                    var name = Path.GetFileName(p).Replace("\\", "\\\\").Replace("\"", "\\\"");
                    web.CoreWebView2.PostWebMessageAsJson("{\"type\":\"open\",\"name\":\"" + name + "\",\"b64\":\"" + b64 + "\"}");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not open " + p + ": " + ex.Message, "Draftline 2D", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        static void OpenExternal(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http" && u.Scheme != "mailto")) return;
            try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { }
        }
    }
}
