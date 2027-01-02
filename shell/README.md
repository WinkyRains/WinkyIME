# WinkyIME 客户端外壳（`shell/`）

把 `client/dist` 装进真实 Windows 窗口的极小外壳：WinForms + WebView2，用系统自带的 .NET Framework 4.x 编译器（`csc.exe`）编译，无 .NET SDK 依赖。

## 运行

```powershell
shell\build\WinkyIME.exe --setup        # 安装引导（720 × 480）
shell\build\WinkyIME.exe --settings     # 设置中心（960 × 620）
```

| 参数 | 说明 |
| --- | --- |
| `--setup` / `--install` | 以安装引导模式启动（默认） |
| `--settings` | 以设置中心模式启动 |
| `--mode setup\|settings\|installed` | 显式指定模式（`installed` 用于查看「已安装」状态） |
| `--page theme\|shortcuts\|about` | 设置中心直达某个页面 |
| `--step welcome\|license\|...` | 安装向导直达某个步骤 |
| `--web <目录>` | 指定前端静态目录（默认 `exe 同级 web\`，再退到 `client\dist`） |
| `--payload <目录>` | 指定安装源目录（默认 `exe 同级 payload\`，再退到 `dist\payload`） |
| `--dev` | 加载 `http://localhost:5173/`（配合 `cd client && npm run dev`） |
| `--dev-url <url>` | 自定义 dev 地址 |
| `--devtools-port <端口>` | 打开 WebView2 远程调试端口（排查用） |

## 构建

```powershell
powershell -ExecutionPolicy Bypass -File shell\build.ps1
```

1. `shell\lib\` 缺少 WebView2 SDK 时，自动从 NuGet 下载 `Microsoft.Web.WebView2 1.0.4402.50`，取出 `Core` / `WinForms` / `WebView2Loader.dll`（x64）。
2. 在 `client/` 里执行 `npm run build`（`-SkipWeb` 可跳过、复用现有 `client/dist`）。
3. 用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` 编译 `src\Shell.cs`、`src\Host.cs` 与 `src\Tray.cs`，嵌入 `src\app.manifest`（PerMonitorV2 DPI）与 `icons\winky-tray.ico`。
4. 产物落到 `shell\build\`：`WinkyIME.exe` + 3 个运行时 DLL + `web\`。
5. 单文件安装器由 `scripts\build-setup.py` 生成：它编译 `src\SetupStub.cs` 为自解压 stub，再把 `dist\payload\` 的 zip 拼到 stub 尾部，输出 `dist\WinkyIME-v<版本>-Setup.exe`。

依赖：WebView2 Runtime（Win11 自带，Win10 需安装）；不需要 .NET SDK 或 Visual Studio。

## 窗口与桥接

- 无边框窗口，尺寸按 720 × 480 / 960 × 620 的逻辑像素随 DPI 缩放；Windows 11 上启用系统圆角（`DwmSetWindowAttribute` 33）。
- 前端页面通过 `window.chrome.webview.postMessage` 发给外壳：
  - `win:minimize` → 最小化
  - `win:close` → 关闭
  - `win:drag` → 接管拖动（在向导 `.win-head` 或设置中心 `.side-brand` 上按下左键时触发）
  - JSON 字符串（`{cmd, id, ...}`）→ 交给 `HostService` 处理，回包为 `{type:"reply", id, ok, data|error}`
- 外壳把页面以虚拟主机 `https://winky.local/` 提供，外链（`http/https`）一律交给系统默认浏览器打开。
- 前端通过 `window.chrome.webview` 是否存在判断“在壳里”：在壳里给 `<html>` 加 `shell` 类，隐藏原型切换条、铺满窗口并渲染 `WindowChrome.vue`。
- WebView2 用户数据放在 `%LOCALAPPDATA%\WinkyIME\WebView2`，不写安装目录。
- `--setup` 以非管理员启动时会用 `runas` 重新拉起自己（安装要写 `Program Files` 与 `HKLM`）。

## 主机服务（`src/Host.cs`）

| 命令 | 参数 | 作用 |
| --- | --- | --- |
| `probe` | — | 探测安装状态：`installed` / `incomplete` / `broken` / `not-installed`，附程序目录、用户目录、版本、TSF 注册、配置数、词库大小 |
| `install` | `mode`（`keep` / `clean` / `import`）、`programDir`、`userDir`、`importFrom`、`cleanDict`、`cleanSync`、`installFont` | 停进程 → 复制程序文件 → 同步系统 `weasel.dll` → 写注册表（`HKLM\SOFTWARE\WOW6432Node\WinkyIME`、`Run`、卸载项、`HKCU\Software\WinkyIME`）→ 缺 TSF 时跑 `WeaselSetup.exe /s` → 处理用户数据 → 部署 → 启动服务 |
| `uninstall` | `removeData`、`programDir`、`userDir` | 停进程 → `WeaselSetup.exe /u` 并兜底清理 TSF TIP / CLSID → 删注册表与程序目录 → 可选删用户数据 |
| `config:read` | `name` | 读取用户目录下的 yaml（仅接受纯文件名 `.yaml`） |
| `config:save` | `name`、`content` | 写入用户目录 yaml，并安排 180 ms 防抖的静默部署 |
| `deploy:now` | — | 立即触发一次部署 |
| `open:settings` | — | 新开一个 `WinkyIME.exe --settings` 进程 |
| `pick:folder` | — | 由 `ShellForm` 弹出目录选择框，回 `{path}` 或 `{cancelled:true}` |

主动推送：`{type:"progress", stage, percent, label, detail}`（stage：`copy` / `register` / `config` / `deploy` / `done` / `error`）与 `{type:"deploy", ok, ms, message}`。

用户数据三种模式：

- `keep`：只补缺失的默认配置，已有的 `*.custom.yaml` 与词库原样保留
- `clean`：先把整个用户目录打包为 `%LOCALAPPDATA%\WinkyIME\backup\config-<yyyyMMdd-HHmmss>.zip`，删除除 `installation.yaml` 外的 yaml 与 `build\`，再写入默认配置；`cleanDict` 额外清 `*.userdb`，`cleanSync` 额外清 `sync\`
- `import`：从 `importFrom` 递归复制 `*.yaml`（跳过 `build\`、`installation.yaml`、`user.yaml`）与 `icons\*.ico`，缺失的默认配置再补齐

## 托盘宿主（`src/Tray.cs`）

`WinkyIME.exe --tray` 是开机自启项（`HKLM\...\Run\WinkyIME`），单实例互斥体 `Local\WinkyIME.Tray`。

- 内核自带的两个通知区入口（`WeaselServer` 的托盘图标、TSF 语言栏的 `CLangBarItemButton`）都由 `scripts/patch-tray.py` 在二进制层面关掉，不再出现旧版一长串菜单。
- 右键菜单只有 WinkyIME 自己的入口：`设置中心(S)`（新开 `WinkyIME.exe --settings`）、`重新部署(R)`（后台静默部署 + 气泡提示）、`退出(Q)`（结束 `WeaselServer` 并退出宿主）；左键直接打开设置中心。
- 宿主启动时如果算法服务没在跑，会顺手拉起 `WeaselServer.exe`。
- 自启动排查日志：`%LOCALAPPDATA%\WinkyIME\tray.log`（记录启动时间、参数、互斥体竞争与未捕获异常）。

## 还没做

- 安装器正式打包（自解压或安装包，内置 `WinkyIME.exe --setup` 与 payload）
- 快捷键写入 `default.custom.yaml`
