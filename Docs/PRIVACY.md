# 晴窗 Aozora · 隐私说明

适用于[晴窗 1.0.0 Windows x64 播放版](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0)。[使用手册](Aozora.md)列出了网络开关、资源库和程序更新的设置路径。

## 本机数据

程序在当前用户的本机偏好中保存语言、资源库路径和设置，播放版还会保存收藏和播放状态。打开资源库后，程序读取所选目录。校验在本机完成，进度、读取速度和剩余时间由本次任务的计数与耗时计算。

运行日志可能包含设备信息、错误、资源标识和个人路径。在「设置 → 关于 → 运行日志」中选择「打开日志」可查看 `Player.log`，选择「打开目录」可定位文件夹。Windows 上的默认位置为 `%USERPROFILE%\AppData\LocalLow\Aozora Desktop\晴窗 Aozora`。删除程序后，偏好、日志和独立资源库可能仍留在本机。清理前请先备份。

## 联网与更新

新安装默认关闭应用联网。已有用户沿用保存的设置。你可以在「设置 → 网络」关闭联网或修改代理。请仅使用可信的 HTTPS 更新源，地址中不要填写口令或令牌。

- 开启联网并进入在线资源更新时，程序可请求 [Aozora-Resources](https://github.com/NaiHeeeee/Aozora-Resources) 的 `resources.json` 清单。显式指定 `--resource-feed` 并开启联网后，启动时也会检查。程序在本机比较资源，不会把本地资源库或文件清单传给更新源。
- 公开资源清单无需 GitHub 登录。确认安装后，程序按需获取选中的资源分包及依赖并写入目标库。中断后，已缓存的分包和部分下载可能保留以便续传。离线导入读取所选目录及其分包。
- 手动检查程序更新时，程序访问 [Aozora 发布源](https://github.com/NaiHeeeee/Aozora/releases) 或指定的程序更新源。确认后才会下载安装包。更新器在本机保存上一版文件，失败时可生成错误记录。
- 测试连接、检查与下载时，服务方和所用代理可能获知 IP 地址、请求时间、目标地址、分包标识和续传范围等信息。所请求的分包可能反映选择的内容。下载可能重定向到附件服务。参阅 [GitHub 隐私政策](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement)。

## 引擎和反馈

应用联网设置仅控制程序内的相应功能。浏览器、系统和 Unity 引擎有各自的设置。引擎及相关服务可能处理设备和运行诊断信息，详见 [Unity 隐私政策](https://unity.com/legal/privacy-policy)。提交反馈前，请移除用户名、个人路径、安装标识、凭据和私有链接，避免公开完整日志或资源文件。
