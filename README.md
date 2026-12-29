# 晴窗 Aozora 官网

[首页](https://aozora.naihee.com/) · [下载中心](https://aozora.naihee.com/zh-CN/download/) · [Windows 1.0.0](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0) · [资源第 1 版](https://github.com/NaiHeeeee/Aozora-Resources/releases/tag/resources-1)

本目录位于 [Aozora](https://github.com/NaiHeeeee/Aozora) 的 `gh-pages` 分支。GitHub Pages 从分支根目录提供静态文件。简体中文、繁體中文、English 和日本語各有 8 个页面。语言切换使用相对路径，根入口默认进入简体中文。

## 维护内容

- `content/` 保存四种语言的文案。`lib/pages.mjs` 共用页面结构，`lib/routes.mjs` 管理页面和章节。
- `assets/` 保存标志、样式、指针和交互逻辑。首页、预览和两仓 README 共用 `media/azusa.png` 的「梓（泳装）」实机画面。官网只展示这一帧及其缩放版本，不加载场景包或音频。
- `release.json` 记录程序版本、文件名、标签、附件 SHA-256 和可选镜像。`lib/release.mjs` 独立维护资源仓标签、两卷 ZIP、校验表与图片摘要。
- [许可与源码](zh-CN/license/)和[隐私与资源](zh-CN/privacy/)分别维护。页面和下载入口变更时应同步检查四个语言版本。

## 构建和预览

使用 Node.js，无需第三方 npm 依赖。将经核验的同版 Windows 包、配套源码和校验表放到工作区外的同一目录，再从本目录执行。示例使用 PowerShell。

```powershell
$files = 'D:\AozoraMaintenance\Release-1.0.0'
node build.mjs $files
node build.mjs --check $files
node preview.mjs .\media\azusa.png 4187
```

打开[本机首页](http://127.0.0.1:4187/Aozora/)或[下载页](http://127.0.0.1:4187/Aozora/zh-CN/download/)。本机服务只监听回环地址，按 Ctrl+C 退出。构建与预览不向远端写入文件。

## 图片和交互

- 首页和功能预览通过 `picture` 选择 768、960、1440 或 1920 像素宽的 WebP。打开查看器会复用当前图片，选择 `1:1` 才读取原始 PNG。WebP 加载失败时会回退到原图。交互脚本就绪前，预览链接可直接打开高清图。
- `assets/arrow.png` 由晴窗 1.0.0 的 `LocalCursor` 绘制规则生成。桌面使用原生 32×32 光标，热点为 `(2, 1)`。`assets/pointer.js` 按晴窗客户端的点击和拖尾规则绘制，交互设计参考 [Blue Archive Touch Effect](https://github.com/ZM-Kimu/Blue-Archive-Touch-Effect)。页面无需额外运行库。
- 主键按住移动和单指横拖可显示轨迹。原生滚动、双指缩放、查看器拖图与页面失焦时停止特效。没有 WebGL2 时只显示轻量点击反馈。系统开启「减少动态效果」后不播放装饰动画。指针轨迹只在当前页面内处理。
- 仅在需要重新生成图片时运行 `node tools/images.mjs`。此命令会覆盖四张 WebP 和指针 PNG，需本机提供带 `libwebp` 的 FFmpeg。当前编码使用 `2025-07-21-git-8cdb47e47a`、Lanczos 和质量 95。编码器版本可能影响摘要，请逐张核对画面和尺寸，再更新 `lib/release.mjs` 的 `imageHashes`。常规构建和预览会校验图片，无需 FFmpeg。
- 保留核心脚本 `src` 前的 `data-cfasync="false"` 以及 `defer`，避免 [Rocket Loader 改写加载时序](https://developers.cloudflare.com/speed/optimization/content/rocket-loader/ignore-javascripts/)。本站脚本不做访问统计，线上托管环境可能加载 [Cloudflare Web Analytics](https://developers.cloudflare.com/speed/observatory/rum-beacon/)。

## 发布检查

1. 核对程序仓库中的标签和对应发行文件。播放版附件固定为 `Aozora-Windows-x64.zip`、`Aozora-source.zip` 和 `SHA256SUMS.txt`。主仓的标签源码不含独立播放适配器。
2. 用主程序的 `Tests/Test-ReleaseArchives.ps1 -WithSpine` 核对已审阅的播放版程序、源码和授权声明。按独立的验收记录填写 `release.sha256` 中三个文件的摘要。构建脚本会比对实际文件、校验表和首页实机静帧的摘要。
3. 运行构建和检查，核对首页主按钮、程序与资源直链、源码和校验表、站内链接及图片。确认可匿名读取 GitHub 附件后发布本分支。不要在此分支存放程序 ZIP、原始资源库、令牌或验收记录。
4. 暂无正式程序时将 `release` 设为 `null`，使用 `node build.mjs` 和 `node build.mjs --check` 生成仅供预览的页面。这种配置不会影响独立资源仓的下载。

## 可选镜像

下载中心现有主程序与全量包的百度网盘入口。GitHub 下载请使用 Release 的校验表，分享目录中的文件请按所在目录的校验表核对。全量包使用单独的同名 `.sha256`。

`mirrors.player`、`mirrors.full`、`mirrors.resources` 分别对应 Windows 主程序、全量包和资源两卷。每组的 `baidu` 和 `drive` 均可独立填写经核对的公开 HTTPS 分享地址。空值保持 `null`，界面只渲染有地址的入口。全量包有可用地址后，下载区和使用指南会同时出现对应内容。

填入链接前请核对目标目录、文件名、版本、校验值和分享权限。不要提交临时签名、登录凭据或个人账号信息。客户端始终使用单独的程序和资源更新源。

## 许可

官网自有代码、主程序及自有工具采用 [MPL-2.0](LICENSE)。分发受覆盖的可执行文件时，应提供对应受覆盖文件及其修改的源码并说明获取方式。参见[主程序源码仓库](https://github.com/NaiHeeeee/Aozora)和[1.0.0 配套源码](https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.0/Aozora-source.zip)。

Unity 组件各自适用其条款。spine-unity 和 Spine Runtimes 适用专有的 Spine Runtimes License Agreement。集成或二次开发含 Spine 的客户端须自备有效的 Spine Editor 许可证。网站本身不包含这些运行时。晴窗是非官方工具，与游戏官方无关联。游戏名称、角色和素材的权利归各自权利人。
