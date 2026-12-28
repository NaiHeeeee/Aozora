# 晴窗 Aozora 1.0.0 · Windows x64 发布说明

[官网下载中心](https://aozora.naihee.com/zh-CN/download/) · [GitHub 发布页](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0) · [使用手册](Aozora.md) · [隐私说明](PRIVACY.md)

## 下载与启动

| 附件 | 用途 |
| --- | --- |
| [Aozora-Windows-x64.zip](https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.0/Aozora-Windows-x64.zip) | Windows x64 播放版，内置 Spine，资源库单独提供。 |
| [Aozora-source.zip](https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.0/Aozora-source.zip) | 与本版程序配对的源码，含适配器、绑定和构建说明。 |
| [SHA256SUMS.txt](https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.0/SHA256SUMS.txt) | 两个 ZIP 的 SHA-256 校验值。 |

在下载目录打开 PowerShell，运行 `Get-FileHash .\Aozora-Windows-x64.zip -Algorithm SHA256`，将结果与校验表中的同名条目比较。核对后完整解压至新目录，运行 `Aozora.exe`。若下载源码，用相同方式核对源码包。GitHub 自动生成的标签源码仅含主工程，构建播放版需要上表中的配套源码。

## 1.0.0 功能

- 在窗口或桌面上播放互动场景，调整视角、字幕、音乐和场景音效。晴空蓝白界面支持简体中文、繁體中文、英语和日语。
- 资源管理和场景检查期间保持播放或手动暂停状态。校验时可查看文件数、已读容量、实时速度和当前阶段的预计剩余时间。
- 「设置 → 关于」可以打开运行日志、定位日志目录或检查程序版本。支持自定义 HTTPS 程序更新源，确认下载并通过校验后自动替换和重启。

## 获取资源

默认关闭联网。可在欢迎页选择「在线获取资源」，按需从 [Aozora-Resources](https://github.com/NaiHeeeee/Aozora-Resources) 获取场景、曲目和公共图集。检查结果会列出所需依赖和空间，确认后才安装。

已有本地库时，选择「打开资源库」并指定含 `library.json` 的目录。完整安装也可从[资源仓的安装说明](https://github.com/NaiHeeeee/Aozora-Resources#首次安装)下载两卷 ZIP，分别解压至同一个新目录，再打开 `AozoraLibrary`。离线导入使用 `resources.json` 和配套的 `.ldpack`。请保留原库备份。

## 源码与许可

自有代码按 [MPL-2.0](https://www.mozilla.org/MPL/2.0/) 提供。[主程序仓库](https://github.com/NaiHeeeee/Aozora)提供基础工程。同版本的 `Aozora-source.zip` 与 Windows 压缩包放在同一发布页或交付目录，接收者可免费取得受覆盖的源文件及其修改。

Unity 引擎和组件保留各自条款。spine-unity、其他 Spine Runtimes 及其受约束的衍生作品适用专有的 [Spine Runtimes License Agreement](https://esotericsoftware.com/spine-runtimes-license)。对含 Spine 的产品进行二次开发时须自备有效的 [Spine Editor 许可证](https://esotericsoftware.com/spine-editor-license)。请保留压缩包根目录的 `LICENSE` 和 `THIRD-PARTY-LICENSES.txt`。

## 分发前检查

核实引擎及第三方组件的授权、素材权利和适用的分发条款。只分发已核对的便携版与配套源码，校验 `SHA256SUMS.txt`。修改或发布可选模块前请核实授权覆盖集成、开发和最后一次修改的时间，并保留适用的 Spine 许可与版权声明。
