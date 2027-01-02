// WinkyIME host services.
// Everything the client UI asks the machine to do lives here:
//   - probe install state (installed / incomplete / broken / not-installed)
//   - install / reinstall (keep | clean | import user data) / uninstall
//   - write user config files and run a debounced, silent Rime deploy
// Messages arrive as flat JSON strings from the WebView; replies and progress
// events go back as JSON objects via PostWebMessageAsJson.
// Built with csc 4.x (C# 5) - avoid C# 6+ syntax.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WinkyIME.Shell
{
    internal static class JsonUtil
    {
        public static string Str(string s)
        {
            if (s == null) return "\"\"";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static string Bool(bool b) { return b ? "true" : "false"; }

        public static string Num(long n) { return n.ToString(CultureInfo.InvariantCulture); }

        /// <summary>Parses a flat JSON object into string values. Nested values become "".</summary>
        public static Dictionary<string, string> ParseFlat(string s)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(s)) return d;
            int i = 0;
            SkipWs(s, ref i);
            if (i >= s.Length || s[i] != '{') return d;
            i++;
            while (i < s.Length)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '}') break;
                if (s[i] == ',') { i++; continue; }
                if (s[i] != '"') break;
                string key = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') break;
                i++;
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '"')
                {
                    d[key] = ReadString(s, ref i);
                }
                else if (s[i] == '{' || s[i] == '[')
                {
                    SkipContainer(s, ref i);
                    d[key] = "";
                }
                else
                {
                    int st = i;
                    while (i < s.Length && s[i] != ',' && s[i] != '}' && !char.IsWhiteSpace(s[i])) i++;
                    d[key] = s.Substring(st, i - st);
                }
            }
            return d;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static string ReadString(string s, ref int i)
        {
            StringBuilder sb = new StringBuilder();
            i++; // opening quote
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 <= s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            {
                                sb.Append((char)code);
                            }
                            i += 4;
                        }
                        break;
                    default: sb.Append(e); break;
                }
            }
            return sb.ToString();
        }

        private static void SkipContainer(string s, ref int i)
        {
            char open = s[i];
            char close = open == '{' ? '}' : ']';
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"') { ReadString(s, ref i); continue; }
                if (c == open) depth++;
                else if (c == close)
                {
                    depth--;
                    i++;
                    if (depth == 0) return;
                    continue;
                }
                i++;
            }
        }
    }

    internal sealed class HostState
    {
        public string state = "not-installed";
        public string programDir = "";
        public string userDir = "";
        public string version = "";
        public string detail = "";
        public string payloadDir = "";
        public bool tsfRegistered;
        public bool serverRunning;
        public bool hasCore;
        public bool hasUserData;
        public bool hasBuild;
        public int customYamlCount;
        public long wordDbBytes;

        public string ToJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"state\":").Append(JsonUtil.Str(state));
            sb.Append(",\"programDir\":").Append(JsonUtil.Str(programDir));
            sb.Append(",\"userDir\":").Append(JsonUtil.Str(userDir));
            sb.Append(",\"version\":").Append(JsonUtil.Str(version));
            sb.Append(",\"detail\":").Append(JsonUtil.Str(detail));
            sb.Append(",\"payloadDir\":").Append(JsonUtil.Str(payloadDir));
            sb.Append(",\"tsfRegistered\":").Append(JsonUtil.Bool(tsfRegistered));
            sb.Append(",\"serverRunning\":").Append(JsonUtil.Bool(serverRunning));
            sb.Append(",\"hasCore\":").Append(JsonUtil.Bool(hasCore));
            sb.Append(",\"hasUserData\":").Append(JsonUtil.Bool(hasUserData));
            sb.Append(",\"hasBuild\":").Append(JsonUtil.Bool(hasBuild));
            sb.Append(",\"customYamlCount\":").Append(JsonUtil.Num(customYamlCount));
            sb.Append(",\"wordDbBytes\":").Append(JsonUtil.Num(wordDbBytes));
            sb.Append('}');
            return sb.ToString();
        }
    }

    internal sealed class HostService
    {
        public const string DefaultProgramDir = @"C:\Program Files\WinkyIME";
        private const string RegUser = @"Software\WinkyIME";
        private const string RegMachine = @"SOFTWARE\WOW6432Node\WinkyIME";
        private const string RegUninstall = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\WinkyIME";
        private const string RegRun = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string RegRunName = "WinkyIME";
        private const string RegTsfClsid = @"{A3F4CDED-B1E9-41EE-9CA6-7B4D0DE6CB0A}";
        private const string RegTsfTip = @"SOFTWARE\Microsoft\CTF\TIP\{A3F4CDED-B1E9-41EE-9CA6-7B4D0DE6CB0A}";
        private const string RepoUrl = "https://github.com/WinkyRains/WinkyIME";
        private const string FallbackVersion = "1.0.1";

        private readonly Action<string> _post;
        private readonly string _payloadOverride;
        private readonly object _deployLock = new object();
        private Timer _deployTimer;
        private bool _deployRunning;
        private bool _deployAgain;
        private string _deployProgramDir;

        public HostService(Action<string> post, string payloadOverride)
        {
            _post = post;
            _payloadOverride = payloadOverride;
        }

        /* ------------------------------------------------------------------ */
        /*  Paths                                                              */
        /* ------------------------------------------------------------------ */

        public static string DefaultUserDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinkyIME");
            }
        }

        public static string BackupRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WinkyIME", "backup");
            }
        }

        public static string ResolveProgramDir()
        {
            string p = ReadReg(RegistryHive.CurrentUser, RegUser, "WeaselRoot");
            if (string.IsNullOrEmpty(p)) p = ReadReg(RegistryHive.LocalMachine, RegMachine, "WeaselRoot");
            if (string.IsNullOrEmpty(p)) p = ReadReg(RegistryHive.LocalMachine, RegMachine, "InstallDir");
            return string.IsNullOrEmpty(p) ? DefaultProgramDir : p;
        }

        public string ResolveUserDir()
        {
            string p = ReadReg(RegistryHive.CurrentUser, RegUser, "RimeUserDir");
            return string.IsNullOrEmpty(p) ? DefaultUserDir : p;
        }

        public string ResolvePayloadDir()
        {
            return ResolvePayloadDir(_payloadOverride, AppDomain.CurrentDomain.BaseDirectory);
        }

        /// <summary>Finds the install payload: an explicit folder, next to the exe, or in the repo tree.</summary>
        public static string ResolvePayloadDir(string overrideDir, string baseDir)
        {
            if (!string.IsNullOrEmpty(overrideDir) &&
                Directory.Exists(Path.Combine(overrideDir, "program")))
            {
                return Path.GetFullPath(overrideDir);
            }
            string[] candidates = new string[]
            {
                Path.Combine(baseDir, "payload"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "dist", "payload")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "dist", "payload")),
            };
            foreach (string c in candidates)
            {
                if (Directory.Exists(Path.Combine(c, "program"))) return Path.GetFullPath(c);
            }
            return null;
        }

        /* ------------------------------------------------------------------ */
        /*  Dispatch                                                           */
        /* ------------------------------------------------------------------ */

        public void Handle(Dictionary<string, string> msg)
        {
            string cmd = Get(msg, "cmd", "");
            switch (cmd)
            {
                case "probe":
                    ThreadPool.QueueUserWorkItem(delegate { ReplyOk(Get(msg, "id", ""), Probe().ToJson()); });
                    break;
                case "install":
                    ThreadPool.QueueUserWorkItem(delegate { RunInstall(msg); });
                    break;
                case "uninstall":
                    ThreadPool.QueueUserWorkItem(delegate { RunUninstall(msg); });
                    break;
                case "config:read":
                    ThreadPool.QueueUserWorkItem(delegate { RunReadConfig(msg); });
                    break;
                case "config:save":
                    ThreadPool.QueueUserWorkItem(delegate { RunSaveConfig(msg); });
                    break;
                case "deploy:now":
                    ThreadPool.QueueUserWorkItem(delegate { ScheduleDeploy(ResolveProgramDir(), 30); });
                    break;
                case "open:settings":
                    ThreadPool.QueueUserWorkItem(delegate { RunOpenSettings(msg); });
                    break;
                default:
                    ReplyErr(Get(msg, "id", ""), "未知命令：" + cmd);
                    break;
            }
        }

        /* ------------------------------------------------------------------ */
        /*  Probe                                                              */
        /* ------------------------------------------------------------------ */

        public HostState Probe()
        {
            HostState s = new HostState();
            s.programDir = ResolveProgramDir();
            s.userDir = ResolveUserDir();
            s.payloadDir = ResolvePayloadDir() ?? "";

            s.hasCore = File.Exists(Path.Combine(s.programDir, "WeaselServer.exe"))
                        && File.Exists(Path.Combine(s.programDir, "WeaselDeployer.exe"))
                        && File.Exists(Path.Combine(s.programDir, "weasel.dll"));
            s.tsfRegistered = RegistryKeyExists(RegistryHive.LocalMachine, RegTsfTip + "\\LanguageProfile")
                              && RegistryKeyExists(RegistryHive.LocalMachine, @"SOFTWARE\Classes\CLSID\" + RegTsfClsid);
            s.serverRunning = Process.GetProcessesByName("WeaselServer").Length > 0;
            s.hasBuild = Directory.Exists(Path.Combine(s.userDir, "build"));

            try
            {
                if (Directory.Exists(s.userDir))
                {
                    s.customYamlCount = Directory.GetFiles(s.userDir, "*.custom.yaml").Length;
                    string[] dbs = Directory.GetDirectories(s.userDir, "*.userdb");
                    long bytes = 0;
                    foreach (string d in dbs)
                    {
                        try
                        {
                            foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                            {
                                bytes += new FileInfo(f).Length;
                            }
                        }
                        catch { }
                    }
                    s.wordDbBytes = bytes;
                }
            }
            catch { }

            s.hasUserData = s.customYamlCount > 0;
            s.version = ReadReg(RegistryHive.LocalMachine, RegUninstall, "DisplayVersion") ?? "";
            if (string.IsNullOrEmpty(s.version))
            {
                try
                {
                    string exe = Path.Combine(s.programDir, "WeaselServer.exe");
                    if (File.Exists(exe))
                    {
                        s.version = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
                    }
                }
                catch { }
            }
            if (string.IsNullOrEmpty(s.version)) s.version = FallbackVersion;

            bool dirExists = Directory.Exists(s.programDir);
            bool uninstallKey = RegistryKeyExists(RegistryHive.LocalMachine, RegUninstall);

            if (s.hasCore && s.hasUserData && s.tsfRegistered)
            {
                s.state = "installed";
                s.detail = "已安装，输入法已注册。";
            }
            else if (s.hasCore)
            {
                s.state = "incomplete";
                if (!s.tsfRegistered && !s.hasUserData) s.detail = "程序文件存在，但尚未注册输入法，也没有用户配置。";
                else if (!s.tsfRegistered) s.detail = "程序文件与用户配置存在，但输入法尚未注册到系统。";
                else s.detail = "程序文件已就位，但缺少用户配置。";
            }
            else if (dirExists || s.tsfRegistered || uninstallKey)
            {
                s.state = "broken";
                s.detail = "系统中仍有安装记录，但程序目录缺少关键文件，需要重新安装。";
            }
            else
            {
                s.state = "not-installed";
                s.detail = "";
            }
            return s;
        }

        /* ------------------------------------------------------------------ */
        /*  Install                                                            */
        /* ------------------------------------------------------------------ */

        private void RunInstall(Dictionary<string, string> msg)
        {
            string id = Get(msg, "id", "");
            try
            {
                string mode = Get(msg, "mode", "keep");
                string programDir = NormalizeDir(Get(msg, "programDir", DefaultProgramDir));
                string userDir = NormalizeDir(Get(msg, "userDir", DefaultUserDir));
                string importFrom = Get(msg, "importFrom", "");
                bool cleanDict = GetBool(msg, "cleanDict", false);
                bool cleanSync = GetBool(msg, "cleanSync", false);
                bool installFont = GetBool(msg, "installFont", true);

                if (string.IsNullOrEmpty(programDir)) throw new Exception("安装目录不能为空。");
                if (string.IsNullOrEmpty(userDir)) throw new Exception("用户数据目录不能为空。");
                if (mode != "keep" && mode != "clean" && mode != "import") mode = "keep";

                string payload = ResolvePayloadDir();
                if (payload == null) throw new Exception("找不到安装文件（payload 目录）。");

                Report("copy", 4, "准备安装", "正在停止正在运行的输入法进程…");
                KillInputMethod();

                // 1. program files
                Report("copy", 12, "复制程序文件", programDir);
                Directory.CreateDirectory(programDir);
                CopyTree(Path.Combine(payload, "program"), programDir);
                Report("copy", 28, "同步系统组件", "weasel.dll");
                SyncSystemDll(programDir, "weaselx64.dll", Path.Combine(Environment.SystemDirectory, "weasel.dll"));
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                SyncSystemDll(programDir, "weasel.dll", Path.Combine(win, "SysWOW64", "weasel.dll"));

                // 2. registry + TSF
                Report("register", 40, "注册输入法", "写入注册表");
                WriteRegistry(programDir, userDir);
                if (!RegistryKeyExists(RegistryHive.LocalMachine, RegTsfTip))
                {
                    Report("register", 46, "注册输入法", "WeaselSetup.exe /s");
                    RunSetup(programDir, "/s", 25000);
                    // WeaselSetup touches the same registry namespace; write our
                    // entries again so Run points at the tray host, not the server.
                    WriteRegistry(programDir, userDir);
                }

                // 3. user data
                Report("config", 58, "写入配置", "准备用户数据目录");
                Directory.CreateDirectory(userDir);
                string backupZip = null;
                if (mode == "clean")
                {
                    backupZip = BackupAndCleanUserDir(userDir, cleanDict, cleanSync);
                    Report("config", 62, "清除旧配置", Path.GetFileName(backupZip));
                }
                else if (mode == "import")
                {
                    int n = ImportUserDir(userDir, importFrom);
                    Report("config", 62, "导入已有配置", n + " 个文件");
                }
                InstallDefaults(userDir, payload, mode == "clean");
                if (installFont) InstallFonts(payload);
                if (mode == "keep" && File.Exists(Path.Combine(userDir, "installation.yaml")) == false)
                {
                    WriteInstallationYaml(userDir);
                }

                // 4. deploy
                Report("deploy", 74, "首次部署", "编译词库，通常需要一两秒…");
                DeployResult dr = RunDeploy(programDir, 120000);
                if (!dr.Ok) throw new Exception("部署失败：" + dr.Message);
                StartServer(programDir);
                StartTray(programDir);

                Report("done", 100, "安装完成", "");
                ReplyOk(id, Probe().ToJson());
            }
            catch (Exception ex)
            {
                Report("error", 0, "安装失败", ex.Message);
                ReplyErr(id, ex.Message);
            }
        }

        /* ------------------------------------------------------------------ */
        /*  Open the settings window in a new process                          */
        /* ------------------------------------------------------------------ */

        private void RunOpenSettings(Dictionary<string, string> msg)
        {
            string id = Get(msg, "id", "");
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--settings");
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(psi);
                ReplyOk(id, "{\"opened\":true}");
            }
            catch (Exception ex)
            {
                ReplyErr(id, ex.Message);
            }
        }

        /* ------------------------------------------------------------------ */
        /*  Uninstall                                                          */
        /* ------------------------------------------------------------------ */

        private void RunUninstall(Dictionary<string, string> msg)
        {
            string id = Get(msg, "id", "");
            try
            {
                bool removeData = GetBool(msg, "removeData", false);
                string programDir = NormalizeDir(Get(msg, "programDir", ResolveProgramDir()));
                string userDir = NormalizeDir(Get(msg, "userDir", ResolveUserDir()));

                Report("copy", 10, "停止服务", "");
                KillInputMethod();

                string setup = Path.Combine(programDir, "WeaselSetup.exe");
                if (File.Exists(setup))
                {
                    try { RunSetup(programDir, "/u", 8000); }
                    catch { }
                }

                Report("register", 35, "移除注册信息", "");
                DeleteRegTree(RegistryHive.CurrentUser, RegUser);
                DeleteRegTree(RegistryHive.LocalMachine, RegMachine);
                DeleteRegTree(RegistryHive.LocalMachine, RegUninstall);
                DeleteRegValue(RegistryHive.LocalMachine, RegRun, RegRunName);
                // WeaselSetup /u can return early or time out on a dialog; remove the
                // TSF language profile and COM registration directly as well so no
                // dead input method is left behind in Windows Settings.
                DeleteRegTree(RegistryHive.LocalMachine, RegTsfTip);
                DeleteRegTree(RegistryHive.LocalMachine, @"SOFTWARE\Classes\CLSID\" + RegTsfClsid);
                DeleteRegTree(RegistryHive.LocalMachine, @"SOFTWARE\Classes\WOW6432Node\CLSID\" + RegTsfClsid);

                Report("config", 60, "移除程序文件", programDir);
                if (Directory.Exists(programDir))
                {
                    try { Directory.Delete(programDir, true); }
                    catch (Exception ex) { throw new Exception("无法删除程序目录：" + ex.Message); }
                }
                if (removeData && Directory.Exists(userDir))
                {
                    try { Directory.Delete(userDir, true); }
                    catch (Exception ex) { throw new Exception("无法删除用户数据：" + ex.Message); }
                }

                Report("done", 100, "卸载完成", "");
                ReplyOk(id, Probe().ToJson());
            }
            catch (Exception ex)
            {
                Report("error", 0, "卸载失败", ex.Message);
                ReplyErr(id, ex.Message);
            }
        }

        /* ------------------------------------------------------------------ */
        /*  Config files + automatic deploy                                    */
        /* ------------------------------------------------------------------ */

        private void RunReadConfig(Dictionary<string, string> msg)
        {
            string id = Get(msg, "id", "");
            try
            {
                string name = SafeYamlName(Get(msg, "name", "weasel.custom.yaml"));
                string path = Path.Combine(ResolveUserDir(), name);
                if (!File.Exists(path))
                {
                    ReplyOk(id, "{\"exists\":false,\"content\":\"\"}");
                    return;
                }
                string text = File.ReadAllText(path, Encoding.UTF8);
                ReplyOk(id, "{\"exists\":true,\"content\":" + JsonUtil.Str(text) + "}");
            }
            catch (Exception ex)
            {
                ReplyErr(id, ex.Message);
            }
        }

        private void RunSaveConfig(Dictionary<string, string> msg)
        {
            string id = Get(msg, "id", "");
            try
            {
                string name = SafeYamlName(Get(msg, "name", "weasel.custom.yaml"));
                string userDir = ResolveUserDir();
                Directory.CreateDirectory(userDir);
                string path = Path.Combine(userDir, name);
                string content = Get(msg, "content", "");
                File.WriteAllText(path, content, new UTF8Encoding(false));
                ScheduleDeploy(ResolveProgramDir(), 180);
                ReplyOk(id, "{\"path\":" + JsonUtil.Str(path) + "}");
            }
            catch (Exception ex)
            {
                ReplyErr(id, ex.Message);
            }
        }

        private void ScheduleDeploy(string programDir, int delayMs)
        {
            lock (_deployLock)
            {
                _deployProgramDir = programDir;
                if (_deployTimer == null)
                {
                    _deployTimer = new Timer(DeployTick, null, Timeout.Infinite, Timeout.Infinite);
                }
                _deployTimer.Change(delayMs, Timeout.Infinite);
            }
        }

        private void DeployTick(object state)
        {
            string dir;
            lock (_deployLock)
            {
                if (_deployRunning)
                {
                    _deployAgain = true;
                    return;
                }
                _deployRunning = true;
                dir = _deployProgramDir;
            }
            DeployResult r = new DeployResult();
            try
            {
                r = RunDeploy(dir, 30000);
            }
            finally
            {
                bool again;
                lock (_deployLock)
                {
                    _deployRunning = false;
                    again = _deployAgain;
                    _deployAgain = false;
                }
                _post("{\"type\":\"deploy\",\"ok\":" + JsonUtil.Bool(r.Ok) +
                      ",\"ms\":" + JsonUtil.Num(r.Ms) +
                      ",\"message\":" + JsonUtil.Str(r.Message) + "}");
                if (again)
                {
                    string d2;
                    lock (_deployLock) { d2 = _deployProgramDir; }
                    ScheduleDeploy(d2, 60);
                }
            }
        }

        /* ------------------------------------------------------------------ */
        /*  Helpers: process / files                                           */
        /* ------------------------------------------------------------------ */

        private static string NormalizeDir(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            p = p.Trim().Trim('"');
            if (p.Length > 3) p = p.TrimEnd('\\');
            return p;
        }

        private static string SafeYamlName(string name)
        {
            if (string.IsNullOrEmpty(name)) throw new Exception("配置文件名不能为空。");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.IndexOf('\\') >= 0 || name.IndexOf('/') >= 0)
            {
                throw new Exception("非法的配置文件名。");
            }
            if (!name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("只允许写入 .yaml 配置。");
            }
            return name;
        }

        private static void KillInputMethod()
        {
            string[] names = new string[] { "WeaselServer", "WeaselDeployer" };
            foreach (string n in names)
            {
                Process[] procs = Process.GetProcessesByName(n);
                foreach (Process p in procs)
                {
                    try
                    {
                        p.Kill();
                        p.WaitForExit(2000);
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            // Close the tray host and any other client windows; keep this process.
            int self = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcessesByName("WinkyIME"))
            {
                if (p.Id == self)
                {
                    p.Dispose();
                    continue;
                }
                try
                {
                    p.Kill();
                    p.WaitForExit(2000);
                }
                catch { }
                finally { p.Dispose(); }
            }
            Thread.Sleep(350);
        }

        private static void StartServer(string programDir)
        {
            string exe = Path.Combine(programDir, "WeaselServer.exe");
            if (!File.Exists(exe)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = programDir;
                Process.Start(psi);
            }
            catch { }
        }

        private static void StartTray(string programDir)
        {
            string exe = Path.Combine(programDir, "WinkyIME.exe");
            if (!File.Exists(exe)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--tray");
                psi.UseShellExecute = false;
                psi.WorkingDirectory = programDir;
                Process.Start(psi);
            }
            catch { }
        }

        private static void CopyTree(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            }
            foreach (string d in Directory.GetDirectories(src))
            {
                CopyTree(d, Path.Combine(dst, Path.GetFileName(d)));
            }
        }

        private static void DeleteDirSafe(string dir)
        {
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        private static string Sha256(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static void SyncSystemDll(string programDir, string sourceName, string target)
        {
            string src = Path.Combine(programDir, sourceName);
            if (!File.Exists(src) || !Directory.Exists(Path.GetDirectoryName(target))) return;
            try
            {
                if (File.Exists(target) &&
                    string.Equals(Sha256(target), Sha256(src), StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            catch { }
            try
            {
                if (File.Exists(target))
                {
                    string old = target + ".winky-old-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    File.Move(target, old);
                }
                File.Copy(src, target, true);
            }
            catch { }
        }

        private static void InstallDefaults(string userDir, string payload, bool overwrite)
        {
            string cfgSrc = Path.Combine(payload, "config");
            if (Directory.Exists(cfgSrc))
            {
                foreach (string f in Directory.GetFiles(cfgSrc, "*.yaml"))
                {
                    string dst = Path.Combine(userDir, Path.GetFileName(f));
                    if (overwrite || !File.Exists(dst)) File.Copy(f, dst, true);
                }
            }
            string icoSrc = Path.Combine(payload, "icons");
            if (Directory.Exists(icoSrc))
            {
                string icoDst = Path.Combine(userDir, "icons");
                Directory.CreateDirectory(icoDst);
                foreach (string f in Directory.GetFiles(icoDst, "*.ico"))
                {
                    if (!Path.GetFileName(f).StartsWith("winky-", StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
                foreach (string f in Directory.GetFiles(icoSrc, "*.ico"))
                {
                    File.Copy(f, Path.Combine(icoDst, Path.GetFileName(f)), true);
                }
            }
        }

        private static string BackupAndCleanUserDir(string userDir, bool cleanDict, bool cleanSync)
        {
            Directory.CreateDirectory(BackupRoot);
            string zip = Path.Combine(BackupRoot, "config-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            ZipFile.CreateFromDirectory(userDir, zip, CompressionLevel.Optimal, false);

            foreach (string f in Directory.GetFiles(userDir))
            {
                string name = Path.GetFileName(f).ToLowerInvariant();
                if (name == "installation.yaml") continue;
                string ext = Path.GetExtension(name);
                if (ext == ".yaml" || ext == ".yml") File.Delete(f);
            }
            DeleteDirSafe(Path.Combine(userDir, "build"));
            if (cleanSync) DeleteDirSafe(Path.Combine(userDir, "sync"));
            if (cleanDict)
            {
                foreach (string d in Directory.GetDirectories(userDir, "*.userdb")) DeleteDirSafe(d);
                foreach (string f in Directory.GetFiles(userDir, "*.userdb.txt")) { try { File.Delete(f); } catch { } }
            }
            return zip;
        }

        private static int ImportUserDir(string userDir, string importFrom)
        {
            if (string.IsNullOrEmpty(importFrom) || !Directory.Exists(importFrom))
                throw new Exception("找不到要导入的配置目录：" + importFrom);
            string src = Path.GetFullPath(importFrom).TrimEnd('\\');
            string dstRoot = Path.GetFullPath(userDir).TrimEnd('\\');
            if (string.Equals(src, dstRoot, StringComparison.OrdinalIgnoreCase)) return 0;

            int count = 0;
            foreach (string f in Directory.GetFiles(src, "*.yaml", SearchOption.AllDirectories))
            {
                string rel = f.Substring(src.Length).TrimStart('\\');
                string relLower = rel.ToLowerInvariant();
                if (relLower.StartsWith("build\\")) continue;
                if (relLower == "installation.yaml" || relLower == "user.yaml") continue;
                string dst = Path.Combine(dstRoot, rel);
                string dir = Path.GetDirectoryName(dst);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.Copy(f, dst, true);
                count++;
            }
            string icoSrc = Path.Combine(src, "icons");
            if (Directory.Exists(icoSrc))
            {
                string icoDst = Path.Combine(dstRoot, "icons");
                Directory.CreateDirectory(icoDst);
                foreach (string f in Directory.GetFiles(icoSrc, "*.ico"))
                {
                    File.Copy(f, Path.Combine(icoDst, Path.GetFileName(f)), true);
                    count++;
                }
            }
            return count;
        }

        private static void WriteInstallationYaml(string userDir)
        {
            string path = Path.Combine(userDir, "installation.yaml");
            if (File.Exists(path)) return;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("distribution_code_name: Weasel");
            sb.AppendLine("distribution_name: WinkyIME");
            sb.AppendLine("distribution_version: 0.18.0");
            sb.AppendLine("install_time: \"" + DateTime.Now.ToString("ddd MMM dd HH:mm:ss yyyy", CultureInfo.InvariantCulture) + "\"");
            sb.AppendLine("installation_id: \"" + Guid.NewGuid().ToString() + "\"");
            sb.AppendLine("rime_version: 1.18.0");
            sb.AppendLine("sync_dir: '" + Path.Combine(userDir, "sync") + "'");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        /* ------------------------------------------------------------------ */
        /*  Helpers: fonts                                                     */
        /* ------------------------------------------------------------------ */

        private static readonly string[,] FontMap = new string[,]
        {
            { "MochiMono-Bold.otf", "Mochi Mono Bold (TrueType)" },
            { "MochiMono-Regular.otf", "Mochi Mono Regular (TrueType)" },
            { "MochiMonoLigature-Bold.otf", "Mochi Mono Ligature Bold (TrueType)" },
            { "MochiMonoLigature-Regular.otf", "Mochi Mono Ligature Regular (TrueType)" },
        };

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        private static void InstallFonts(string payload)
        {
            string fontSrc = Path.Combine(payload, "fonts");
            if (!Directory.Exists(fontSrc)) return;
            string fontDst = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "Windows", "Fonts");
            if (!Directory.Exists(fontDst)) Directory.CreateDirectory(fontDst);
            bool any = false;
            for (int i = 0; i < FontMap.GetLength(0); i++)
            {
                string file = FontMap[i, 0];
                string face = FontMap[i, 1];
                string src = Path.Combine(fontSrc, file);
                if (!File.Exists(src)) continue;
                string dst = Path.Combine(fontDst, file);
                try
                {
                    File.Copy(src, dst, true);
                    WriteReg(RegistryHive.CurrentUser, @"Software\Microsoft\Windows NT\CurrentVersion\Fonts", face, dst);
                    any = true;
                }
                catch { }
            }
            if (any)
            {
                IntPtr result;
                SendMessageTimeout(new IntPtr(0xFFFF), 0x001D, IntPtr.Zero, IntPtr.Zero, 0x0002, 1000, out result);
            }
        }

        /* ------------------------------------------------------------------ */
        /*  Helpers: registry                                                  */
        /* ------------------------------------------------------------------ */

        private static string ReadReg(RegistryHive hive, string sub, string name)
        {
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey k = root.OpenSubKey(sub))
                {
                    if (k == null) return null;
                    object v = k.GetValue(name);
                    return v == null ? null : v.ToString();
                }
            }
            catch { return null; }
        }

        private static void WriteReg(RegistryHive hive, string sub, string name, object value)
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (RegistryKey k = root.CreateSubKey(sub))
            {
                if (k != null) k.SetValue(name, value, RegistryValueKind.String);
            }
        }

        private static void WriteRegDword(RegistryHive hive, string sub, string name, int value)
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (RegistryKey k = root.CreateSubKey(sub))
            {
                if (k != null) k.SetValue(name, value, RegistryValueKind.DWord);
            }
        }

        private static bool RegistryKeyExists(RegistryHive hive, string sub)
        {
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey k = root.OpenSubKey(sub))
                {
                    return k != null;
                }
            }
            catch { return false; }
        }

        private static void DeleteRegTree(RegistryHive hive, string sub)
        {
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                {
                    root.DeleteSubKeyTree(sub, false);
                }
            }
            catch { }
        }

        private static void DeleteRegValue(RegistryHive hive, string sub, string name)
        {
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey k = root.OpenSubKey(sub, true))
                {
                    if (k != null) k.DeleteValue(name, false);
                }
            }
            catch { }
        }

        private void WriteRegistry(string programDir, string userDir)
        {
            WriteReg(RegistryHive.CurrentUser, RegUser, "RimeUserDir", userDir);
            WriteReg(RegistryHive.CurrentUser, RegUser, "WeaselRoot", programDir);

            WriteReg(RegistryHive.LocalMachine, RegMachine, "WeaselRoot", programDir);
            WriteReg(RegistryHive.LocalMachine, RegMachine, "InstallDir", programDir);
            WriteReg(RegistryHive.LocalMachine, RegMachine, "ServerExecutable", "WeaselServer.exe");

            string serverExe = Path.Combine(programDir, "WeaselServer.exe");
            string trayExe = Path.Combine(programDir, "WinkyIME.exe");
            string uninstallExe = Path.Combine(programDir, "uninstall.exe");
            // The tray host owns the notification-area icon and starts the engine,
            // so it is the autostart entry. Older installs without the client exe
            // fall back to starting the server directly.
            string runCommand = File.Exists(trayExe)
                ? "\"" + trayExe + "\" --tray"
                : "\"" + serverExe + "\"";
            WriteReg(RegistryHive.LocalMachine, RegRun, RegRunName, runCommand);

            WriteReg(RegistryHive.LocalMachine, RegUninstall, "DisplayName", "WinkyIME");
            WriteReg(RegistryHive.LocalMachine, RegUninstall, "DisplayVersion", FallbackVersion);
            WriteReg(RegistryHive.LocalMachine, RegUninstall, "Publisher", "WinkyRains");
            WriteReg(RegistryHive.LocalMachine, RegUninstall, "DisplayIcon", serverExe);
            // Apps & features opens our own wizard (installed state -> uninstall).
            string uninstallCommand = File.Exists(trayExe)
                ? "\"" + trayExe + "\" --setup"
                : "\"" + uninstallExe + "\"";
            WriteReg(RegistryHive.LocalMachine, RegUninstall, "UninstallString", uninstallCommand);
            WriteReg(RegistryHive.LocalMachine, RegUninstall, "InstallLocation", programDir);
            WriteReg(RegistryHive.LocalMachine, RegUninstall, "URLInfoAbout", RepoUrl);
            WriteReg(RegistryHive.LocalMachine, RegUninstall, "HelpLink", RepoUrl);
            WriteRegDword(RegistryHive.LocalMachine, RegUninstall, "NoModify", 1);
            WriteRegDword(RegistryHive.LocalMachine, RegUninstall, "NoRepair", 1);
        }

        /* ------------------------------------------------------------------ */
        /*  Helpers: process launch                                            */
        /* ------------------------------------------------------------------ */

        private static void RunSetup(string programDir, string args, int timeoutMs)
        {
            string setup = Path.Combine(programDir, "WeaselSetup.exe");
            if (!File.Exists(setup)) throw new Exception("找不到 WeaselSetup.exe");
            ProcessStartInfo psi = new ProcessStartInfo(setup, args);
            psi.UseShellExecute = false;
            psi.WorkingDirectory = programDir;
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    throw new Exception("WeaselSetup 超时");
                }
                if (p.ExitCode != 0) throw new Exception("WeaselSetup 失败（退出码 " + p.ExitCode + "）");
            }
        }

        public sealed class DeployResult
        {
            public bool Ok;
            public long Ms;
            public string Message = "";
        }

        public static DeployResult RunDeploy(string programDir, int timeoutMs)
        {
            DeployResult r = new DeployResult();
            string deployer = Path.Combine(programDir, "WeaselDeployer.exe");
            if (!File.Exists(deployer))
            {
                r.Ok = false;
                r.Message = "找不到 WeaselDeployer.exe";
                return r;
            }
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(deployer, "/deploy");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WorkingDirectory = programDir;
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        r.Ok = false;
                        r.Message = "部署超时";
                    }
                    else if (p.ExitCode != 0)
                    {
                        r.Ok = false;
                        r.Message = "退出码 " + p.ExitCode;
                    }
                    else
                    {
                        r.Ok = true;
                    }
                }
            }
            catch (Exception ex)
            {
                r.Ok = false;
                r.Message = ex.Message;
            }
            sw.Stop();
            r.Ms = sw.ElapsedMilliseconds;
            return r;
        }

        /* ------------------------------------------------------------------ */
        /*  Messages                                                           */
        /* ------------------------------------------------------------------ */

        private void Report(string stage, int percent, string label, string detail)
        {
            _post("{\"type\":\"progress\",\"stage\":" + JsonUtil.Str(stage) +
                  ",\"percent\":" + JsonUtil.Num(percent) +
                  ",\"label\":" + JsonUtil.Str(label) +
                  ",\"detail\":" + JsonUtil.Str(detail) + "}");
        }

        public void ReplyOk(string id, string dataJson)
        {
            _post("{\"type\":\"reply\",\"id\":" + JsonUtil.Str(id) + ",\"ok\":true,\"data\":" + dataJson + "}");
        }

        private void ReplyErr(string id, string message)
        {
            _post("{\"type\":\"reply\",\"id\":" + JsonUtil.Str(id) + ",\"ok\":false,\"error\":" +
                  JsonUtil.Str(message) + "}");
        }

        public void ReplyCancel(string id)
        {
            ReplyOk(id, "{\"cancelled\":true}");
        }

        private static string Get(Dictionary<string, string> m, string key, string fallback)
        {
            string v;
            if (m.TryGetValue(key, out v)) return v;
            return fallback;
        }

        private static bool GetBool(Dictionary<string, string> m, string key, bool fallback)
        {
            string v;
            if (!m.TryGetValue(key, out v)) return fallback;
            if (string.IsNullOrEmpty(v)) return fallback;
            return v == "true" || v == "1";
        }
    }
}
