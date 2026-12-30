<div align="center">

<img src="assets/winkyime-logo.png" width="96" alt="WinkyIME">

# WinkyIME

**基于小狼毫（Weasel / Rime）的现代化轻量定制输入法。**
**启动即简体中文，毛玻璃候选窗，重绘状态图标，只保留用得上的东西。**

</div>

---

## 版本

**v1.0.1 · 告别远古 Prime 气息**

把小狼毫默认那套厚重、陈旧的视觉换成克制的现代语言：

1. **启动默认简体中文** — 仅保留 `luna_pinyin`，简体输出，每页 10 个候选，去掉冗余方案与切换负担。
2. **毛玻璃候选窗** — 半透明磨砂背景、圆角与柔和阴影、等宽字体、横排候选，重新调整配色与间距。
3. **品牌化的状态图标** — 以 W 字标为母题，用 SVG 重绘中／西文、全／半角等状态图标，再编译为多尺寸 ICO 接入语言栏；同时精简状态通知，不再弹出「简体中文」这类提示。

![候选窗预览](assets/candidate-window.svg)

## 图标体系

所有图标由 [scripts/build-icons.py](scripts/build-icons.py) 单一数据源生成，SVG 源文件与 Windows ICO 始终同源：

| 状态 | SVG | 部署用 ICO |
| --- | --- | --- |
| 中文 | `assets/icons/zh.svg` | `icons/zh.ico` |
| 西文 | `assets/icons/en.svg` | `icons/en.ico` |
| 全角 | `assets/icons/full.svg` | `icons/full.ico` |
| 半角 | `assets/icons/half.svg` | `icons/half.ico` |
| 大写锁定（视觉资产） | `assets/icons/caps.svg` | `icons/caps.ico` |
| W 字标 | `assets/icons/tray.svg` | `icons/tray.ico` |

> 大写锁定提示属于 Windows / TSF 系统级状态，小狼毫 0.18 未开放该图标的配置键；`caps.svg` 已按同一视觉语言备好，供后续内核级改造使用。

改动图标只需编辑 `scripts/build-icons.py` 中的几何定义，再执行：

```bash
python scripts/build-icons.py
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\deploy.ps1
```

## 改了什么

| 文件 | 作用 |
| --- | --- |
| `config/default.custom.yaml` | 只保留 `luna_pinyin`，每页 10 候选 |
| `config/luna_pinyin.custom.yaml` | 默认简体中文、中／西文切换、简化字过滤、状态图标映射 |
| `config/weasel.custom.yaml` | `mac_vibrancy` 毛玻璃主题、字体、候选窗布局、精简通知 |
| `assets/` | W 字标与图标 SVG 源文件 |
| `icons/` | 编译后的 16 / 24 / 32 / 48 / 64 px 多尺寸 ICO |
| `scripts/build-icons.py` | SVG + ICO 同源生成器（纯标准库） |
| `scripts/deploy.ps1` | 同步配置与图标 → 重新部署 → 重启服务 |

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

当前阶段交付的是**配置层定制**，依赖官方小狼毫 0.18.0（内置 librime 1.18.0）：

1. 安装 [小狼毫 0.18.0](https://github.com/rime/weasel/releases/tag/0.18.0)。
2. 将 `config/` 下的三个 `.yaml` 与 `icons/` 目录复制到 Rime 用户目录（或修改 `RimeUserDir` 指向该目录）。
3. 如需等宽字体效果，安装安装包附带的 Mochi Mono 字体。
4. 重新部署，或在本机路径匹配时直接运行 `scripts/deploy.ps1` 一键生效。

## 与上游的关系

WinkyIME 是小狼毫的配置与发行定制，**不是官方分支**，也不修改上游二进制。

| 组件 | 版本 | 来源 | 许可 |
| --- | --- | --- | --- |
| 小狼毫 Weasel | 0.18.0 | [rime/weasel](https://github.com/rime/weasel) | GPL-3.0 |
| librime | 1.18.0 | [rime/librime](https://github.com/rime/librime) | GPL-3.0 |
| Mochi Mono | — | Google Fonts | SIL OFL 1.1 |

上游源码可直接从对应 tag 获取；本项目的定制部分同样以 **GPL-3.0** 发布，详见 [LICENSE](LICENSE)。

## 接下来

- 打磨候选窗细节与输入手感，保持轻量化
- 整理可复现的安装与打包脚本，去掉本机路径依赖
- 开源后以 Issue 记录每一次调整

---

<p align="center">Made for personal comfort. Open-sourced under GPL-3.0.</p>
