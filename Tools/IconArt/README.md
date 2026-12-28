# 晴窗 Aozora 图标

晴窗 1.0.0 已附带导出的图标。只有修改源图时才需要重新导出。另见[开场跳过插画](Skip.md)。

## Windows 应用图标

[主图](Aozora.svg)用于 40、48、64、128、256、512 和 1024 像素，[紧凑图](Aozora-small.svg)用于 16、20、24 和 32 像素。二者均保留白色取景窗、云和金色四角星。先按下文的 `cl` 命令编译光栅化工具，再在工程根目录执行下列命令。

```powershell
.\Tools\IconArt\ExportAozora.ps1 -Renderer '.\Build\IconArt\Raster.exe'
```

脚本在 `Build\Brand` 输出 11 张透明 PNG、两份 SVG 和一个含 9 档尺寸的 ICO。同步更新编辑器的 `Assets\Resources\Aozora.png` 和 `Tools\IconArt\Aozora.ico`。启动器与播放器使用相同的 ICO，托盘从播放器提取小图标。使用已导出的图标构建时无需运行此脚本。

## 播放器内的图标

运行时使用 `Assets/Player/UiArt.cs`、`Assets/Resources/LumaDeckUiAtlas.png`、`Assets/Resources/LumaDeckDock.png` 和对应的 `.meta`。PNG 由 Unity 随包导入。Windows 构建和播放器运行均无需安装图标导出工具。

## 编辑与布局

大厅底栏从 [Icons.svg](Icons.svg) 的标准版导出 512 × 128 的四格彩色图，依次为 Picture、Album、Camera、Library。按可见轮廓对齐下沿，文件夹预先倾斜 13°，白边和阴影在导出时合成。更改顺序时同步修改 `Deck.Player.cs` 的入口顺序。

`Icons.svg` 可以直接预览。标准版的 Tap、Picture、Subtitle、Voice、Album、Camera、Library 使用用户提供的 Icons.html 中的 SVG。点击、字幕、语音、相机的紧凑版也以该示意为基础，语音底座增加了浅色内描边。其余插图在同一套渐变和圆角描边下绘制。所有形状都来自本地矢量路径，没有字体依赖。

控件图标在 [Controls.svg](Controls.svg) 中编辑。每个 `g` 使用 24 × 24 的坐标系，按 `UiIcon` 顺序排列，名称和大小写与枚举一致。导出器只把轮廓的透明度写入白色图集。播放器在浅色面板、深蓝选中项和黄色按钮上分别着色。静音图标的叉号由 `UiArt.Draw` 叠加 `Close` 绘制。

- 标准版为 9 列 × 6 行，每格 112 像素。紧凑版自 y=672 起，为 18 列 × 3 行，每格 56 像素。两组各 54 格，由同一份矢量轮廓分别缩放。左右箭头按像素镜像，避免边缘舍入偏差。
- 导出器会核对引用、顺序和坐标，检测空白、截边与重复掩模。按三倍尺寸离线渲染，每格保留两像素透明边。
- 变更编号或容量时同步修改 `UiArt.cs`、两个 SVG 的图形顺序和 `Export.py` 的布局检查。请保留 PNG 的 GUID、原尺寸、透明通道、Clamp 和 mipmap 设置。

## Windows 离线重建

使用支持 Direct2D SVG 的 Windows、Visual Studio 2022 的 x64 C++ 工具和 Windows SDK、Python 3.10+ 与 Pillow 9.1+。在工程根目录的 x64 Native Tools 命令提示符运行下列命令。第二条命令的目标目录只放临时产物。最后一条会更新工程内的图集，保留原有 `.meta`。

```bat
if not exist Build\IconArt mkdir Build\IconArt
cl /nologo /MT /O1 /W4 /std:c++17 /EHsc Tools\IconArt\Raster.cpp /FoBuild\IconArt\Raster.obj /FeBuild\IconArt\Raster.exe /link d2d1.lib d3d11.lib shlwapi.lib
python -I -B Tools\IconArt\Export.py --renderer Build\IconArt\Raster.exe --proof Build\IconArt
```

Raster.cpp 使用 Windows 自带的 WARP 离屏渲染。只需在工具源码改变后重编译。导出器通过标准输入传递 SVG，按预乘 BGRA 读回图像。不同系统和 Pillow 版本可能有细微的抗锯齿或 PNG 编码差异。

可省略 `--proof`。启用时生成两张轮廓对照图，每行 9 枚，先浅底蓝线再深底白线。`standard.png` 每组依次显示 72、36 像素，`compact.png` 每组依次显示 32、24、18、14 像素。检查重播与复位、显示设置与壁纸、收藏与未收藏的轮廓差异。状态配色、静音叉号和 mipmap 采样以 Unity 播放器的画面为准。

## IMGUI 调用

在 OnGUI 的重绘路径调用 `UiArt.Draw(rect, UiIcon.Play)` 或 `UiArt.Draw(rect, UiIcon.Play, .6f)`。矩形短边 ≤32 个逻辑像素时使用紧凑版。图标按短边居中等比绘制，保留父级透明度，绘制结束恢复 GUI.color。首次使用时也可读取 `UiArt.Ready` 预加载并判断图集是否存在且为 1008×840。缺失或尺寸不匹配时停止重复加载。

## 许可

[晴窗自有源码](https://github.com/NaiHeeeee/Aozora)按 [MPL-2.0](../../LICENSE) 提供。[1.0.0 发布页](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0)提供配套源码 `Aozora-source.zip`。可选播放模块使用的 spine-unity 受[专有许可](../../THIRD-PARTY-LICENSES.txt)约束。二次开发含 Spine 的版本须自备有效的 Spine Editor 许可证。
