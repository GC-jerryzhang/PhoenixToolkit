# Phoenix 测试辅助工具 (PhoenixToolkit)

安装包自动拉取/清理 + 产品日志快速打开。单文件 exe，双击即用。

## 运行

1. 安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0/runtime)（如未安装）
2. 双击 `PhoenixToolkit.exe` 运行
3. 填写共享源目录和本地保存目录，选择拉取渠道，点击「服务管理 → 安装服务」注册计划任务

> 需要管理员权限（注册计划任务需要）。

## 桌面界面（2.3.0）

- 顶部显示计划任务状态，可直接「立即拉取」或「立即清理」。修改拉取间隔或清理时间后，请重新执行「服务管理 → 安装服务」更新计划。清理任务在周一至周五运行。
- 点击右上角齿轮或托盘菜单「设置」，可选择「跟随系统」（默认）、「浅色」或「深色」，并设置关闭窗口时的行为。保存后立即生效。旧配置无需手动添加 `theme` 字段。
- 关闭时可选择最小化到系统托盘或彻底退出。彻底退出不会停用计划任务；如需停用，选择「服务管理 → 卸载服务」。

## develop / release 安装包

- 默认共享源目录：`\\xa-tools-file\ToolsFile1\Projects\Phoenix\Installers`。选择包含 `develop` 和 `release` 的根目录；默认同时拉取两个渠道。
- develop 从 `develop\Designer-Windows` 和 `develop\Server-Windows` 拉取最新 Windows 安装包。
- release 拉取仍从共享 `release` 的版本文件夹中按数字版本选择最新源版本，例如 `v1.10.0` 高于 `v1.9.0`，再读取其中的 `Designer-Windows` / `Server-Windows`。本地归档目录独立按每个安装包的版本资源生成，例如从源 `v1.0.0` 拉到版本 `1.0.1` 的包时保存到 `release\v1.0.1\designer` 或 `server`；后续产品版本会自动进入对应目录。
- 设计器从安装包版本资源读取真实版本和文件号，例如 `25Phoenix-Windows-1.0.0-Setup.exe`。共享源包兼容新旧命名和缓存名；只调整本地缓存文件名，不改动源安装包内容。服务端兼容 `织启服务管理器-<时间戳>.exe` 和 `织启服务管理器-<时间戳>-<版本>.exe`。本地文件名使用构建时间戳，文件号非零时也会记录。
- 本地根目录仍为 `D:\TestReceive\historyPackage`。develop 和 release 都按安装包版本归档，分别保存在 `develop\<安装包版本>\designer` / `server` 与 `release\<安装包版本>\designer` / `server`。通知仍按渠道显示，Release 通知继续显示共享源版本，每个通知只安装该渠道拉取的包。
- 两个渠道也会从 `Designer-Windows` 拉取各自最新的设计器绿色版，例如 `织启-202611191726-1.0.10-x64-Portable.zip`。ZIP 保留原文件名并按文件名中的产品版本归档到 `develop\v1.0.10\designer\portable` 或 `release\v1.0.10\designer\portable`。新 ZIP 保存成功后，Windows 通知会显示渠道、包版本和保存目录。下载不自动解压。正式版点击通知或「解压并打开」即可显示进度并打开对应构建，不自动启动设计器，不删除 ZIP。绿色版 ZIP 按渠道和版本独立清理，release 每个归档版本保留最新一份。

旧配置会自动将原默认共享地址或以 `develop` 结尾的共享源目录升级到 Installers 根目录，保留本地目录、计划任务间隔和其他设置。首次拉取会将旧 `designer` / `server` 下的安装包按版本移动到 `develop\<安装包版本>\designer` / `server`，无需重新下载；遇到同名目标或占用文件时保留原文件。已有安装通知也能找到迁移后的包。

首次拉取会按安装包元数据将旧 develop / Release 缓存归入对应产品版本目录；遇到同名目标时保留原文件，并兼容迁移前已发出的安装通知。两个渠道按目录分别清理，Release 每个归档版本、每种安装包始终保留最新的一份，即使超过清理周期。复制使用临时文件，成功后再改名；并发拉取会跳过，避免保存未完成的安装包。

## 设计器绿色版设置（2.2.0）

主界面输入或浏览选择独立的本地「绿色版解压目录」，填写「共享占用上限」，点击「保存设置」。正式版默认 `D:\Program Files\PhoenixPortable`、**30 GB**（1 GB = 1024³ 字节），旧配置缺少这两项时自动使用默认值。设置保存在 `config.json` 的 `portableExtractRoot`、`portableMaxSizeGb`。修改路径后不迁移、不清理旧目录。绿色版按整个版本文件夹清理，个人数据请保存在外部。

立即清理和每日计划任务按包名构建时间处理解压版本：默认不足 3 周全留，满 3 周至不足 9 周每渠道每天保留最早构建，满 9 周删除。之后及每次新解压成功后，检查两渠道受管成品的文件大小总和；超过上限时从最旧构建开始清理，即使仍在全保留期内。每渠道跨产品版本保护一个最新可用构建，使用中及本次刚解压的版本也跳过。30 GB 是清理目标，不是硬配额；无法安全达标时记录告警。未接管的手动目录不自动删除。

目标为 `解压目录\develop` 或 `解压目录\release` 下的同名文件夹（不含 `.zip`）。重复点击已完成的版本直接打开；冲突目录不会被覆盖。解压失败根据提示修复权限、磁盘空间或压缩包后重试。不要移除 `.phoenix-toolkit.json` 管理标记。

升级时备份 `config.json`，原位替换 EXE 并启动正式版刷新协议。2.1.5 已发送的旧通知不会自动增加按钮。若移动程序，重新安装服务以更新任务路径。回滚时恢复旧 EXE 和配置并重新启动，已删除的版本不会恢复。

## 本地验证

```powershell
dotnet build
dotnet run --project tests/PhoenixToolkit.Tests/PhoenixToolkit.Tests.csproj
```

## 命令行

```
PhoenixToolkit.exe              # 打开 GUI
PhoenixToolkit.exe --fetch      # 静默执行一次拉取
PhoenixToolkit.exe --cleanup    # 静默执行一次清理
```

## 开发调试

```powershell
dotnet run -- --dev
dotnet run -- --dev --fetch
dotnet run -- --dev --cleanup
```

- `--dev` 会进入开发模式，避免每次改动都先发布打包再验证。
- 开发模式的配置和本地状态会写入 `%LOCALAPPDATA%\PhoenixToolkit\dev\`。
- 开发模式下不会自动注册协议，也不会安装/卸载计划任务；这些系统级行为请使用正式发布版验证。

开发模式的绿色版默认解压在开发存储目录的 `PhoenixPortable`，通知只展示信息。可先放置示例 ZIP 到开发缓存 `historyPackage\develop\v1.0.10\designer\portable`，然后显式激活（替换实际文件名）：

```powershell
dotnet run -- --dev "phoenixtoolkit://portable?channel=develop&archive=织启-202611191726-1.0.10-x64-Portable.zip"
```

## 构建

```powershell
dotnet publish .\PhoenixToolkit.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o ./publish
```
