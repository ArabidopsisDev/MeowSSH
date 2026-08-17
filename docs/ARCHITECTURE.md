# MeowSSH 架构说明

## 设计目标

MeowSSH 当前采用三项目分层，让 SSH 传输、终端状态和 Avalonia 界面可以分别演进：

- `MeowSSH.Core` 不依赖 Avalonia 或 SSH.NET，存放稳定的领域模型、接口和终端状态机。
- `MeowSSH.Infrastructure` 依赖 `Core`，负责真实 SSH 连接、本地 JSON 文件和进程内凭据存储。
- `MeowSSH.App` 依赖 `Core` 与 `Infrastructure`，负责组合对象、窗口、对话框、主题和终端绘制。
- `MeowSSH.Core.Tests` 验证终端缓冲、核心模型和基础设施存储等不依赖桌面环境的行为。
- `MeowSSH.App.Tests` 使用 Avalonia Headless 加载生产 XAML、验证关键控件，并渲染昼、夜和终端预览。

依赖方向保持为：

```text
MeowSSH.App ───────────────┐
      │                    │
      ▼                    ▼
MeowSSH.Infrastructure ──► MeowSSH.Core

MeowSSH.Core.Tests ──────► MeowSSH.Core

MeowSSH.App.Tests ───────► MeowSSH.App
```

## 目录职责

### `MeowSSH.Core`

- `Models/ConnectionProfile.cs`：可复用连接配置。它只保存不透明的 `CredentialKey`，不含密码字段。
- `Models/AppSettings.cs`：主题、终端字号、滚屏行数等应用设置的模型；其中部分预留项尚未提供设置界面。
- `Abstractions/`：配置存储、已知主机、凭据存储和 SSH 会话的边界接口。
- `Terminal/TerminalByteDecoder.cs`：把会话字节流按配置编码增量解码。
- `Terminal/TerminalBuffer.cs`：有界滚屏缓冲、行数有界的视口快照、屏幕/备用屏幕、光标和 ANSI/VT 状态机。
- `Terminal/TerminalTypes.cs`：单元格、颜色、样式和只读快照类型。

### `MeowSSH.Infrastructure`

- `Ssh/SshSessionFactory.cs`：校验连接配置、选择 SSH.NET 认证方法和终端编码。
- `Ssh/SshSession.cs`：持有 `SshClient` 与交互式 `ShellStream`，串行化写入和尺寸更新，并通过有界通道提供输出。
- `Persistence/AppPaths.cs`：按操作系统解析用户数据目录。
- `Persistence/Json*Store.cs`：读写 `profiles.json`、`known-hosts.json` 和 `settings.json`。
- `Security/MemorySecretStore.cs`：仅在当前进程内按 `CredentialKey` 保存字符串；不会把凭据写盘。

### `MeowSSH.App`

- `App.axaml.cs`：组合根。创建存储、SSH 工厂、主视图模型与主窗口。
- `ViewModels/MainViewModel.cs`：加载与筛选会话、打开标签、连接、主机密钥决策和主题持久化。
- `ViewModels/TerminalTabViewModel.cs`：一个标签对应一个终端缓冲及一个可选 SSH 会话。
- `Controls/TerminalView.cs`：Avalonia 原生终端绘制、历史视口、键盘输入、选择、剪贴板和 PTY 尺寸同步。
- `Views/*Window.*`：主窗口、会话编辑、凭据输入、主机密钥确认和删除/关闭/退出确认。
- `Resources/ThemeTokens.axaml`：白天/夜晚的语义色彩令牌。
- `Styles/Controls.axaml`：紧凑、扁平的控件样式。

## 一次连接的流程

```text
用户选择/输入会话
  → MainViewModel 获取本次进程内凭据；缺失时显示凭据对话框
  → SshSessionFactory 建立 SSH.NET ConnectionInfo 与认证方法
  → SSH 握手触发 HostKeyDecisionCallback
  → 已保存完整公钥匹配则继续；否则由用户核对 SHA-256 指纹
  → SshSession 创建交互式 PTY ShellStream，并按配置编码发送一次启动命令（如果设置）
  → 输出字节进入有界 Channel
  → TerminalTabViewModel 增量解码
  → TerminalBuffer 更新字符单元、样式、光标与模式
  → TerminalView 获取快照并绘制
```

输入按相反方向流动：`TerminalView` 把文本、控制键或粘贴内容按会话编码转为字节，通过 `ISshSession.SendAsync` 写入 `ShellStream`。控件尺寸变化会经过约 120 ms 合并，再同时调整本地终端缓冲和远端 PTY。

## 会话与并发边界

