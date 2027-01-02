<div align="center">

<img src="assets/winkyime-logo.png" width="96" alt="WinkyIME">

# WinkyIME

**基于 Weasel / Rime 的现代化轻量输入法。**
**启动即简体中文，毛玻璃候选窗，W 字标视觉体系，只保留用得上的东西。**

</div>

---

## v1.0.1 — 首个正式版

1. **启动默认简体中文** — 仅保留 `luna_pinyin`，简体输出，每页 10 个候选，去掉冗余方案与切换负担。
2. **毛玻璃候选窗** — 半透明磨砂背景、圆角与柔和阴影、等宽字体、横排候选，重新调整配色与间距。
3. **内核品牌与图标统一** — 通过 `scripts/rebrand-binaries.py` 把已安装内核二进制（资源、对话框、字符串表、编译期宽字符串）与 TSF 显示名中的旧品牌名全部替换为 `WinkyIME`；`scripts/embed-icons.py` 再把 W 图标写进 `weasel.dll` / `WeaselServer.exe` 等文件的资源组（100–103、106–107），并同步替换系统真正加载的 `System32\weasel.dll` 与 `SysWOW64\weasel.dll`。鼠标悬停、帮助信息与任务栏输入指示器统一显示 WinkyIME 的名称与新图标。
4. **安装引导与设置中心** — Vue 3 界面 + WebView2 外壳：向导负责安装、重装（保留 / 清除 / 导入）、卸载与四态检测；设置中心提供主题、快捷键、关于三页，改配置自动静默部署。
5. **托盘只留自己的入口** — `scripts/patch-tray.py` 关掉内核自带的引擎托盘与 TSF 语言栏按钮，托盘改由 `WinkyIME.exe --tray` 接管，右键只有 **设置中心 / 重新部署 / 退出**。

![候选窗预览](assets/candidate-window.svg)

## 图标体系

以 [WinkyIMELogo.png](assets/winkyime-logo.png) 的 W 字标为母题，底色铺满 16 × 16（圆角 2.8），W 按 1.40 × 1.80 非等比拉伸、笔画单独固定为 1.45，既把方框撑满又在 16 px 下保住 ≥1 px 的笔画间隙；所有图标由 [scripts/build-icons.py](scripts/build-icons.py) 单一数据源生成，SVG 源文件与 Windows ICO 始终同源。中／西文靠**底色**区分，不靠 16 px 下看不清的小圆点：

| 状态 | SVG | 部署用 ICO |
| --- | --- | --- |
| 中文（铺满浅底 + 黑 W） | `assets/icons/zh.svg` | `icons/winky-zh.ico` |
| 西文（铺满蓝底 + 白 W） | `assets/icons/en.svg` | `icons/winky-en.ico` |
| 全角 / 半角（W 下方蓝条 / 灰条） | `assets/icons/full.svg`, `assets/icons/half.svg` | `icons/winky-full.ico`, `icons/winky-half.ico` |
| 大写锁定（深色底 + 白色上箭头，无 W） | `assets/icons/caps.svg` | `icons/winky-caps.ico` |
| 应用 / 托盘图标（与中文一致） | `assets/icons/tray.svg` | `icons/winky-tray.ico` |

> 大写锁定提示属于 Windows / TSF 系统级状态，Weasel 0.18 未开放该图标的配置键；`caps.svg` 采用深色底 + 白色箭头，与中文浅底 W、西文蓝底 W 三者轮廓与色彩均不撞。

图标资源同时嵌入各二进制的 `RT_GROUP_ICON`（`weasel.dll`：100=中文、101=西文、102=中文、103=reload；`WeaselServer.exe` 另含 106=全角、107=半角），因为 Windows 任务栏输入指示器读取的是系统目录那份 DLL 的内嵌图标，不是 `icons/*.ico`。

改动图标只需编辑 `scripts/build-icons.py` 中的几何定义，再执行：

```bash
python scripts/build-icons.py
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\deploy.ps1 -RefreshShell
```

`-RefreshShell` 会重启 `explorer.exe` 以清除 Windows 对语言栏图标的缓存。

## 客户端：`client/` + `shell/`

`client/` 是安装引导与设置中心的界面（Vue 3 + Vite + TypeScript，纯手写 CSS），`shell/` 是把它装进真实窗口并负责系统操作的外壳：`Shell.cs` 管窗口、DPI、圆角与桥接，`Host.cs` 管安装检测、重装/卸载、配置写入与部署。

