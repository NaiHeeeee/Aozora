# 晴窗资源更新工具

在仓库根目录用 PowerShell 和 .NET 9 SDK 运行。素材由使用者在本机提供。转换肖像、校验新音频和运行下方完整测试时，需在 `PATH` 中提供 FFmpeg。工具没有预置下载源，个人素材、表、签名包和测试输出请保存在仓库外。

## 从本机文件准备场景

先用 [LibraryTool](../LibraryTool/README.md) 新建空库，或选用已有原生库。以下示例沿用该文档的 `$base` 和 `$lib`。

```powershell
$cache = Join-Path $base 'Tables'
$windows = Join-Path $base 'Windows'
$out = Join-Path $base 'Prepared'
dotnet run --project Tools/ResourceUpdater -- sync $lib $cache
dotnet run --project Tools/ResourceUpdater -- inspect $windows $lib
dotnet run --project Tools/ResourceUpdater -- prepare $lib $cache $windows $out - -
```

- `sync` 只读取本机表。把 UTF-8 格式的 `jp-lobbies.json`、`gl-lobbies.json` 或 `cn-lobbies.json` 放入 `$cache`。下方的合成示例可用于测试扫描。`candidates.json` 记录新增项、缺项、冲突和输入摘要。
- `inspect` 从 `$windows` 内的 `*.bundle` 查找大厅预制体及依赖，可在末尾追加预制体名称。新增场景需要本机提供可解析的 Windows 资源及完整依赖。
- `prepare` 写入尚不存在的 `$out`，保留原库。`preparation.json` 记录缺项，`sources.json` 记录输入摘要。只有存在有效变更才生成 `library.json`。先用 `LibraryTool verify` 核验结果，再按需导入新场景或制作签名更新包。

```json
{"data_list":[{"production_step":3,"id":101,"character_id":101,"prefab_name":"LobbySample"}]}
```

可选的 `{region}-dialogue.json` 和 `jp-music.json` 也使用 `data_list` 数组。对白行按 `character_id`、`group_id` 和 `display_order` 分组，读取 `dialog_category=8`、`production_step=3` 的记录。需要动作字幕时，在 `sync` 后运行 `scripts CACHE TABLES`，从 `TABLES` 读取 `{region}-ScenarioBGNameExcel.json` 和 `{region}-ScenarioScriptExcel_*.json`，支持 `jp` 和 `gl`。背景表使用 `name` 和 `bg_file_name`，脚本行保留 `group_id`、`bg_name`、`script_kr` 和对应语言的 `text_*` 等字段。

`prepare LIBRARY CACHE WINDOWS OUT PROJECTS THUMBNAILS` 的最后两个参数可分别指定本地 `index*/assets/audio/*.ogg` 项目的父目录和含 `<角色编号>.webp` 的目录。没有这些文件时可分别传入 `-`。只补齐已有场景时，`WINDOWS` 也可用 `-`。配音放在 `CACHE/local/voices/<场景编号>/<jp|gl|cn>/<cue>.ogg`，需要匹配既有片段和时间表。

## 使用签名包

