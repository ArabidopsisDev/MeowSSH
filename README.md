# MeowSSH

![MeowSSH — 跨平台 SSH 工作台](docs/images/meowssh-banner.png)

MeowSSH 是一款使用 Avalonia 与 .NET 构建的跨平台 SSH 会话管理器。它采用面向桌面运维工具的专业工作台布局：可收起的会话库、紧凑标签栏、终端工作区、命令面板与状态栏负责高频操作；猫系粉色只作为克制的品牌强调。应用提供白天、夜晚与跟随系统三种主题，并为白天和夜晚分别配有原创二次元角色插画。角色不佩戴眼镜。

> 当前定位：可运行、可继续开发的桌面产品原型，不是 Xshell 的完整平替。已经具备真实 SSH 连接、主机密钥确认、多标签终端、本地会话库及一组成熟桌面产品常见的管理能力；尚未实现的功能在[已知限制](#已知限制)中明确列出。

## 已实现

### 工作台与会话库

- 使用 Avalonia 12.1.1 构建，项目代码面向 Windows、Linux 与 macOS。
- 可收起的会话侧栏支持名称、描述、主机、用户名和标签搜索，并提供“全部 / 收藏 / 最近”筛选及数量统计。
- 会话可收藏、取消收藏、复制、编辑和删除；收藏项优先显示，最近项按成功连接时间排序。复制会话会生成新的 ID 与凭据引用，不继承收藏、连接次数或最近连接记录。
- 空工作区提供最近连接入口，但不会自动重连；只有真实建立成功的已保存会话才会更新最近连接时间与连接次数。
- 支持 `host`、`user@host:22` 和 `ssh://user@host:22` 快速连接格式。
- `Ctrl/⌘+K` 或 `Ctrl/⌘+Shift+P` 打开命令面板，可搜索并执行新建、连接、编辑、复制、收藏、主题、设置、导入导出、已知主机及当前标签操作。
- 设置中心集中管理主题、欢迎页插画、终端字体与字号、历史行数、终端水印及关闭确认；设置写入 `settings.json`。

### SSH 与终端

- 支持密码、私钥（含口令）与基础键盘交互认证。
- 首次连接显示 SHA-256 主机密钥指纹，可选择仅本次信任或永久保存。
- 已保存主机密钥变化时显示高风险警告；此时不能“仅本次信任”，只能取消或明确替换旧密钥。
- 已知主机管理器可以按主机、算法或 SHA-256 指纹搜索，查看首次信任/最近验证时间，复制指纹，并在二次确认后删除信任记录。
- 多标签交互式 PTY 会话，窗口尺寸变化会同步给远端。
- 会话列表采用桌面工具常见交互：单击只选择，双击或按 `Enter` 才连接；断线/失败标签可从工具区手动重连。
- 自研轻量终端缓冲与 Avalonia 原生绘制控件，覆盖常用 ANSI/VT 光标、擦除、滚动区、备用屏幕、16/256 色、真彩色、宽字符、组合字符和 bracketed paste 行为。
- 支持默认 10,000 行的有界历史缓冲，可用鼠标滚轮或键盘回看；视口快照始终限制为屏幕行数，不随历史长度放大 UI 轮询开销。
- `Ctrl/⌘+F` 可搜索当前标签保留的历史与活动屏幕，支持区分大小写、匹配计数、上一项/下一项、高亮和自动定位。单次默认最多返回 1,000 项，并在结果被截断时显示 `+`。
- 支持启动命令、保活间隔和终端编码；启动命令在 PTY 建立后只发送一次。

### 主题、插画与数据便携

- 跟随系统、白天、夜晚三种主题使用独立语义色令牌；功能区、终端和状态颜色均有对应的日夜方案。
- 空工作区将功能入口与右侧独立插画区分开，欢迎页插画默认不透明度为 `0.62`，可在设置中心关闭或在 `0.25`–`0.85` 范围内调整。
- 终端底层使用更淡的昼夜角色水印，可在设置中心统一关闭，并通过同一强度滑块调整；默认不透明度为 `0.045`。
- 使用仓库脚本生成的纯色几何猫形 `>_` 品牌图标；窗口标题栏、任务栏和 Windows 可执行文件使用同一标识，并提供 16–256 像素的多尺寸 ICO。
- 可把全部已保存会话导出为带格式标识和版本号的 `.meowssh.json` 会话包，并安全导回。会话包不包含密码、私钥口令、配置 ID 或 `CredentialKey`；导入时会生成新 ID，并跳过主机、端口、用户名和认证方式均相同的重复项。
- 会话包仍包含主机、用户名、私钥路径、描述、标签和启动命令等连接元数据，不应视为匿名或可随意公开的文件。
- 会话、最近记录、主题设置与主机公钥写入用户数据目录；密码和私钥口令不写入配置文件。

## 界面与使用

主窗口由三部分组成：顶部命令区、左侧会话库和右侧终端工作区。底部状态栏只显示真实应用或会话状态。

### 白天与夜晚

| 白天工作台 | 夜晚工作台 |
| --- | --- |
| ![MeowSSH 白天工作台](docs/images/meowssh-workbench-day.png) | ![MeowSSH 夜晚工作台](docs/images/meowssh-workbench-night.png) |

### 终端与历史搜索

| 真实终端绘制 | 终端历史搜索 |
| --- | --- |
| ![MeowSSH 终端界面](docs/images/meowssh-terminal.png) | ![MeowSSH 终端搜索](docs/images/meowssh-terminal-search.png) |

1. 点击“新建连接”或左上角 `+` 创建会话，填写主机、端口、用户名和认证方式。单击会话行只会选中它；双击或在列表中按 `Enter` 才会连接。
2. 会话行上的星标用于收藏；“更多”菜单提供连接、编辑、复制会话、复制 SSH 地址和删除。复制操作不会复制进程内凭据。
3. 使用“全部 / 收藏 / 最近”切换会话视图，也可以在“筛选名称、主机、标签”输入框中继续缩小结果。`Ctrl/⌘+B` 可隐藏或恢复整个会话库。
4. 也可以在快速连接框输入 `user@host:22`，按 `Enter` 或点击箭头补充认证信息并连接。快速连接模式不显示无意义的“仅保存”按钮；若希望同时保存，勾选“保存为可复用会话”后连接即可。
5. 首次连接前，请通过可信渠道核对服务器显示的 SHA-256 指纹。需要审查或删除既有记录时，在命令面板中运行“管理已知主机”。删除记录后，下次连接会重新进入主机密钥确认流程。
6. 使用顶部标签在并行会话之间切换；工具区可以断开当前连接。断线或失败后，原位置会出现重新连接操作。
7. 关闭仍在连接的标签前会显示确认；连接握手仍在进行时关闭标签会立即取消握手。退出应用且仍有已连接会话时，也必须确认后才会断开全部会话并退出。该确认可在设置中心关闭。
8. 顶部搜索框打开命令面板。它不仅搜索会话，也可以运行主题切换、设置、导入导出和当前标签操作。

会话编辑器还支持描述、标签、连接后启动命令和保活间隔。不要把口令、令牌等敏感值写进会话名称、描述、标签或启动命令：这些字段会明文保存在 `profiles.json`，导出时也会进入会话包。

## 会话包导入与导出

会话库底部的两个图标分别用于导入和导出；同样的操作也可从命令面板运行。

- 当前界面一次导出全部已保存会话，默认文件名为 `meowssh-profiles-YYYYMMDD.meowssh.json`。
- 导入器只接受当前支持的 MeowSSH 会话包格式与版本，先验证整个文件再写入配置；文件上限为 8 MiB、会话上限为 10,000 项。
- 导入的每个会话获得新的 ID 与新的 `CredentialKey`，但该键没有对应的秘密。连接时仍需重新输入密码或私钥口令。
- 重复判断使用规范化主机、端口、用户名和认证方式；重复项会跳过，不覆盖本地会话。
- 私钥文件本身不会打包，但私钥路径会作为连接元数据保留；换到另一台机器后通常需要编辑该路径。

## 终端历史与搜索

鼠标滚轮、`Shift+PageUp` 和 `Shift+PageDown` 可回看历史。离开实时底部后，右上角会显示“历史 −N 行 · End 返回”；新输出到达时视口会尽量锚定在正在阅读的内容。按 `End` 或输入普通文本/终端按键会立即回到实时底部。备用屏幕模式下不会进入历史视口，以免干扰全屏 TUI。

按 `Ctrl/⌘+F` 打开当前标签的搜索条。输入时会即时搜索有界历史与活动屏幕；`Aa` 切换区分大小写，`Enter` 跳到下一项，`Shift+Enter` 跳到上一项，`Esc` 关闭。匹配不会跨终端行，当前匹配会自动滚入视口。

在终端中按住鼠标左键拖动可以选择文本。存在选区时只复制选区；没有选区时，复制命令会复制当前终端缓冲（包括内部历史）。普通 `Ctrl+C` 会发送给远端进程，而不是执行桌面复制。

终端右键菜单提供“复制选区”“粘贴”“选择当前屏幕”“复制全部输出”和“清屏  Ctrl+L”。其中“复制全部输出”包括内部历史；“清屏”是向远端发送 `Ctrl+L`，不会由客户端直接删除本地历史缓冲。

## 快捷键

| 操作 | Windows / Linux | macOS |
| --- | --- | --- |
| 命令面板 | `Ctrl+K` 或 `Ctrl+Shift+P` | `⌘+K` 或 `⌘+Shift+P` |
| 新建会话 | `Ctrl+Shift+N` | `⌘+Shift+N` |
| 显示/隐藏会话库 | `Ctrl+B` | `⌘+B` |
| 打开设置 | `Ctrl+,` | `⌘+,` |
| 搜索当前终端 | `Ctrl+F` | `⌘+F` |
| 搜索下一项 / 上一项 | `Enter` / `Shift+Enter` | `Enter` / `Shift+Enter` |
| 关闭终端搜索 | `Esc` | `Esc` |
| 关闭当前标签 | `Ctrl+Shift+W` | `⌘+Shift+W` |
| 终端复制 | `Ctrl+Shift+C` | `⌘+C` |
| 终端粘贴 | `Ctrl+Shift+V` | `⌘+V` |
| 历史向上/向下翻页 | `Shift+PageUp` / `Shift+PageDown` | `Shift+PageUp` / `Shift+PageDown` |
| 从历史返回实时底部 | `End` | `End` |
| 连接所选会话 | `Enter` | `Enter` |
| 编辑所选会话 | `F2` | `F2` |
| 删除所选会话 | `Delete` | `Delete` / `Forward Delete` |
| 提交快速连接 | `Enter` | `Enter` |

连接、编辑和删除会话的单键操作要求焦点位于会话列表；提交快速连接要求焦点位于快速连接输入框。终端搜索的 `Enter`、`Shift+Enter` 和 `Esc` 要求焦点位于搜索框。

## 设置中心

设置中心分为“外观 / 终端 / 行为”三页：

- 外观：跟随系统、白天或夜晚；欢迎页插画显示开关及强度。
- 终端：终端字体族、字号（10–24）、新标签历史行数（500–100,000），以及终端人物水印开关和强度。
- 行为：关闭已连接标签或退出应用前是否要求确认。

终端历史容量只在创建新标签时读取；修改历史行数不会重建已经打开标签的缓冲。当前设置中心没有自定义图片选择器，也没有“恢复上次工作区”开关。

## 开发环境

项目使用 `.slnx` 解决方案格式：

- .NET SDK **9.0.200 或更高版本**，用于读取和构建 `MeowSSH.slnx`；仓库根目录的 `global.json` 会应用这一最低版本并允许向更高主版本滚动。
- 项目目标框架是 `net8.0`。SDK 版本要求与目标框架版本不同，这是有意设置。
- 支持 `.slnx` 的 Visual Studio，或任意能够使用 `dotnet` CLI 的编辑器。
- 首次还原依赖时需要访问 NuGet。

Avalonia 模板不是构建本仓库的必需项。如果需要在同一环境中新建 Avalonia 项目，可以另外安装对应模板：

```powershell
dotnet new install Avalonia.Templates::12.1.1
```

## 构建与运行

在仓库根目录执行：

```powershell
dotnet --version
dotnet restore MeowSSH.slnx
dotnet build MeowSSH.slnx -c Debug
dotnet run --project src/MeowSSH.App/MeowSSH.App.csproj
```

运行测试：

```powershell
dotnet test MeowSSH.slnx -c Release
```

测试解决方案覆盖终端缓冲与搜索、会话包校验、JSON 存储、会话库行为、命令面板匹配、已知主机管理和 Avalonia Headless UI。Headless 测试会加载生产 XAML，并分别渲染白天空状态、夜晚空状态和带 ANSI 内容的真实终端控件；预览输出到：

```text
artifacts/ui-preview/meowssh-day.png
artifacts/ui-preview/meowssh-night.png
artifacts/ui-preview/meowssh-terminal.png
```

也可以直接在支持 `.slnx` 的 Visual Studio 中打开 `MeowSSH.slnx`，将 `MeowSSH.App` 设为启动项目后运行。

## 配置与数据目录

MeowSSH 会按平台选择用户数据目录：

| 平台 | 默认目录 |
| --- | --- |
| Windows | `%LOCALAPPDATA%\MeowSSH` |
| Linux | `$XDG_DATA_HOME/meowssh`；未设置时为 `~/.local/share/meowssh` |
| macOS | `~/Library/Application Support/MeowSSH` |

目录中的文件用途如下：

| 文件 | 内容 | 是否包含由 MeowSSH 保存的密码/私钥口令 |
| --- | --- | --- |
| `profiles.json` | 主机、端口、用户名、认证方式、私钥路径、标签、启动命令、收藏和最近连接统计等会话元数据 | 否 |
| `known-hosts.json` | 已信任服务器的主机名、端口、算法、完整公钥、SHA-256 指纹和信任时间 | 否 |
| `settings.json` | 主题、插画、终端字体/历史/水印和关闭确认设置 | 否 |

这些 JSON 文件本身没有加密，其他本机进程或具有同一用户权限的人仍可能读取连接元数据。凭据、会话包和主机密钥验证细节见 [`docs/SECURITY.md`](docs/SECURITY.md)。

## 发布

以下命令会生成自包含的发布目录，不要求目标机器预装 .NET。请在相应目标系统上做原生 UI 与 SSH 回归测试：

```powershell
dotnet publish src/MeowSSH.App/MeowSSH.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/win-x64
dotnet publish src/MeowSSH.App/MeowSSH.App.csproj -c Release -r linux-x64 --self-contained true -o artifacts/linux-x64
dotnet publish src/MeowSSH.App/MeowSSH.App.csproj -c Release -r osx-arm64 --self-contained true -o artifacts/osx-arm64
```

其他常用运行时标识包括 `win-arm64`、`linux-arm64` 和 `osx-x64`。当前仓库没有安装器、macOS `.app` 打包、代码签名或自动更新流程；上述命令只生成普通发布目录。当前也未验证 trimming 或单文件发布，因此发布示例没有启用这些选项。

## 项目结构

```text
MeowSSH.slnx
├─ src/MeowSSH.Core            领域模型、抽象接口、终端缓冲、搜索与 ANSI/VT 解析
├─ src/MeowSSH.Infrastructure  SSH.NET 适配、JSON 持久化、会话包与进程内凭据存储
├─ src/MeowSSH.App             Avalonia 工作台、视图模型、对话框与终端绘制
├─ tests/MeowSSH.Core.Tests    核心与基础设施行为测试
└─ tests/MeowSSH.App.Tests     视图模型、Avalonia Headless UI 测试与视觉预览
```

详细依赖方向、连接流程与终端数据流见 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)。插画资源、昼夜方案及生成约束见 [`docs/ARTWORK.md`](docs/ARTWORK.md)。

