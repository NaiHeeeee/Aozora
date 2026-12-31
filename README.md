<p align="center">
  <img src="Assets/Resources/Aozora.png" width="92" alt="晴窗图标">
</p>

# 晴窗 Aozora

在 Windows 桌面播放互动壁纸。先在窗口里选场景、调整构图和声音，再把画面放到桌面图标下方。支持简体中文、繁體中文、English 和日本語。

**[下载 Windows x64 播放版 1.0.0](https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.0/Aozora-Windows-x64.zip)**　[官网](https://aozora.naihee.com/) · [发布说明与校验表](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0) · [使用手册](Docs/Aozora.md) · [资源仓库](https://github.com/NaiHeeeee/Aozora-Resources)

![晴窗 Aozora 实机画面 · 梓（泳装）记忆大厅](https://raw.githubusercontent.com/NaiHeeeee/Aozora/gh-pages/media/azusa.png)

## 第一次使用

[首次下载全量包](https://aozora.naihee.com/zh-CN/download/#full)含程序和完整库。解压后运行 `Aozora\启动晴窗.cmd` 即可，无需再下载其他文件。也可在[下载中心](https://aozora.naihee.com/zh-CN/download/#player)单独获取主程序。使用百度网盘时请对照分享目录中的校验文件，全量包使用同名 `.sha256`。以下步骤适用于 GitHub 下载。

1. 在 [1.0.0 发布页](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0)取得 `Aozora-Windows-x64.zip` 和 `SHA256SUMS.txt`。用 PowerShell 运行 `Get-FileHash .\Aozora-Windows-x64.zip -Algorithm SHA256`，核对同名文件的摘要。
2. 将 ZIP 完整解压到有写入权限的新目录，运行顶层的 `Aozora.exe`。保留同级的 `Resources`、`LICENSE` 和 `THIRD-PARTY-LICENSES.txt`。播放模块已内置，场景和音乐单独提供。
3. 按下表选择一种方式打开资源。首次播放默认静音，按 **M** 开启声音，按 **Tab** 隐藏或显示控件。点击「设为壁纸」后，可通过系统托盘暂停、返回窗口或退出。

| 你已有的内容 | 操作 |
| --- | --- |
| 还没有资源库 | 点击「在线获取资源」，开启联网后选择场景，核对依赖和大小，再点「下载并安装」。 |
| 已有本地库 | 点击「打开资源库」，选择含 `library.json` 的目录。 |
| [第 1 版资源的两卷 ZIP](https://github.com/NaiHeeeee/Aozora-Resources#首次安装) | 核对两卷，分别解压到同一个新目录，打开合并后的 `AozoraLibrary`。 |
| 签名离线包 | 将 `resources.json` 和所需的 `.ldpack` 放在一起，点击「导入离线包」并选择清单。 |

## 播放和维护

- **播放**　在场景库选择记忆大厅或剧情，调整角色互动、字幕、背景音乐和场景音效。按 **Ctrl + E** 调整构图，按 **Ctrl + R** 复原。
- **校验资源**　在「资源管理」点击「校验全库」。进度按阶段显示，文件读取时可查看容量、速度和预计剩余时间。打开管理页或检查更新时壁纸继续播放，手动暂停仍然有效。
- **获取更新**　联网默认关闭。「资源管理 → 检查更新」查看场景、曲目和图集。「设置 → 关于 → 检查更新」查看程序版本。安装前均需确认。
- **排查问题**　在「设置 → 关于 → 运行日志」打开 `Player.log` 或日志目录。反馈前请去除个人信息。详见[隐私说明](Docs/PRIVACY.md)和[常见问题](https://aozora.naihee.com/zh-CN/faq/)。

## 源码与开发工具

[播放版配套源码](https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.0/Aozora-source.zip)含本版适配器、兼容绑定和依赖版本清单。直接克隆 `main` 或下载 GitHub 自动生成的标签源码可构建基础版，用于管理、导入和校验资源。需要构建播放版时，请下载发布附件 `Aozora-source.zip`，阅读 [Spine 模块说明](Docs/Spine.md)。

- [原生库工具](Tools/LibraryTool/README.md)用于创建、校验、导入和恢复资源库。
- [资源更新工具](Tools/ResourceUpdater/README.md)用于检查签名包、选择安装和处理本地数据表。
- [图标与插画](Tools/IconArt/README.md)说明应用图标和操作图集的导出步骤。
- [1.0.0 发布说明](Docs/Release.md)列出下载文件、校验方式和运行条件。

## 从源码构建

以下命令在工程根目录运行。在 Windows x64 上使用 PowerShell 7、Git、Unity 6000.3.31f1 的 Windows Mono 构建支持、MSVC x64 工具和 Windows SDK。运行工具及单元测试还需要 .NET 9 SDK，完整资源测试和启动媒体测试需要 PATH 中的 FFmpeg 与 FFprobe。

将 `$editor` 指向本机的编辑器。首次使用请先运行构建脚本生成 Unity 包清单。以下命令构建基础版。

```powershell
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe'
.\Build.ps1 -Editor $editor -Portable
.\Pack.ps1 -Destination .\Build\Release\Aozora -Archive .\Build\Release\Aozora-Windows-x64.zip
```

打包使用新目录和新文件名，已有目标会被拒绝。可分发的 ZIP 不会写入本机资源库位置。包内的 `Resources\Library.txt` 为空。

[基础依赖](Packages/versions.json)只列出 Unity 包。首次构建可能需要 Unity Package Manager 和 NuGet 获取开发依赖。基础版无需下载 Spine，删除可选目录后仍可独立构建。

要构建场景播放版，请确保工程中有 `Modules/SpineUnity`，并确认你具备相应授权。二次开发者须自备有效的 Spine Editor 许可证。两个步骤都要加 `-WithSpine`。

```powershell
.\Build.ps1 -Editor $editor -Portable -WithSpine
.\Pack.ps1 -WithSpine -Destination .\Build\Playback\Aozora -Archive .\Build\Playback\Aozora-Windows-x64.zip
```

该开关仅对本次构建生效。脚本临时加入本地适配包及三项锁定在同一提交的上游依赖，结束后恢复基础清单。可将对应的上游源码放在 `.local/spine-runtimes-<提交哈希>/` 供本机离线解析，禁止把缓存放入 `Assets` 或归档。播放版和基础版的便携构建分别在 `Build/PortableSpine` 和 `Build/Portable`。测试版共用 `Build/PreferenceCheck`，切换模式后需要重建。

## 验证

### 在线资源续传

从本源码构建后，可在原目标库重新检查并继续未完成的下载。详见[使用手册](Docs/Aozora.md#场景资源更新)和[更新工具的重试与校验规则](Tools/ResourceUpdater/README.md#下载恢复与排查)。此改动不影响程序安装包更新或现有离线包格式。

### 自动回归测试

[Regression](.github/workflows/regression.yml) 在推送到 `main`、向 `main` 提交或更新拉取请求时运行，也可在 Actions 页面手动触发。Windows 和 Ubuntu 分别执行两套 .NET 9 控制台测试。Ubuntu 还会用 PowerShell 7 检查场景覆盖逻辑，并从干净的 Git 检出目录验证基础版源码归档及异常样本。

在仓库根目录运行以下命令即可复现三项样例测试。请使用 .NET 9 SDK 和 PowerShell 7。首次还原资源更新器需要访问 NuGet，其头像测试还需要 PATH 中的 `ffmpeg` 支持 WebP 解码和 PNG 编码。测试使用临时目录和内嵌样例，无需 Unity、Spine 模块、发布密钥或游戏资源。两个工程都用 `dotnet run` 执行，不传资源库路径。

```powershell
dotnet run --project Tests/LumaDeck.Tests.csproj --configuration Release
dotnet run --project Tools/ResourceUpdater.Tests/ResourceUpdater.Tests.csproj --configuration Release
./Tests/Test-SceneCoverage.ps1
```

### 本机播放器验证

以下步骤需要 Windows 和 Unity。测试播放器单独保存偏好，窗口测试在独立桌面运行。截图和日志保存在本机 `Build\Checks`。

```powershell
.\Build.ps1 -Editor $editor -PreferenceTest
.\Tests\Test-Standalone.ps1
```

上面的首次启动测试不联网。显式传入 `-CheckResourceFeed` 可以另行验证发布清单，只检查签名与可选条目，不安装。

基础版可用 `.\Tests\Test-Standalone.ps1 -Source $lib` 验证打开含场景的库时不会挂载场景。已有可播放的原生库并启用模块后，可按索引检查场景加载和镜像画面。完整时间轴回放需另外传入要检查的场景键。

```powershell
$lib = Join-Path $HOME 'AozoraData\Library'
dotnet run --project Tools/LibraryTool -- verify $lib
.\Build.ps1 -Editor $editor -PreferenceTest -WithSpine
.\Check.ps1 -Source $lib -Sweep -Mirror
```

其他专项脚本可能依赖指定的场景编号或本地测试数据。仓库不附带这些数据。实现中的 `LumaDeck` 是内部命名空间及原生库工具使用的名称。

## 归档检查

场景播放版的依赖、配套源码和发行归档检查见 [Spine 播放版说明](Docs/Spine.md)。

准备好 Git 暂存区后，可以直接由索引导出源码并检查两个 ZIP。该步骤不需要提交或连接远端。请使用一个新的源码包文件名。

```powershell
$tree = git write-tree
git archive --format=zip --output=Build/Release/Aozora-source.zip $tree -- . ':(exclude)Modules/SpineUnity'
.\Tests\Test-Archives.ps1 -SourceArchive .\Build\Release\Aozora-source.zip -PlayerArchive .\Build\Release\Aozora-Windows-x64.zip
```

场景播放版需把自有适配模块一并提供给接收者。请先在配套源码的独立工作区按[模块说明](Docs/Spine.md)暂存适配器，重新取得索引树并验证程序与源码。

```powershell
$tree = git write-tree
git archive --format=zip --output=Build/Playback/Aozora-source.zip $tree
.\Tests\Test-Archives.ps1 -WithSpine -SourceArchive .\Build\Playback\Aozora-source.zip -PlayerArchive .\Build\Playback\Aozora-Windows-x64.zip
```

## 许可证

[项目源码仓库](https://github.com/NaiHeeeee/Aozora)维护自有代码。[Aozora-Resources](https://github.com/NaiHeeeee/Aozora-Resources)独立维护资源清单、校验表和工具。Windows 包与本仓库均不附带游戏场景、模型、语音和音乐。

晴窗 Aozora 的自有源代码采用 [Mozilla Public License 2.0](LICENSE)（`MPL-2.0`）。分发受该许可覆盖的文件或包含这些代码的修改时，应保留许可声明并按 MPL-2.0 提供相应源文件。分发可执行版时，请在同一发布页或交付目录提供该版对应的 `Aozora-source.zip`，并在手册中告知获取方式。仅在本机修改无需公开。

本声明适用于自有播放器、启动器、工具、脚本和测试的源代码。Unity 沿用其引擎及包许可。spine-unity、其他 Spine Runtimes 以及受其许可覆盖的衍生作品采用专有的 [Spine Runtimes License Agreement](THIRD-PARTY-LICENSES.txt)，详见[第三方声明](THIRD-PARTY.md)。二次开发含 Spine 的版本须自备有效的 Spine Editor 许可证。MPL-2.0 不授予游戏素材、用户自备内容或第三方商标的使用权。

## 文件边界

请在仓库外维护个人库、离线包与签名材料。发布前核对暂存区和归档内容，在源码和 Windows 包根目录同时保留 `LICENSE`、`THIRD-PARTY-LICENSES.txt`，并核对[发布说明](Docs/Release.md)。请只使用有权使用的素材。
