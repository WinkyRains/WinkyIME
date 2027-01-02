# WinkyIME 客户端界面

安装引导与设置中心，Vue 3 + Vite + TypeScript，纯手写 CSS 设计变量，无 UI 库。
由 `../shell` 的 WebView2 外壳（`WinkyIME.exe`）加载。浏览器里直接打开时保留原型切换条与灰底舞台；在壳内自动铺满窗口、隐藏切换条，并显示右上角的窗口按钮。壳内通过 WebView2 消息与 `shell/src/Host.cs` 通信，安装检测、重装、卸载、配置写入与自动部署都是真实执行。

## 运行

```bash
cd client
npm install
npm run dev      # 开发（默认 http://localhost:5173）
npm run build    # 产出 dist/，用任意静态服务器托管
```

原型顶部有一条「界面原型」切换条，也可以在 URL 上直达某个状态：

| 参数 | 取值 | 说明 |
| --- | --- | --- |
| `mode` | `setup` / `installed` / `settings` | 全新安装引导 / 已安装状态 / 设置中心 |
| `step` | `welcome` `license` `location` `options` `reinstall` `progress` `done` `uninstall` `failed` | 安装向导的步骤 |
| `page` | `theme` `shortcuts` `about` | 设置中心的页面 |

例：`/?mode=settings&page=theme`、`/?mode=installed`、`/?mode=setup&step=license`。

## 在 Windows 窗口里运行（壳）

```powershell
cd ..
powershell -ExecutionPolicy Bypass -File shell\build.ps1
shell\build\WinkyIME.exe --settings     # 设置中心 960×620
shell\build\WinkyIME.exe --setup        # 安装引导 720×480
```

开发时边改边看：终端 A `npm run dev`，终端 B `shell\build\WinkyIME.exe --settings --dev`。

## 目录

```
client/
  src/
    App.vue                      原型切换条与三个模式入口（壳内隐藏切换条）
    shell.ts                     壳桥接：inShell 检测、postToShell、call() 请求/响应、onHostEvent 订阅
    style.css                    设计令牌：配色、按钮、输入、键帽、开关、滑块
    components/
      WMark.vue                  W 字标（tile / invert / plain 三种）
      Segmented.vue              分段选择（横排/竖排等）
      WindowChrome.vue           壳内自绘窗口按钮（最小化 / 关闭）与拖动区域
    views/
      SetupWizard.vue            安装引导 720×480
      SettingsApp.vue            设置中心外壳 960×620（侧边导航仅 主题 / 快捷键 / 关于）
      settings/
        ThemePage.vue            主题：三套配色 + 实时候选窗预览 + 候选窗参数 + 字体
        ShortcutsPage.vue        快捷键：键帽显示 + 按键录制
        AboutPage.vue            关于：版本、许可、开源组件、仓库链接
```

## 视觉基线

- 白底 `#FFFFFF`、浅面 `#F7F7F8`、正文 `#0A0A0A`、三级灰文字、边框 `#EAEAEC`
- 强调色沿用候选窗选中项蓝 `#007AFF`；主按钮黑底白字
- 字体：`Microsoft YaHei UI`（界面）/ `Mochi Mono Ligature`（键帽、路径、数值）
- 圆角：控件 6–10，卡片 14，窗口 14
- 唯一语言：简体中文

## 哪些是真实交互，哪些还没接

| 部分 | 状态 |
| --- | --- |
| 向导步骤切换、许可勾选、字体开关、卸载确认 | 真实前端状态机 |
| 欢迎页安装状态 | 壳内调 `probe`：未安装 / 已安装 / 安装不完整 / 需要修复 四态，按真实结果显示按钮与信息 |
| 重新安装（保留 / 清除 / 导入） | 壳内调 `install`，进度由 `progress` 事件驱动；浏览器预览仍走模拟动画 |
| 卸载 | 壳内调 `uninstall`，可勾选是否删除用户数据 |
| 主题：配色、横竖排、字号/圆角/阴影/不透明度、行内编码、字体 | 真实驱动候选窗预览；壳内改动防抖 450 ms 后写 `weasel.custom.yaml`，宿主防抖 180 ms 后静默部署，完成后显示「已生效 · 0.9s」；打开时从配置顶部的 `# winky-ui` 元数据回填 |
| 快捷键：点击录制、按键组合归一化、Esc 取消、恢复默认 | 真实录制；尚未写入 `default.custom.yaml` |
| 窗口最小化 / 关闭 / 拖动 | 壳内真实可用（`postMessage` → `shell/src/Shell.cs`）；浏览器预览时不渲染 |
| 安装源 | 来自 `scripts/build-payload.ps1` 生成的 `dist\payload\`（`--payload` 可指定） |
| 托盘菜单 | 由 shell 托盘宿主（`WinkyIME.exe --tray`）自带：设置中心 / 重新部署 / 退出，不依赖客户端 |
| 快捷键落盘 | 未开始 |

## 与配置字段的对应（接入时用）

| 界面项 | 落点 |
| --- | --- |
| 配色方案（磨砂 / 纯白 / 墨黑） | `weasel.custom.yaml` → `style/color_scheme` + `preset_color_schemes/*` |
| 排列方式 | `style/horizontal` |
| 字号 | `style/font_point` |
| 圆角 / 阴影 | `style/layout/corner_radius` / `style/layout/shadow_radius` |
| 背景不透明度 | `preset_color_schemes/<当前>.back_color` 的 alpha |
| 行内编码 | `style/inline_preedit` |
| 候选字体 | `style/font_face` |
| 快捷键 | `default.custom.yaml` → `key_binder/bindings` |

改动由设置中心写入 `weasel.custom.yaml` 后自动执行 `WeaselDeployer.exe /deploy`（约 1 秒，`WeaselServer` 不重启）。
