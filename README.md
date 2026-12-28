# 晴窗 Aozora 官网

本目录是 [晴窗主仓](https://github.com/NaiHeeeee/Aozora)的 `gh-pages` 分支。静态入口是 `index.html`，默认打开简体中文。网站仅供本机评审，Windows 播放版暂未开放下载。无需运行 Unity 或安装第三方 npm 包。

[公开资源仓](https://github.com/NaiHeeeee/Aozora-Resources)与客户端分别发布。下载中心提供资源发布页、[资源校验表](https://github.com/NaiHeeeee/Aozora-Resources/blob/main/releases/resources-1.sha256)和本地使用说明。资源入口由 `lib/release.mjs` 单独维护，不随客户端发布开关变化。网站不托管资源或自动下载分包。

## 本机预览

在官网目录使用 Node.js 运行下列命令。最后一条命令的图片参数指向保存在仓库外的原始取帧文件。

```powershell
node build.mjs
node build.mjs --check
node preview.mjs "<本机已核验的 player.png 路径>" 4187
```

打开 [本机首页](http://127.0.0.1:4187/Aozora/) 或 [功能预览](http://127.0.0.1:4187/Aozora/zh-CN/preview/)。在前台启动时，按 `Ctrl+C` 可以结束预览。服务仅绑定回环地址，按文件清单提供页面，仅从指定文件读取一张摘要匹配的本地图。不要用通用文件服务器公开工作目录。

- `content/` 保存简体中文、繁體中文、English 和日本語文案。`lib/pages.mjs` 共用页面结构，`lib/routes.mjs` 管理语言、路径和章节。
- `assets/` 保存晴窗标志、样式及交互脚本。首页与预览共用「梓（泳装）」记忆大厅测试版静帧，四语版本保留原图，分别提供图注与替代文字。
- 修改后运行 `node build.mjs`，再运行 `node build.mjs --check` 检查生成的四语八页及根入口。路径相对于当前页面，直接访问和刷新内页均无需路由重写。
- 本机取帧、验收记录、客户端和本地资源库留在仓库外。未核准的游戏画面不得进入提交或对外发布。仅有网页源码时，不提供或自动下载游戏画面。

## 下载渠道

下载中心按主程序包、全量包、资源包分别显示 GitHub Releases、百度网盘和 Google Drive。主程序包内置 Spine，不带资源。全量包包含主程序与完整库。资源包只提供资源，首装需两卷 ZIP。两卷均可从[资源发布页](https://github.com/NaiHeeeee/Aozora-Resources/releases/tag/resources-1)获取。

在 `release.json` 的 `mirrors` 中维护六个独立的公开分享地址。`player` 对应主程序包，`full` 对应全量包，`resources` 对应资源包。各自的 `baidu` 和 `drive` 分别填写百度网盘与 Google Drive 的 HTTPS 分享链接，未开放时保留 `null`。不要写入个人账号、密钥、临时签名下载地址或访问令牌。填写前请逐个检查内容、权限与摘要。网盘不作为客户端在线更新源。

主程序与全量包的网盘入口须等同版主程序开放。资源包独立于播放版提供。GitHub 上目前没有核准的全量包附件，该位置保持不可点击。发布前请分别检查三类包的许可、同版源码与校验表，避免把资源包和全量包混为一谈。

[许可与源码](zh-CN/license/)与[隐私与资源](zh-CN/privacy/)是独立页面。旧下载页的对应章节链接仍可跳转。四种语言共用章节标识。

## 下载与同步开放

`release.json` 是首页、下载中心及更新日志共用的版本记录。`release` 保持 `null` 时，主按钮打开指南，页面不生成主程序下载链接。

正式开放前，先核实仓库及附件可访问、截图的展示范围、既有 Spine 集成和绑定来源。用同一批次的播放版与配套源码运行主仓 `Tests/Test-ReleaseArchives.ps1` 的 `-WithSpine` 联合检查，再复核实际界面及四语操作名称。两个归档均需保留根目录 `LICENSE` 和 `THIRD-PARTY-LICENSES.txt` 及各自的 Spine 许可原文。保留软件许可声明不会授予游戏素材的公开使用权。

只有通过上述检查并获上线授权后，才可准备正式构建。

1. 按实际版本填写 `version`。`release.tag` 填写版本号或带 `v` 前缀的同一版本号。`release.sha256` 以 `Aozora-Windows-x64.zip`、`Aozora-source.zip`、`SHA256SUMS.txt` 三个文件名为键，填写独立核准的小写 SHA-256。请勿从待验目录自动生成核准值。
2. 仅在展示条件获确认后，单独审查静帧的纳入范围和来源。当前 `media/` 被 Git 忽略。正式静态站点需要经核准的 `media/azusa.png`，并复核四语图注。构建脚本只检查文件与摘要，无法替代权限核实。
3. 运行 `node build.mjs "<已核准的附件目录>"` 和 `node build.mjs --check "<已核准的附件目录>"`。缺附件、版本或摘要不符时检查失败。不要分发失败后目录内留存的旧页面。
4. 在同一次发布中验证实际 Release 的三个匿名下载与校验值，再开放网站。构建和本地预览均不会推送分支、发布附件或设置 Pages。

## 许可

官网自有代码、主程序及自有工具采用 [MPL-2.0](LICENSE)。分发受覆盖的可执行文件时，应提供对应受覆盖文件及其修改的源码并说明获取方式。[主程序源码仓库](https://github.com/NaiHeeeee/Aozora)和同版配套源码在正式发布前需核实可用。

Unity 组件各自适用其条款。spine-unity 和 Spine Runtimes 适用专有的 Spine Runtimes License Agreement。集成或二次开发含 Spine 的客户端须自备有效的 Spine Editor 许可证。网站本身不包含这些运行时。晴窗是非官方工具，与游戏官方无关联。游戏名称、角色和素材的权利归各自权利人。
