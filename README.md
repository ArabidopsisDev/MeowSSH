# MeowSSH

MeowSSH 是一款使用 Avalonia 与 .NET 构建的跨平台 SSH 会话管理器。它把高密度的运维工作区放在首位，只保留少量猫系粉色点缀，并提供白天、夜晚与跟随系统三种主题。空工作区和终端底层使用项目专门生成的原创二次元角色插画；角色不佩戴眼镜，白天和夜晚各有一套视觉方案。

> 当前定位：可运行、可继续开发的桌面原型，不是 Xshell 的完整平替。已经具备真实 SSH 连接、主机密钥确认、多标签终端和本地会话管理；尚未实现的能力在[已知限制](#已知限制)中明确列出。

## 已实现

- 使用 Avalonia 12.1.1 构建，项目代码面向 Windows、Linux 与 macOS。
- 保存并搜索 SSH 会话；支持 `host`、`user@host:22` 和 `ssh://user@host:22` 快速连接格式。
- 支持密码、私钥（含口令）与基础键盘交互认证。
- 首次连接显示 SHA-256 主机密钥指纹，可选择仅本次信任或永久保存。
- 已保存主机密钥变化时显示高风险警告；此时不能“仅本次信任”，只能取消或明确替换旧密钥。
- 多标签交互式 PTY 会话，窗口尺寸变化会同步给远端。
- 会话列表采用桌面工具常见交互：单击只选择，双击或按 `Enter` 才连接；断线/失败标签可从工具区手动重连。
- 自研轻量终端缓冲与 Avalonia 原生绘制控件，覆盖常用 ANSI/VT 光标、擦除、滚动区、备用屏幕、16/256 色、真彩色、宽字符、组合字符和 bracketed paste 行为。
- 支持默认 10,000 行的有界历史缓冲，可用鼠标滚轮或键盘回看；视口快照始终限制为屏幕行数，不随历史长度放大 UI 轮询开销。
- 支持启动命令、保活间隔和终端编码；启动命令在 PTY 建立后只发送一次。
- 跟随系统、白天、夜晚三种主题；空状态把对应主图铺满整个工作区并以默认 `0.16` 不透明度显示，终端使用更淡的插画水印。
- 使用仓库脚本生成的纯色几何猫形 `>_` 窗口图标，与插画资源相互独立。
- 会话、主题设置与主机公钥写入用户数据目录；密码和私钥口令不写入配置文件。

## 界面与使用

主界面左侧是会话浏览器，右侧是终端工作区：

1. 点击左上角 `+` 创建会话，填写主机、端口、用户名和认证方式。单击会话行只会选中它；双击或在列表中按 `Enter` 才会连接。行右侧也提供编辑与删除操作，删除前会再次确认。
2. 也可以在快速连接框输入 `user@host:22`，按 `Enter` 或点击箭头补充认证信息并连接。快速连接模式不显示无意义的“仅保存”按钮；若希望同时保存，勾选“保存为可复用会话”后连接即可。
3. 首次连接前，请通过可信渠道核对服务器显示的 SHA-256 指纹。
4. 使用顶部标签在并行会话之间切换；工具区可以断开当前连接。断线或失败后，原位置会出现重新连接操作。
5. 关闭仍在连接的标签前会显示确认；连接握手仍在进行时关闭标签会立即取消握手。退出应用且仍有已连接会话时，也必须确认后才会断开全部会话并退出。
6. 左下角可选择跟随系统、白天或夜晚主题。

会话编辑器还支持标签、连接后启动命令和保活间隔。不要把口令、令牌等敏感值写进会话名称、标签或启动命令：这些字段会明文保存在 `profiles.json`。

## 快捷键

| 操作 | Windows / Linux | macOS |
| --- | --- | --- |
| 新建会话 | `Ctrl+Shift+N` | `⌘+Shift+N` |
| 关闭当前标签 | `Ctrl+Shift+W` | `⌘+Shift+W` |
| 终端复制 | `Ctrl+Shift+C` | `⌘+C` |
| 终端粘贴 | `Ctrl+Shift+V` | `⌘+V` |
| 历史向上/向下翻页 | `Shift+PageUp` / `Shift+PageDown` | `Shift+PageUp` / `Shift+PageDown` |
| 从历史返回实时底部 | `End` | `End` |
| 连接所选会话 | `Enter` | `Enter` |
| 编辑所选会话 | `F2` | `F2` |
| 删除所选会话 | `Delete` | `Delete` / `Forward Delete` |
| 提交快速连接 | `Enter` | `Enter` |

在终端中按住鼠标左键拖动可以选择文本。存在选区时只复制选区；没有选区时，复制命令会复制当前终端缓冲（包括内部历史）。普通 `Ctrl+C` 会发送给远端进程，而不是执行桌面复制。

连接、编辑和删除会话的单键操作要求焦点位于会话列表；提交快速连接要求焦点位于快速连接输入框。

鼠标滚轮也可回看历史。离开实时底部后，右上角会显示“历史 −N 行 · End 返回”；新输出到达时视口会尽量锚定在正在阅读的内容。按 `End` 或输入普通文本/终端按键会立即回到实时底部。备用屏幕模式下不会进入历史视口，以免干扰全屏 TUI。

终端右键菜单提供“复制选区”“粘贴”“选择当前屏幕”“复制全部输出”和“清屏  Ctrl+L”。其中“复制全部输出”包括内部历史；“清屏”是向远端发送 `Ctrl+L`，不会由客户端直接删除本地历史缓冲。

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

测试解决方案包含核心/基础设施测试和 3 项 Avalonia Headless UI 测试。UI 测试会加载生产 XAML，并分别渲染白天空状态、夜晚空状态和带 ANSI 内容的真实终端控件；预览输出到：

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
| `profiles.json` | 主机、端口、用户名、认证方式、私钥路径、标签、启动命令等会话元数据 | 否 |
| `known-hosts.json` | 已信任服务器的主机名、端口、算法、完整公钥和 SHA-256 指纹 | 否 |
| `settings.json` | 主题和终端相关设置 | 否 |

这些 JSON 文件本身没有加密，其他本机进程或具有同一用户权限的人仍可能读取连接元数据。凭据策略和主机密钥验证细节见 [`docs/SECURITY.md`](docs/SECURITY.md)。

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
├─ src/MeowSSH.Core            领域模型、抽象接口、终端缓冲与 ANSI/VT 解析
├─ src/MeowSSH.Infrastructure  SSH.NET 适配、JSON 持久化、进程内凭据存储
├─ src/MeowSSH.App             Avalonia 界面、视图模型、对话框与终端绘制
├─ tests/MeowSSH.Core.Tests    核心与基础设施行为测试
└─ tests/MeowSSH.App.Tests     Avalonia Headless UI 测试与三种视觉预览
```

详细依赖方向、连接流程与终端数据流见 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)。插画资源、昼夜方案及生成约束见 [`docs/ARTWORK.md`](docs/ARTWORK.md)。

## 已知限制

- 终端实现覆盖常用 ANSI/VT 子集，但不是完整的 xterm 仿真器；复杂 TUI、鼠标协议和较少见控制序列可能显示或交互不正确。
- 尚无 SFTP、文件传输、端口转发、SSH 隧道、跳板机/代理、SSH Agent、会话录制、命令广播、分屏或宏。
- `KeyboardInteractive` 当前把同一个输入值回复给全部提示，不适合多步骤或不同问题的交互认证。
- 已支持在断线/失败标签上手动重连，但尚未实现自动重连；模型中的预留字段不代表自动重连已经可用。
- 尚未接入 Windows Credential Manager、macOS Keychain 或 Linux Secret Service；“本次运行记住”只保存在当前进程内，退出后必须重新输入。
- 使用自有 `known-hosts.json`，尚不导入或同步 OpenSSH 的 `~/.ssh/known_hosts`。
- 当前没有自定义背景图选择器。
- 没有安装器、签名、自动更新与各桌面平台的完整端到端测试矩阵。
