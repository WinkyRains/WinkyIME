// WinkyIME tray host.
// The engine ships two notification-area entries of its own (WeaselServer's
// tray icon and the TSF language-bar button); both carry the legacy menu
// (用户词典管理 / 帮助文档 / 参加讨论 / 检查新版本 ...). scripts/patch-tray.py
// disables them in the engine binaries, and this host owns the tray instead,
// so the menu only shows WinkyIME's own entries:
//   设置中心 / 重新部署 / 退出
// Usage: WinkyIME.exe --tray
// Built with csc 4.x (C# 5) - avoid C# 6+ syntax.

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace WinkyIME.Shell
{
    internal static class TrayHost
    {
        public static void Run()
        {
            Log("start pid=" + Process.GetCurrentProcess().Id + " args=" + string.Join(" ", Environment.GetCommandLineArgs()));
            try
            {
                bool created;
                using (Mutex mutex = new Mutex(true, "Local\\WinkyIME.Tray", out created))
                {
                    if (!created)
                    {
                        Log("another tray host is already running");
                        return;
                    }
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                    {
                        Log("ui exception: " + e.Exception);
                    };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                    {
                        Log("unhandled: " + e.ExceptionObject);
                    };
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new TrayContext());
                    Log("exit");
                }
            }
            catch (Exception ex)
            {
                Log("fatal: " + ex);
            }
        }

        /// <summary>Diagnostics for autostart problems: %LOCALAPPDATA%\WinkyIME\tray.log</summary>
        internal static void Log(string msg)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinkyIME");
                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "tray.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
            catch
            {
            }
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private const uint MF_STRING = 0x0000;
        private const uint MF_SEPARATOR = 0x0800;
        private const uint TPM_RETURNCMD = 0x0100;
        private const uint TPM_RIGHTBUTTON = 0x0002;
        private const uint WM_NULL = 0x0000;

        private const int CmdSettings = 101;
        private const int CmdDeploy = 102;
        private const int CmdExit = 103;

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

        [DllImport("user32.dll")]
        private static extern bool SetMenuDefaultItem(IntPtr hMenu, uint uItem, uint fByPos);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hWnd, IntPtr lptpm);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr hMenu);

        // Undocumented but stable since Windows 10 1903: lets native menus follow
        // the system light/dark preference. Best effort - ignored when absent.
        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int mode);

        private readonly NotifyIcon _icon;
        private readonly MessageWindow _window;
        private readonly Control _ui;
        private bool _disposed;

        public TrayContext()
        {
            try { SetPreferredAppMode(1); } catch { }

            _window = new MessageWindow();
            _ui = new Control();
            IntPtr unused = _ui.Handle; // force handle so BeginInvoke can marshal

            _icon = new NotifyIcon();
            _icon.Icon = LoadIcon();
            _icon.Text = "WinkyIME";
            _icon.MouseUp += OnMouseUp;
            _icon.Visible = true;

            EnsureServer();
        }

        private static Icon LoadIcon()
        {
            try
            {
                string path = Path.Combine(HostService.DefaultUserDir, "icons", "winky-tray.ico");
                if (File.Exists(path)) return new Icon(path, SystemInformation.SmallIconSize);
            }
            catch
            {
            }
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                OpenSettings();
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowMenu(Cursor.Position);
            }
        }

        private void ShowMenu(Point at)
        {
            IntPtr menu = CreatePopupMenu();
            if (menu == IntPtr.Zero) return;
            try
            {
                AppendMenuW(menu, MF_STRING, new UIntPtr((uint)CmdSettings), "设置中心(&S)");
                AppendMenuW(menu, MF_STRING, new UIntPtr((uint)CmdDeploy), "重新部署(&R)");
                AppendMenuW(menu, MF_SEPARATOR, UIntPtr.Zero, null);
                AppendMenuW(menu, MF_STRING, new UIntPtr((uint)CmdExit), "退出(&Q)");
                SetMenuDefaultItem(menu, CmdSettings, 0);

                IntPtr hwnd = _window.Handle;
                SetForegroundWindow(hwnd);
                int cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, at.X, at.Y, hwnd, IntPtr.Zero);
                // Required by the shell so the menu closes cleanly (KB 135788).
                PostMessage(hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);

                if (cmd == CmdSettings) OpenSettings();
                else if (cmd == CmdDeploy) DeployAsync();
                else if (cmd == CmdExit) Quit();
            }
            finally
            {
                DestroyMenu(menu);
            }
        }

        private void OpenSettings()
        {
            try
            {
                string exe = Application.ExecutablePath;
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--settings");
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(psi);
            }
            catch
            {
            }
        }

        private void DeployAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                HostService.DeployResult r = HostService.RunDeploy(HostService.ResolveProgramDir(), 30000);
                string text = r.Ok
                    ? "已重新部署 · " + (r.Ms / 1000.0).ToString("0.0") + "s"
                    : "重新部署失败：" + r.Message;
                try
                {
                    _ui.BeginInvoke(new Action(delegate { Notify(text); }));
                }
                catch
                {
                }
            });
        }

        private void Notify(string text)
        {
            try
            {
                _icon.ShowBalloonTip(1800, "WinkyIME", text, ToolTipIcon.None);
            }
            catch
            {
            }
        }

        private void Quit()
        {
            // Stop the engine like the legacy "exit service" entry did; the TSF
            // module starts it again the next time the input method is activated.
            try
            {
                foreach (Process p in Process.GetProcessesByName("WeaselServer"))
                {
                    try { p.Kill(); }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch
            {
            }
            ExitThread();
        }

        /// <summary>Start the engine if the tray host came up without it.</summary>
        private static void EnsureServer()
        {
            try
            {
                if (Process.GetProcessesByName("WeaselServer").Length > 0) return;
                string dir = HostService.ResolveProgramDir();
                string exe = Path.Combine(dir, "WeaselServer.exe");
                if (!File.Exists(exe))
                {
                    string local = Path.GetDirectoryName(Application.ExecutablePath);
                    if (local != null) exe = Path.Combine(local, "WeaselServer.exe");
                }
                if (!File.Exists(exe)) return;
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(psi);
            }
            catch
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (disposing)
                {
                    try
                    {
                        _icon.Visible = false;
                        _icon.Dispose();
                    }
                    catch
                    {
                    }
                    try { _window.DestroyHandle(); } catch { }
                    try { _ui.Dispose(); } catch { }
                }
            }
            base.Dispose(disposing);
        }

        /// <summary>Hidden owner window for TrackPopupMenuEx.</summary>
        private sealed class MessageWindow : NativeWindow
        {
            public MessageWindow()
            {
                CreateParams cp = new CreateParams();
                cp.Caption = "WinkyIME.Tray";
                cp.Style = 0;
                cp.ExStyle = 0;
                CreateHandle(cp);
            }
        }
    }
}