## 已知限制

- 终端实现覆盖常用 ANSI/VT 子集，但不是完整的 xterm 仿真器；复杂 TUI、鼠标协议和较少见控制序列可能显示或交互不正确。
- 终端搜索只在当前标签保留的有界历史与活动屏幕中工作，匹配不跨行；它不是远端文件搜索或命令历史数据库。
- 尚无 SFTP、文件传输、端口转发、SSH 隧道、跳板机/代理、SSH Agent、会话录制、命令广播、分屏或宏。
- `KeyboardInteractive` 当前把同一个输入值回复给全部提示，不适合多步骤或不同问题的交互认证。
- 已支持在断线/失败标签上手动重连，但尚未实现自动重连；模型中的预留字段不代表自动重连已经可用。
- 尚未实现上次工作区恢复；模型中的 `RestorePreviousWorkspace` 预留字段目前没有对应行为。
- 尚未接入 Windows Credential Manager、macOS Keychain 或 Linux Secret Service；“本次运行记住”只保存在当前进程内，退出后必须重新输入。
- 使用自有 `known-hosts.json`，尚不导入或同步 OpenSSH 的 `~/.ssh/known_hosts`。
- 会话包只导入导出会话元数据，不包含凭据、已知主机、设置、私钥文件或当前打开的标签；当前界面也不支持只导出所选会话。
- 当前没有自定义背景图选择器；`AppSettings` 中的路径字段属于预留模型，设置中心不会使用它们。
- 没有安装器、签名、自动更新与各桌面平台的完整端到端测试矩阵。
