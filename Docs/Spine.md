# 晴窗 Aozora 1.0.0 · Spine 播放版

[Windows 播放版](https://github.com/NaiHeeeee/Aozora/releases/tag/v1.0.0)已经集成 Spine 播放模块。解压后运行 `Aozora.exe` 即可使用。基础版仅管理资源，安装编辑器不会改变版本类型。

## 构建播放版

从发布页下载 [Aozora-source.zip](https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.0/Aozora-source.zip)，按同页 `SHA256SUMS.txt` 核对后把源码解压到独立目录。GitHub 自动生成的源码包与 `main` 分支均不包含 `Modules/SpineUnity`。准备 Windows x64、PowerShell 7、Git、Unity 6000.3.31f1 的 Windows Mono 构建支持、MSVC x64 和 Windows SDK。构建与二次开发前请核实 Spine Editor 许可及模块使用范围。

`Modules/SpineUnity` 包含适配器、绑定和版本清单。spine-csharp、spine-unity 与 spine-timeline 使用 `versions.json` 中锁定的同一上游提交。构建脚本优先使用匹配的本机缓存，详见[主程序说明](../README.md)。上游运行时源码、资源库、凭据和构建缓存不应放入发行源码包。

在经核对的独立开发工作区内构建。两个命令均需指定 `-WithSpine`。

```powershell
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe'
.\Build.ps1 -Editor $editor -Portable -WithSpine
.\Pack.ps1 -Destination .\Build\Player\Aozora -Archive .\Build\Player\Aozora-Windows-x64.zip -WithSpine
```

## 配对检查

在配套源码解压目录初始化本地 Git 索引。主工程默认忽略独立适配器，因此只在这个构建目录显式暂存模块。先核对暂存文件，排除上游源码、私有材料和测试数据。

```powershell
git init
git add .
git add -f -- Modules/SpineUnity
git status --short
```

执行下列命令将程序、同版源码和校验表整理到新目录。归档使用上述索引，无需提交或推送。

```powershell
.\Release.ps1 -PlayerArchive .\Build\Player\Aozora-Windows-x64.zip -Destination .\Build\Release -WithSpine
```

脚本会先运行 `Tests/Test-ReleaseArchives.ps1`，核对程序集、启动注册、版本、随包声明与同版源码，并用异常归档测试拦截行为。基础版构建和打包请省略 `-WithSpine`。基础版源码不含适配器。

[主程序和自有工具](https://github.com/NaiHeeeee/Aozora)采用 MPL-2.0。Spine Runtimes 及受其条款约束的内容适用专有许可。随包文本见 `LICENSE`、`THIRD-PARTY-LICENSES.txt` 和播放版的 `Resources/Notices/Spine-LICENSE.txt`。发布前还需核实集成与绑定的来源、授权和素材使用范围。
