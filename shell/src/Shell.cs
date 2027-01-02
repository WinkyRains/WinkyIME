// WinkyIME client shell.
// A tiny WinForms + WebView2 host that renders the Vue client in client/dist.
// Usage:
//   WinkyIME.exe --setup                 install wizard   (720 x 480)
//   WinkyIME.exe --settings              settings center  (960 x 620)
//   WinkyIME.exe --setup --dev           load http://localhost:5173 (vite dev)
//   WinkyIME.exe --settings --web <dir>  load an explicit web folder
//   WinkyIME.exe --mode installed        preview the "already installed" state
// Optional: --page <name> / --step <name> forwards a page or step to the UI.
// Debug: --devtools-port <port> opens a remote debugging endpoint for the web view.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WinkyIME.Shell
{
    internal static class Program
    {
        private static readonly string[] ClientFiles = new string[]
        {
            "WinkyIME.exe",
            "Microsoft.Web.WebView2.Core.dll",
            "Microsoft.Web.WebView2.WinForms.dll",
            "WebView2Loader.dll",
        };

        [STAThread]
        private static void Main(string[] args)
        {
            ShellOptions opt = ShellOptions.Parse(args);
            if (opt.Tray)
            {
                TrayHost.Run();
                return;
            }

            // The wizard overwrites or removes the directory it runs from. When it
            // is started from the installed directory (Windows "卸载", or a repair
            // from Program Files), continue from a temp copy so those files stay
            // unlocked.
            if (opt.Mode == "setup" && IsInsideInstallDir())
            {
                if (ContinueFromTemp(args, opt)) return;
            }

            // Installing writes to Program Files and HKLM, so the setup flow needs
            // elevation. Relaunch ourselves via UAC when started unelevated.
            if (opt.Mode == "setup" && !IsAdministrator())
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, JoinArgs(args));
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
                catch
                {
                }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ShellForm(opt));
            CleanupTempCopy();
        }

        private static bool IsInsideInstallDir()
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                if (string.IsNullOrEmpty(dir)) return false;
                return File.Exists(Path.Combine(dir, "WeaselServer.exe"))
                       || File.Exists(Path.Combine(dir, "WeaselDeployer.exe"));
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Copy the client to %TEMP%\WinkyIME\setup-&lt;id&gt; and start it there with the
        /// same arguments (elevating when needed). Returns false if the copy fails;
        /// the caller then falls back to running in place.
        /// </summary>
        private static bool ContinueFromTemp(string[] args, ShellOptions opt)
        {
            try
            {
                string self = Application.ExecutablePath;
                string srcDir = Path.GetDirectoryName(self);
                string tempRoot = Path.Combine(
                    Path.GetTempPath(), "WinkyIME", "setup-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tempRoot);

                foreach (string name in ClientFiles)
                {
                    string f = Path.Combine(srcDir, name);
                    if (File.Exists(f)) File.Copy(f, Path.Combine(tempRoot, name), true);
                }
                string web = Path.Combine(srcDir, "web");
                if (Directory.Exists(web)) CopyDir(web, Path.Combine(tempRoot, "web"));

                string childArgs = JoinArgs(args);
                if (string.IsNullOrEmpty(opt.PayloadDir))
                {
                    string payload = HostService.ResolvePayloadDir(null, srcDir);
                    if (!string.IsNullOrEmpty(payload))
                    {
                        childArgs = (childArgs + " --payload " + QuoteArg(payload)).Trim();
                    }
                }

                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(tempRoot, Path.GetFileName(self)), childArgs);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = tempRoot;
                if (!IsAdministrator()) psi.Verb = "runas";
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            }
            foreach (string d in Directory.GetDirectories(src))
            {
                CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
            }
        }

        /// <summary>Remove the temp copy after a relocated wizard closes.</summary>
        private static void CleanupTempCopy()
        {
            try
            {
                string dir = Path.GetDirectoryName(Application.ExecutablePath);
                string root = Path.Combine(Path.GetTempPath(), "WinkyIME") + Path.DirectorySeparatorChar;
                if (string.IsNullOrEmpty(dir) ||
                    !dir.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo(
                    "cmd.exe", "/c ping -n 2 127.0.0.1 >nul & rmdir /s /q \"" + dir + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch
            {
            }
        }

        private static bool IsAdministrator()
        {
            try
            {
                System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent();
                System.Security.Principal.WindowsPrincipal p =
                    new System.Security.Principal.WindowsPrincipal(id);
                return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static string QuoteArg(string a)
        {
            if (a.IndexOf(' ') >= 0 || a.IndexOf('"') >= 0)
            {
                return "\"" + a.Replace("\"", "\\\"") + "\"";
            }
            return a;
        }

        private static string JoinArgs(string[] args)
        {
            string[] quoted = new string[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                quoted[i] = QuoteArg(args[i]);
            }
            return string.Join(" ", quoted);
        }
    }

    internal sealed class ShellOptions
    {
        public string Mode = "setup";
        public string WebDir;
        public string PayloadDir;
        public string DevUrl = "http://localhost:5173/";
        public bool Dev;
        public bool Tray;
        public string DevToolsPort;
        public string ExtraQuery;

        public static ShellOptions Parse(string[] args)
        {
            ShellOptions o = new ShellOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--setup" || a == "--install")
                {
                    o.Mode = "setup";
                }
                else if (a == "--settings" || a == "--preferences")
                {
                    o.Mode = "settings";
                }
                else if (a == "--tray")
                {
                    o.Tray = true;
                }
                else if (a == "--mode" && i + 1 < args.Length)
                {
                    o.Mode = args[++i].ToLowerInvariant();
                }
                else if (a == "--web" && i + 1 < args.Length)
                {
                    o.WebDir = args[++i];
                }
                else if (a == "--payload" && i + 1 < args.Length)
                {
                    o.PayloadDir = args[++i];
                }
                else if (a == "--dev")
                {
                    o.Dev = true;
                }
                else if (a == "--dev-url" && i + 1 < args.Length)
                {
                    o.DevUrl = args[++i];
                }
                else if (a == "--devtools-port" && i + 1 < args.Length)
                {
                    o.DevToolsPort = args[++i];
                }
                else if ((a == "--page" || a == "--step") && i + 1 < args.Length)
                {
                    o.ExtraQuery = a.Substring(2) + "=" + Uri.EscapeDataString(args[++i]);
                }
            }
            if (o.Mode != "setup" && o.Mode != "settings" && o.Mode != "installed")
            {
                o.Mode = "setup";
            }
            return o;
        }
    }

    internal sealed class ShellForm : Form
    {
        private const string VirtualHost = "winky.local";

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private readonly ShellOptions _opt;
        private readonly WebView2 _web = new WebView2();
        private readonly HostService _host;
        private string _webDir;
        private bool _fatalShown;

        public ShellForm(ShellOptions opt)
        {
            _opt = opt;
            _host = new HostService(PostJson, opt.PayloadDir);
            Text = "WinkyIME";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = true;
            MaximizeBox = false;
            ShowInTaskbar = true;
            BackColor = Color.White;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }

            Size logical = opt.Mode == "settings" ? new Size(960, 620) : new Size(720, 480);
            float scale = 1f;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                scale = g.DpiX / 96f;
            }
            ClientSize = new Size((int)Math.Round(logical.Width * scale), (int)Math.Round(logical.Height * scale));

            _web.Dock = DockStyle.Fill;
            _web.DefaultBackgroundColor = Color.White;
            Controls.Add(_web);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Windows 11: rounded corners for the borderless window (no-op on older builds).
            try
            {
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch
            {
            }
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                await InitAsync();
            }
            catch (Exception ex)
            {
                ShowFatal(ex);
            }
        }

        private async Task InitAsync()
        {
            string userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinkyIME",
                "WebView2");
            Directory.CreateDirectory(userData);

            if (!_opt.Dev)
            {
                _webDir = ResolveWebDir(_opt.WebDir);
                if (_webDir == null)
                {
                    ShowFatal(new DirectoryNotFoundException("找不到界面资源目录 web\\index.html。"));
                    return;
                }
            }

            CoreWebView2EnvironmentOptions envOptions = null;
            if (!string.IsNullOrEmpty(_opt.DevToolsPort))
            {
                envOptions = new CoreWebView2EnvironmentOptions(
                    "--remote-debugging-port=" + _opt.DevToolsPort);
            }
            CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userData, envOptions);
            await _web.EnsureCoreWebView2Async(env);

            CoreWebView2 core = _web.CoreWebView2;
            CoreWebView2Settings s = core.Settings;
            s.AreDefaultContextMenusEnabled = _opt.Dev;
            s.AreDevToolsEnabled = _opt.Dev;
            s.AreBrowserAcceleratorKeysEnabled = _opt.Dev;
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;
            s.IsBuiltInErrorPageEnabled = false;
            s.IsPasswordAutosaveEnabled = false;

            core.WebMessageReceived += OnWebMessage;
            core.NewWindowRequested += OnNewWindowRequested;
            core.NavigationStarting += OnNavigationStarting;

            if (!_opt.Dev)
            {
                core.SetVirtualHostNameToFolderMapping(
                    VirtualHost, _webDir, CoreWebView2HostResourceAccessKind.DenyCors);
            }
            core.Navigate(BuildUrl());
        }

        private string BuildUrl()
        {
            string baseUrl = _opt.Dev ? _opt.DevUrl : "https://" + VirtualHost + "/index.html";
            string query = "mode=" + Uri.EscapeDataString(_opt.Mode);
            if (!string.IsNullOrEmpty(_opt.ExtraQuery))
            {
                query += "&" + _opt.ExtraQuery;
            }
            char sep = baseUrl.IndexOf('?') >= 0 ? '&' : '?';
            return baseUrl + sep + query;
        }

        private static string ResolveWebDir(string explicitDir)
        {
            if (!string.IsNullOrEmpty(explicitDir))
            {
                string e = Path.GetFullPath(explicitDir);
                if (File.Exists(Path.Combine(e, "index.html"))) return e;
            }
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new string[]
            {
                Path.Combine(exeDir, "web"),
                Path.GetFullPath(Path.Combine(exeDir, "..", "..", "client", "dist")),
                Path.GetFullPath(Path.Combine(exeDir, "..", "..", "..", "client", "dist")),
            };
            foreach (string c in candidates)
            {
                if (File.Exists(Path.Combine(c, "index.html"))) return Path.GetFullPath(c);
            }
            return null;
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg = null;
            try
            {
                msg = e.TryGetWebMessageAsString();
            }
            catch
            {
            }
            if (string.IsNullOrEmpty(msg)) return;

            if (msg == "win:close")
            {
                Close();
                return;
            }
            if (msg == "win:minimize")
            {
                if (WindowState != FormWindowState.Minimized)
                {
                    WindowState = FormWindowState.Minimized;
                }
                return;
            }
            if (msg == "win:drag")
            {
                ReleaseCapture();
                SendMessage(Handle, 0xA1, new IntPtr(0x2), IntPtr.Zero);
                return;
            }

            if (msg[0] != '{') return;
            Dictionary<string, string> m = JsonUtil.ParseFlat(msg);
            string cmd;
            if (!m.TryGetValue("cmd", out cmd)) return;
            string id;
            m.TryGetValue("id", out id);
            if (id == null) id = "";

            if (cmd == "pick:folder")
            {
                PickFolder(id);
                return;
            }
            _host.Handle(m);
        }

        private void PickFolder(string id)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择配置目录";
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    _host.ReplyOk(id, "{\"path\":" + JsonUtil.Str(dlg.SelectedPath) + "}");
                }
                else
                {
                    _host.ReplyCancel(id);
                }
            }
        }

        /// <summary>Posts a JSON object back to the page. Safe to call from worker threads.</summary>
        private void PostJson(string json)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string>(PostJson), json);
                }
                catch
                {
                }
                return;
            }
            try
            {
                CoreWebView2 core = _web.CoreWebView2;
                if (core != null) core.PostWebMessageAsJson(json);
            }
            catch
            {
            }
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            OpenExternal(e.Uri);
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (IsInternalUrl(e.Uri)) return;
            e.Cancel = true;
            OpenExternal(e.Uri);
        }

        private bool IsInternalUrl(string uri)
        {
            if (string.IsNullOrEmpty(uri)) return true;
            if (uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return true;
            if (uri.StartsWith("https://" + VirtualHost + "/", StringComparison.OrdinalIgnoreCase) ||
                uri.Equals("https://" + VirtualHost, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (_opt.Dev)
            {
                Uri dev;
                Uri parsed;
                if (Uri.TryCreate(_opt.DevUrl, UriKind.Absolute, out dev) &&
                    Uri.TryCreate(uri, UriKind.Absolute, out parsed))
                {
                    if (string.Equals(parsed.Host, dev.Host, StringComparison.OrdinalIgnoreCase) &&
                        parsed.Port == dev.Port)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static void OpenExternal(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return;
            if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
            }
        }

        private void ShowFatal(Exception ex)
        {
            if (_fatalShown) return;
            _fatalShown = true;
            string msg = "WinkyIME 客户端无法启动：\n\n" + ex.Message;
            if (ex is WebView2RuntimeNotFoundException)
            {
                msg += "\n\n请先安装 Microsoft Edge WebView2 Runtime。";
            }
            MessageBox.Show(this, msg, "WinkyIME", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }
}
