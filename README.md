<div align="center">

# WinkyIME

**基于小狼毫（Weasel / Rime）的轻量定制输入法。**
**启动即简体中文，毛玻璃候选窗，只保留用得上的东西。**

</div>

---

## 当前阶段

**v0.1 · 第一遍二改**

这一版只做了两件事，没有多余功能：

1. **启动默认简体中文** — 仅保留 `luna_pinyin` 方案，简体输出，每页 10 个候选，去掉切换与冗余方案带来的负担。
2. **毛玻璃候选窗** — 半透明磨砂背景、圆角与柔和阴影、等宽字体、横排候选，重新调整配色与间距，更现代、更轻量。

![候选窗预览](assets/candidate-window.svg)

## 改了什么

| 文件 | 作用 |
| --- | --- |
| `default.custom.yaml` | 只保留 `luna_pinyin`，每页 10 候选 |
| `luna_pinyin.custom.yaml` | 默认简体中文，中／西文切换，简化字过滤 |
| `weasel.custom.yaml` | `mac_vibrancy` 毛玻璃主题、字体与候选窗布局 |

等宽字体使用 Mochi Mono / Mochi Mono Ligature（SIL OFL 1.1），随安装包附带，不纳入 Git 仓库。

主题采用 ARGB 配色，核心参数如下：

| 项目 | 值 |
| --- | --- |
| 磨砂背景 | `0xD9F5F5F7` |
| 拼音预编辑 | `0xFF44616B` |
| 候选文字 | `0xFF5C7B85` |
| 选中项 | `0xE6007AFF` / `0xFFFFFFFF` |
| 字体 | Mochi Mono Ligature Bold, Microsoft YaHei UI |
| 圆角 / 阴影 | `12 / 12` |

## 使用

当前阶段交付的是**配置层定制**，依赖官方小狼毫 0.18.0（内置 librime 1.18.0）：

1. 安装 [小狼毫 0.18.0](https://github.com/rime/weasel/releases/tag/0.18.0)。
2. 将 `config/` 下的三个 `.yaml` 复制到 Rime 用户目录（默认 `%APPDATA%\Rime`；若已通过 `RimeUserDir` 指定目录，则复制到该目录）。
3. 如需等宽字体效果，安装安装包附带的 Mochi Mono 字体。
4. 右键输入法状态栏 → **重新部署**，或运行 `WeaselDeployer.exe /deploy`。

以后想改手感，直接编辑 `weasel.custom.yaml` 里的 `preset_color_schemes/mac_vibrancy` 与 `style/*`，重新部署即可生效。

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
