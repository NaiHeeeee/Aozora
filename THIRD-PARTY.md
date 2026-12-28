# 第三方组件

晴窗 Aozora 1.0.0 使用以下开发及运行组件。[同版发布页](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0)提供 Windows 播放版和配套源码。Windows 便携包在 `Resources/Notices` 保留随附说明。开发工具所需的系统组件和 NuGet 包由使用者的开发环境提供。

[第三方许可原文](THIRD-PARTY-LICENSES.txt)包含锁定提交的 Spine Runtimes License Agreement 及官网公布的协议。发布的播放版已集成 Spine。单独构建的基础版不含该模块。可选播放模块使用 spine-unity、spine-csharp、spine-timeline，它们及受原协议约束的衍生作品保留专有许可。二次开发者须自备有效的 Spine Editor 许可证。自有代码的 MPL-2.0 不改变上述条款。

## 播放器

Aozora was made with Unity®. Unity is a trademark or registered trademark of Unity Technologies.
Copyright © 2005-2026 Unity Technologies. All rights reserved.

- Unity 6000.3.31f1 Windows x64 Player，含随播放器部署的 Mono、图形后端和引擎模块。参见 [Windows Mono 与 FreeType 声明](Notices/WindowsMono/NOTICE.txt)、[字体作者声明](Notices/WindowsMono/dos437.txt)及同目录下的官方 PDF。
- [Universal Render Pipeline 17.3.0](Notices/com.unity.render-pipelines.universal@17.3.0/LICENSE.md)、[Timeline 1.8.13](Notices/com.unity.timeline@1.8.13/LICENSE.md)、[uGUI 2.0.0](Notices/com.unity.ugui@2.0.0/LICENSE.md) 及配套依赖。
- [Newtonsoft Json 3.2.2](Notices/com.unity.nuget.newtonsoft-json@3.2.2/LICENSE.md) 与[随包声明](Notices/com.unity.nuget.newtonsoft-json@3.2.2/Third%20Party%20Notices.md)。

各 Unity 包适用随包条款，包括 [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license)。各 Unity 包的目录按包名和版本命名，其中包含随包提供的许可和第三方声明。应用界面按需使用 Windows 中已安装的字体。渲染管线核心包的调试组件包含 `PerfectDOSVGA437`，由 Unity 随引擎资源打包。参见 [Render Pipelines Core 17.3.0](Notices/com.unity.render-pipelines.core@17.3.0/LICENSE.md)。

## 构建与本地资源工具

- Microsoft Windows SDK、MSVC、PowerShell 7 和 .NET 9 SDK。命令行项目引用 SDK 提供的 Newtonsoft.Json。
- AssetsTools.NET 3.0.5、AssetsTools.NET.Texture 3.0.2 及其 NuGet 依赖用于本地资源更新工具。
- FFmpeg、FFprobe 用于离线转换与媒体测试。Python 和 Pillow 用于可选的图标导出。

## 内容来源

应用图标、操作图集和开场提示插图的可编辑文件位于源码的 `Tools/IconArt`。场景、字幕、音乐、配音、可选的指针素材和本地提示音由使用者另行提供。这些内容的权利归各自权利人。第三方组件的许可不代替项目自身的许可或素材使用授权。
