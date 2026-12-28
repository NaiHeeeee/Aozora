# 晴窗原生资源库工具

在仓库根目录用 PowerShell 和 .NET 9 SDK 运行。工具只操作本地原生库。新增或替换音频需在 `PATH` 中提供 FFmpeg。请将个人素材、资源库和草稿保存在仓库外。

## 校验已安装的库

第 1 版资源的两卷 ZIP 解压后，使用下面的命令检查合并后的目录。请按实际路径修改示例。已存在的库直接运行 `verify` 即可。图形界面的「资源管理 → 校验全库」还会显示进度、速度与当前阶段剩余时间。

```powershell
dotnet run --project Tools/LibraryTool -- verify D:\AozoraData\AozoraLibrary
```

## 新建空库

```powershell
$base = Join-Path $HOME 'AozoraData'
$lib = Join-Path $base 'Library'
dotnet run --project Tools/LibraryTool -- init $lib
dotnet run --project Tools/LibraryTool -- verify $lib
```

`init` 只接受尚不存在的目录。它会创建修订 `initial`、入口 `library.json`、空目录表和对象目录。此时应显示 `scenes=0 assets=0 objects=0`。要播放内容，可导入自有原生场景，或用[资源更新工具](../ResourceUpdater/README.md)准备本机资源。

## 导入与维护

以下命令接在 `dotnet run --project Tools/LibraryTool --` 后。`LIBRARY` 是含 `library.json` 的目录。新修订名须未被使用，建议采用 `r0001` 等小写字母和数字。

| 命令 | 用法 |
| --- | --- |
| `find LIBRARY KEY` | 用 `Home/101` 或 `Scenario/101` 这类场景键查找当前 `scene.json`。也可查资源 ID、SHA-256、对象相对路径或 Unity 标识。 |
| `import LIBRARY REVISION SCENE_JSON` | 第一个参数指向目标库，最后一个参数指向另一原生库当前修订的 `scene.json`。校验并复制场景及关联资源。同名场景或资源冲突会中止导入。 |
| `voice LIBRARY REVISION ASSET OGG` | 用可解码的 Ogg Vorbis 文件替换仅被一个配音片段引用的音频 ID。 |
| `draft LIBRARY FOLDER` | 把当前 JSON 清单和 `base.json` 写到新的独立目录。保留 `base.json`，只编辑需要变更的清单。 |
| `publish LIBRARY FOLDER REVISION` | 校验草稿基线、引用和完整性，成功后切换修订。已过期或遗漏原有场景的草稿会被拒绝。 |
| `unused LIBRARY` | 列出仅历史修订引用或无引用的对象，保留全部文件。 |

## 复核与恢复

用 `verify LIBRARY` 校验当前修订及对象。索引丢失或损坏时，`reindex LIBRARY REVISION` 仅在清单与 `receipts` 中的原修订凭据一致时重建索引，保留损坏索引的备份。`rollback LIBRARY REVISION` 会先完整校验选定的历史修订，再切换入口。已有库不能回滚到空修订。损坏的素材需要从自己的备份恢复。

```powershell
dotnet run --project Tests/LumaDeck.Tests.csproj
```

默认测试使用临时合成数据。追加 `-- $lib` 可只读核验已填充的原生库。空库请直接使用 `verify`。

## 许可

[晴窗自有源码](https://github.com/NaiHeeeee/Aozora)按 [MPL-2.0](../../LICENSE) 提供。[1.0.0 发布页](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0)提供配套源码 `Aozora-source.zip`。可选播放模块使用的 spine-unity 受[专有许可](../../THIRD-PARTY-LICENSES.txt)约束。二次开发含 Spine 的版本须自备有效的 Spine Editor 许可证。