- 每个终端标签拥有独立 `TerminalBuffer`、解码器和 `ISshSession`。
- 每个标签的生命周期令牌也传入连接握手；用户在连接中关闭标签时，释放标签会取消尚未完成的握手。
- SSH 输出读取在后台长任务中执行，单块最多 16 KiB；有界通道最多缓存 256 块，满时通过背压限制读取速度。
- 单个 SSH 会话只允许一个输出消费者。
- 写入与 PTY 尺寸更新共用异步锁，避免并发写坏流状态。
- 终端缓冲内部加锁，并向界面提供不可变快照；`TerminalView` 每 40 ms 检查修订号，只有状态变化时重绘。
- 日常绘制使用 `SnapshotViewport`，无论历史缓冲有多长，每次最多克隆当前屏幕行数；完整历史只在显式“无选区复制”时导出。
- 用户回看历史时，新增滚屏行会同步增加视口偏移，使正在阅读的内容保持锚定；普通输入、终端按键或 `End` 会恢复实时跟随。
- 关闭标签会取消读取、断开 SSH、释放 shell、认证对象与客户端资源。

## 终端能力边界

当前解析器面向常用交互 shell 与一般 TUI：

- CR、LF、退格、制表符和自动换行；
- 常见 CSI 光标移动、定位、擦除、插入/删除字符与行；
- 滚动区、正向/反向索引、保存/恢复光标；
- SGR 基础样式、16/256 色与 24 位 RGB；
- OSC 窗口标题；
- 普通屏幕/备用屏幕、应用光标键与 bracketed paste 模式；
- Unicode 宽字符、代理对与组合字符。

历史视口支持鼠标滚轮、`Shift+PageUp`、`Shift+PageDown` 和 `End` 返回，并显示当前偏移提示。备用屏幕始终停留在实时内容，不允许滚入普通屏幕历史。

`TerminalView` 自带右键菜单：复制选区、粘贴、选择当前屏幕、复制全部输出和清屏。复制全部显式导出有界滚屏与当前屏幕；清屏通过发送换页符（`Ctrl+L`）请求远端 shell 清屏，不直接清除客户端历史队列。

解析器仍不是 xterm 的逐序列兼容实现。目前没有终端鼠标协议、图片协议或超链接协议。加入新控制序列时应优先在 `MeowSSH.Core.Tests` 中补解析与边界测试，再接入绘制层。

## 持久化边界

`AppPaths` 只决定数据目录，三个存储各自负责一个 JSON 文件。配置写入采用同目录临时文件后覆盖目标文件，避免正常写入中留下半截 JSON。进程之间没有文件锁；不建议同时运行多个实例并编辑同一份配置。

凭据与配置严格分开：`ConnectionProfile.CredentialKey` 是字典查找键，不是密码。当前实现固定使用 `MemorySecretStore`，因此应用重启后不会恢复凭据。更多安全边界见 [`SECURITY.md`](SECURITY.md)。

## 界面风格约束

视觉方向是 “Quiet Kawaii Ops”：

- 原生窗口装饰与扁平工作面，终端是视觉主体；
- 固定 252 px 会话栏、34 px 标签栏和 24 px 状态栏，避免营销式大卡片；
- 会话列表把“选择”和“连接”分开：单击只选择，双击/`Enter` 连接，`F2` 编辑，`Delete` 删除；快速连接框支持 `Enter`。
- 品牌强调色只用于少量关键操作、焦点和光标；
- 不显示虚构在线数量、假 IP、演示日志或其他非真实状态；
- 空工作区把昼/夜主图以 `UniformToFill` 铺满工作区，默认不透明度来自 `AppSettings.AppArtworkOpacity = 0.16`；终端水印使用更低的固定不透明度。
- 窗口图标由 `tools/GenerateBrandAssets.ps1` 生成纯色几何资源，不使用未采纳的霓虹 ImageGen 草稿。

## UI 回归与预览

`tests/MeowSSH.App.Tests` 目前包含 3 项 Headless UI 测试：

1. 加载真实 `MainWindow` 生产 XAML，并验证快速连接、会话列表与主题控件；
2. 在 Light/Dark 主题下分别捕获白天与夜晚空工作区；
3. 把 ANSI 示例写入真实 `TerminalBuffer`，捕获夜间终端控件。

渲染文件位于 `artifacts/ui-preview/meowssh-day.png`、`meowssh-night.png` 和 `meowssh-terminal.png`。这些测试不建立网络连接；SSH 协议与真实桌面合成仍需要单独回归。

插画资源与昼夜约束见 [`ARTWORK.md`](ARTWORK.md)。