1.0.0 支持格式 2 的全库清单。`resources-1` 是资源发布编号，和程序版本分别维护。[资源安装说明](https://github.com/NaiHeeeee/Aozora-Resources/blob/main/README.md)介绍首装 ZIP 与离线分包的区别。

客户端默认使用 [Aozora-Resources](https://github.com/NaiHeeeee/Aozora-Resources)。命令行工具仍需明确传入来源，检查在线清单时可将下方的 `$feed` 设为 `https://github.com/NaiHeeeee/Aozora-Resources/releases/latest/download/resources.json`。单独执行 `check` 不安装任何分包。

```powershell
$feed = Join-Path $base 'Signed'
dotnet run --project Tools/ResourceUpdater -- check $lib $feed
dotnet run --project Tools/ResourceUpdater -- install $lib $feed Home/101
```

`FEED` 必须显式指定，可传本地目录、`resources.json` 文件或可信的 HTTPS 清单地址。`check` 读取并验证签名清单。`install` 校验分包和对象后写入新修订。末尾可指定清单中的条目键。示例的 `Home/101` 是占位键，运行前请换成实际键。省略选择会安装所有可用项。部分失败时查看逐项结果，修复后重试。需要恢复时使用 [LibraryTool 的修订恢复命令](../LibraryTool/README.md#复核与恢复)。

### 下载恢复与排查

- 同一目标库再次运行 `check` 或 `install` 时，按当前签名清单中的分包 SHA-256 查找 `.updates/<sha256>.ldpack.part`。检查只读，`bytes` 为剩余传输量估算，`space` 另计提取对象、现有目录及预留空间。安装前会重新检查缓存。离线导入只读取完整分包，使用独立临时文件。
- 目录只做完整 GET。在线分包按实际文件长度请求 `Range: bytes=N-`，每次重试重新从配置的 HTTPS 地址出发。允许的跳转继续携带范围。服务端应返回未压缩的单段 `206`，`Content-Range` 须为 `bytes N-(S-1)/S`，其中 S 是清单声明的分包总长度。若有 `Content-Length`，必须为 S−N。错误范围、超长正文和未经允许的跳转均会失败。
- 收到合法的完整 `200` 响应时从零覆盖。遇到 `416` 可回退一次无范围请求。续传结果摘要不匹配时丢弃错误内容，允许一次从零重取。完整文件必须通过长度和 SHA-256 校验才会更名为 `.ldpack`。提取和发布前仍执行原有校验。
- 每轮传输在连接中断、提前结束、35 秒无响应或 HTTP 408、429、500、502、503、504 时最多自动重试 3 次，基础等待为 1、2、4 秒。较长的 `Retry-After` 优先，超过 30 秒则结束本轮，请稍后再试。取消会中止等待。磁盘写入错误、签名失败与协议错误不会进入网络退避重试。
- 取消或重试耗尽后保留已有字节。删除缓存前应退出相关程序，按[恢复说明](../../Docs/Aozora.md#场景资源更新)操作。没有同一哈希的新版分包不会使用旧的部分文件。

### 自行签名

下列 `pack` 和 `pack-scenes` 命令用于场景包。发布全库清单和校验现有资源时请阅读[资源维护说明](https://github.com/NaiHeeeee/Aozora-Resources/blob/main/MAINTAINING.md)。

以下命令接在 `dotnet run --project Tools/ResourceUpdater --` 后，仅供自管签名者使用。

1. Windows 下的 `init-key` 打开或创建当前用户的 CNG 签名密钥，并输出公钥模数。新密钥须与自己构建的工具和客户端中的 `ResourceUpdate.PublicKey` 匹配。普通校验和安装无需创建密钥。
2. `pack LIBRARY RELEASE VERSION [BASELINE [SOURCES]]` 在本地生成 `resources.json` 和 `*.ldpack`。版本号为递增正整数。可传入基线原生库和 `sources.json`。`pack-scenes LIBRARY RELEASE VERSION KEY...` 只更新指定场景。
3. `export RELEASE NEW_FOLDER [KEY...]` 导出完整或选定的签名包。`demo SAMPLE RELEASE VERSION` 和 `verify-demo NEW_FOLDER FEED` 仅用于独立测试目录，测试样本不含可播放内容。

```powershell
dotnet run --project Tools/ResourceUpdater.Tests
```

默认测试用合成数据和临时密钥，覆盖签名、分包校验、增量安装、重试、回滚及本机表解析。无需运行 `init-key`。`ResumeChecks.cs` 通过内存 HTTP 处理器模拟断流、限流、可信跳转、异常范围、回退和取消，同时在临时目录中执行真实分包写入、重新打开、校验及安装。它还核对共享包去重和多分包进度。测试不会访问资源发布源。

## 许可

[晴窗自有源码](https://github.com/NaiHeeeee/Aozora)按 [MPL-2.0](../../LICENSE) 提供。[1.0.0 发布页](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0)提供配套源码 `Aozora-source.zip`。可选播放模块使用的 spine-unity 受[专有许可](../../THIRD-PARTY-LICENSES.txt)约束。二次开发含 Spine 的版本须自备有效的 Spine Editor 许可证。
