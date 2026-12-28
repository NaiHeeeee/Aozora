# 开场跳过插画

修改 `Tools/IconArt/Skip.svg` 后，在工程根目录运行下列命令。沿用图集的 Windows 离屏渲染器、Python 和 Pillow。渲染器的编译方式见[图标导出说明](README.md)。

```bat
python -I -B Tools\IconArt\ExportSkip.py Build\IconArt\Raster.exe
```

脚本以四倍尺寸渲染，合成短投影后只导出 `Assets/Resources/LumaDeckSkip.png`。保持 384×384 透明画布和现有 PNG 的 `.meta`。播放器通过 `Resources.Load<Texture2D>("LumaDeckSkip")` 加载，建议显示边长为 110–136 个逻辑像素。该插画独立于图集，更新时无需重绘其他图标。