- **安装引导**：欢迎 → 许可协议 → 安装位置 → 选项 → 进度 → 完成；启动即探测本机状态，按未安装 / 已安装 / 安装不完整 / 需要修复给出对应入口，进度由真实安装事件驱动
  - 重装三选一：**保留现有配置**（只覆盖程序文件）、**清除旧配置**（先打包 `%LOCALAPPDATA%\WinkyIME\backup\config-<时间>.zip` 再恢复默认，可选是否清词库）、**导入已有配置**（复制 `*.yaml` 与图标，跳过 `build\`）
  - 卸载会停止服务、取消 TSF 注册、清理注册表与程序目录，可选是否同时删除用户数据
- **设置中心**：侧边导航只放 **主题**、**快捷键**、**关于** 三项，其余栏目暂时隐藏
  - 主题：磨砂 / 纯白 / 墨黑三套配色 + 实时候选窗预览（字号、圆角、阴影、不透明度、横竖排、行内编码、字体）；改动经防抖写入 `weasel.custom.yaml`，随后静默执行 `WeaselDeployer.exe /deploy`，约 1 秒生效，不需要手动重新部署
  - 快捷键：键帽展示与真实按键录制
  - 关于：版本、GPL-3.0、开源组件与仓库链接
- **外壳**（`shell/`）：无边框 + Win11 圆角窗口，右上角自绘最小化 / 关闭，按住向导头部或设置中心品牌区可拖动；界面在壳内铺满窗口，原型切换条自动隐藏；`--setup` 未提权时自动请求 UAC

### 运行外壳

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-payload.ps1  # 组装安装源 dist\payload
powershell -ExecutionPolicy Bypass -File shell\build.ps1            # 构建 client/dist 并编译外壳
shell\build\WinkyIME.exe --setup                                    # 安装引导（720 × 480）
shell\build\WinkyIME.exe --settings                                 # 设置中心（960 × 620）
python scripts\build-setup.py                                       # 打单文件安装器 dist\WinkyIME-v1.0.1-Setup.exe
```

- 安装器是自解压 exe：脚本把 `dist\payload\` 压成 zip，与 `shell\src\SetupStub.cs` 编译出的 stub 拼成一个文件；运行时解压到 `%TEMP%\WinkyIME\bundle` 并拉起 `program\WinkyIME.exe --setup --payload <bundle>`

- 安装/重装/修复从安装源读取文件：`scripts\build-payload.ps1` 把当前已安装目录、`config\`、`icons\` 与 Mochi Mono 字体组装到 `dist\payload\`，`--payload <目录>` 可改指定位置
- `--dev` 配合 `cd client && npm run dev` 实时改界面；`--page theme|shortcuts|about`、`--step <步骤>` 直达某个状态；`--web <目录>` 指定前端目录
- 产物在 `shell\build\`：`WinkyIME.exe` + 3 个 WebView2 运行时文件 + `web\`，总计约 1.2 MB
- 首次构建自动从 NuGet 拉取 Microsoft.Web.WebView2 1.0.4402.50 到 `shell\lib\`；运行需要 WebView2 Runtime（Win11 自带，Win10 需安装）

### 浏览器里预览界面

`cd client && npm install && npm run dev`，或用 `?mode=setup|installed|settings`、`?step=`、`?page=` 直达某个状态（浏览器里保留切换条与灰底舞台，不执行真实安装与写入）。

详见 [client/README.md](client/README.md) 与 [shell/README.md](shell/README.md)。

## 改了什么

| 文件 | 作用 |
| --- | --- |
| `config/default.custom.yaml` | 只保留 `luna_pinyin`，每页 10 候选 |
| `config/luna_pinyin.custom.yaml` | 默认简体中文、中／西文切换、简化字过滤、状态图标映射 |
| `config/weasel.custom.yaml` | `mac_vibrancy` 毛玻璃主题、字体、候选窗布局、精简通知 |
| `assets/` | W 字标与图标 SVG 源文件 |
| `icons/` | 编译后的 16 / 24 / 32 / 48 / 64 px 多尺寸 ICO（应用图标含 128 / 256 px） |
| `scripts/build-icons.py` | SVG + ICO 同源生成器（纯标准库） |
| `scripts/rebrand-binaries.py` | 通过 Windows 资源接口 + `.winky` 节替换已安装内核中的旧品牌字符串，并把注册表键名与默认目录迁到 `Software\WinkyIME` / `%AppData%\WinkyIME` |
| `scripts/embed-icons.py` | 把 W 图标写入 `RT_ICON` / `RT_GROUP_ICON` 资源组，覆盖内嵌的旧图标 |
| `scripts/patch-tray.py` | 给已安装内核打 5 处固定字节补丁，关掉 Weasel 自带的引擎托盘图标与 TSF 语言栏托盘按钮；托盘改由 `WinkyIME.exe --tray` 接管，菜单只有 设置中心 / 重新部署 / 退出（幂等，内核版本不匹配时拒绝打补丁） |
| `scripts/deploy.ps1` | 同步配置与图标 → 从原始备份重建二进制（先嵌图标、后重品牌）→ 打托盘补丁 → 同步系统目录 DLL → 重新部署 → 重启服务 → 可选刷新 Shell |
| `scripts/build-payload.ps1` | 组装安装源 `dist\payload\`：程序文件 + 默认配置 + 图标 + Mochi Mono 字体 |
| `scripts/build-setup.py` | 编译自解压 stub（`shell\src\SetupStub.cs`）并与 payload zip 合并为 `dist\WinkyIME-v<版本>-Setup.exe` |
| `client/` | 安装引导与设置中心界面（Vue 3 + Vite + TS） |
| `shell/src/Shell.cs` | WebView2 外壳：无边框窗口、DPI、圆角、窗口控制、UAC 提权与前端桥接 |
| `shell/src/Host.cs` | 主机服务：安装状态探测、安装/重装/卸载、配置写入与防抖自动部署 |
| `shell/src/Tray.cs` | 托盘宿主（`--tray`）：自绘三项菜单、单实例、`WeaselServer` 拉起与自启日志 |
| `shell/build.ps1` | 构建 `client/dist` → 编译 `shell/build/WinkyIME.exe`（自动拉取 WebView2 SDK） |

主题采用 ARGB 配色，核心参数如下：

| 项目 | 值 |
| --- | --- |
| 磨砂背景 | `0xD9F5F5F7` |
| 拼音预编辑 | `0xFF44616B` |
| 候选文字 | `0xFF5C7B85` |
| 选中项 | `0xE6007AFF` / `0xFFFFFFFF` |
| 字体 | Mochi Mono Ligature Bold, Microsoft YaHei UI |
| 圆角 / 阴影 | `12 / 12` |

等宽字体使用 Mochi Mono / Mochi Mono Ligature（SIL OFL 1.1），随安装包附带，不纳入 Git 仓库。

## 使用

当前阶段基于 Weasel 0.18.0（内置 librime 1.18.0）：

1. 安装 [Weasel 0.18.0](https://github.com/rime/weasel/releases/tag/0.18.0)。
2. 将 `config/` 下的三个 `.yaml` 与 `icons/` 目录复制到用户数据目录（`%APPDATA%\WinkyIME`）。
3. 如需等宽字体效果，安装安装包附带的 Mochi Mono 字体。
4. `scripts/deploy.ps1 -RebrandBinaries` 会从 `%LOCALAPPDATA%\WinkyIME\backup\original\` 的原始副本重建六个二进制：先嵌图标、后重品牌（`.winky` 字面量节必须最后追加，否则资源更新会移动它导致崩溃），再把 `weaselx64.dll` / `weasel.dll` 同步为 `System32\weasel.dll` 与 `SysWOW64\weasel.dll`。程序目录默认 `C:\Program Files\WinkyIME`。
5. 本机路径匹配时直接运行 `scripts\deploy.ps1 -RebrandBinaries -RefreshShell` 一键生效。

### 目录与注册表

| 项目 | 路径 |
| --- | --- |
| 程序目录 | `C:\Program Files\WinkyIME` |
| 用户数据目录 | `%APPDATA%\WinkyIME` |
| 原始二进制备份 | `%LOCALAPPDATA%\WinkyIME\backup\original\` |
| 用户注册表 | `HKCU\Software\WinkyIME`（`RimeUserDir`） |
| 系统注册表 | `HKLM\SOFTWARE\WOW6432Node\WinkyIME`（`WeaselRoot` / `InstallDir`） |

## 开源与许可

| 组件 | 版本 | 来源 | 许可 |
| --- | --- | --- | --- |
| Weasel | 0.18.0 | [rime/weasel](https://github.com/rime/weasel) | GPL-3.0 |
| librime | 1.18.0 | [rime/librime](https://github.com/rime/librime) | GPL-3.0 |
| Mochi Mono | — | Google Fonts | SIL OFL 1.1 |

上述组件的源码可从各自仓库获取；WinkyIME 自身同样以 **GPL-3.0** 开源，详见 [LICENSE](LICENSE)。

## 接下来

- 打磨候选窗细节与输入手感，保持轻量化
- 安装器正式打包（自解压或安装包，内置 `WinkyIME.exe --setup` 与 payload）
- 快捷键写入 `default.custom.yaml`
- 开源后以 Issue 记录每一次调整

---

<p align="center">Made for personal comfort. Open-sourced under GPL-3.0.</p>
