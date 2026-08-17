# MeowSSH 架构说明

## 设计目标

MeowSSH 当前采用三项目分层，让 SSH 传输、终端状态和 Avalonia 工作台可以分别演进：

- `MeowSSH.Core` 不依赖 Avalonia 或 SSH.NET，存放稳定的领域模型、接口、终端状态机和历史搜索。
- `MeowSSH.Infrastructure` 依赖 `Core`，负责真实 SSH 连接、本地 JSON 文件、无凭据会话包和进程内凭据存储。
- `MeowSSH.App` 依赖 `Core` 与 `Infrastructure`，负责组合对象、工作台、视图模型、对话框、设置中心、主题和终端绘制。
- `MeowSSH.Core.Tests` 验证终端缓冲与搜索、核心模型、会话包和基础设施存储等不依赖桌面环境的行为。
- `MeowSSH.App.Tests` 验证会话库、命令面板、已知主机、标签搜索状态，并使用 Avalonia Headless 加载生产 XAML 和渲染视觉预览。

依赖方向保持为：

```text
MeowSSH.App ───────────────┐
      │                    │
      ▼                    ▼
MeowSSH.Infrastructure ──► MeowSSH.Core

MeowSSH.Core.Tests ──────► MeowSSH.Core / MeowSSH.Infrastructure

MeowSSH.App.Tests ───────► MeowSSH.App
```

## 目录职责

### `MeowSSH.Core`

- `Models/ConnectionProfile.cs`：可复用连接配置。除连接参数外，还记录收藏、最近成功连接时间与连接次数；它只保存不透明的 `CredentialKey`，不含密码字段。
- `Models/ProfileBundle.cs`：版本化、无凭据的会话包模型。导出条目有意不包含配置 ID 与 `CredentialKey`。
- `Models/AppSettings.cs`：主题、欢迎页/终端插画、终端字体与滚屏、关闭确认等应用设置；自定义图片路径与工作区恢复仍是预留项。
- `Abstractions/`：配置存储、已知主机、凭据存储和 SSH 会话的边界接口。
- `Terminal/TerminalByteDecoder.cs`：把会话字节流按配置编码增量解码。
- `Terminal/TerminalBuffer.cs`：有界滚屏缓冲、行数有界的视口快照、历史搜索、屏幕/备用屏幕、光标和 ANSI/VT 状态机。
- `Terminal/TerminalTypes.cs`：单元格、颜色、样式、搜索匹配、搜索结果和只读快照类型。

### `MeowSSH.Infrastructure`

- `Ssh/SshSessionFactory.cs`：校验连接配置、选择 SSH.NET 认证方法和终端编码。
- `Ssh/SshSession.cs`：持有 `SshClient` 与交互式 `ShellStream`，串行化写入和尺寸更新，并通过有界通道提供输出。
- `Persistence/AppPaths.cs`：按操作系统解析用户数据目录。
- `Persistence/Json*Store.cs`：读写 `profiles.json`、`known-hosts.json` 和 `settings.json`。
- `Portability/ProfileBundleService.cs`：读写版本化 `.meowssh.json` 会话包，执行大小、结构、字段与重复项校验，并为导入项重新生成标识。
- `Security/MemorySecretStore.cs`：仅在当前进程内按 `CredentialKey` 保存字符串；不会把凭据写盘。

### `MeowSSH.App`

- `App.axaml.cs`：组合根。创建存储、SSH 工厂、主视图模型与主窗口。
- `ViewModels/MainViewModel.cs`：加载、搜索和筛选会话；维护收藏/最近状态；打开标签、连接、重连；处理主机密钥决策、设置持久化和会话包入口。
- `ViewModels/TerminalTabViewModel.cs`：一个标签对应一个终端缓冲及一个可选 SSH 会话，并维护当前标签独立的搜索查询、大小写选项、结果与活动匹配。
- `ViewModels/CommandPaletteViewModel.cs` 与 `CommandPaletteItem.cs`：构建、评分和筛选工作台命令及会话入口。
- `ViewModels/KnownHostManagerViewModel.cs`：加载、筛选和删除已知主机，向界面只提供主机、算法、SHA-256 指纹与时间信息。
- `Controls/TerminalView.cs`：Avalonia 原生终端绘制、历史视口、搜索高亮与定位、键盘输入、选择、剪贴板和 PTY 尺寸同步。
- `Views/MainWindow.*`：专业工作台壳层、快捷键、命令调度、文件选择器和各管理窗口入口。
- `Views/SettingsWindow.*`：外观、终端和关闭行为设置；保存后由 `MainViewModel` 写入 `settings.json`。
- `Views/CommandPaletteWindow.*`：可搜索的命令/会话选择器。
- `Views/KnownHostManagerWindow.*`：已知主机审查、指纹复制与带确认删除。
- `Views/*Window.*`：会话编辑、凭据输入、主机密钥确认和删除/关闭/退出确认。
- `Resources/ThemeTokens.axaml`：白天/夜晚的语义色彩、排版、间距、圆角和高度令牌。
- `Resources/Icons.axaml`：集中维护的矢量操作图标。
- `Styles/Controls.axaml`：工作台、会话行、标签、命令面板、设置与对话框的统一状态样式。

## 一次连接的流程

```text
用户选择/输入会话
  → MainViewModel 获取本次进程内凭据；缺失时显示凭据对话框
  → SshSessionFactory 建立 SSH.NET ConnectionInfo 与认证方法
  → SSH 握手触发 HostKeyDecisionCallback
  → 已保存完整公钥匹配则继续；否则由用户核对 SHA-256 指纹
  → SshSession 创建交互式 PTY ShellStream，并按配置编码发送一次启动命令（如果设置）
  → TerminalTabViewModel Attach 成功
  → 若来自已保存会话，MainViewModel 更新最近连接时间和连接次数
  → 输出字节进入有界 Channel
  → TerminalTabViewModel 增量解码
  → TerminalBuffer 更新字符单元、样式、光标与模式
  → TerminalView 获取视口快照并绘制
```

最近记录只在 `AttachAsync` 成功后更新。快速连接若未保存，不会进入会话库或最近列表；连接失败也不会制造成功历史。

输入按相反方向流动：`TerminalView` 把文本、控制键或粘贴内容按会话编码转为字节，通过 `ISshSession.SendAsync` 写入 `ShellStream`。控件尺寸变化会经过约 120 ms 合并，再同时调整本地终端缓冲和远端 PTY。

## 会话库状态

`MainViewModel` 保留完整 `Profiles` 集合，并派生 `VisibleProfiles` 与 `RecentProfiles`：

- “全部 / 收藏 / 最近”先决定候选集合；
- 文本查询再匹配名称、描述、主机、用户名和标签；
- 结果按收藏、最近成功连接时间、名称排序；
- 空工作区的最近入口来自真实成功连接过的已保存会话，不会自动发起连接。

收藏会直接更新原配置。复制会话会复制可复用连接参数和标签，但生成新 `Id`、新 `CredentialKey`，清除收藏、最近时间与连接次数，并使用不冲突的“副本”名称。这样不会让源会话的进程内秘密或活动历史看起来属于副本。

## 命令面板与工作台调度

主窗口按当前状态动态构建命令面板项目：

- 全局项目：新建、快速连接、搜索会话、侧栏、导入导出、已知主机、设置和主题；
- 有选中会话时：编辑、复制、收藏/取消收藏；
- 有选中标签时：终端搜索、断开/重连、关闭；
- 每个已保存会话都是可搜索的连接入口。

`CommandPaletteMatcher` 在标题、类别、说明、快捷键、关键字、主机和用户名上做不区分大小写的多词匹配，并优先标题前缀。面板只负责选择项目；真正的命令执行仍回到 `MainWindow` 与 `MainViewModel`，没有另起一套连接逻辑。

## 会话包数据流

当前界面把全部已保存会话导出到用户选择的 `.meowssh.json` 文件：

```text
IProfileStore
  → ProfileBundleService 映射为无 ID / 无 CredentialKey 的条目
  → 字段校验与规范化
  → { format, version, exportedAtUtc, profiles[] }
  → 用户选择的文件
```

导入反向执行，但不会直接复用外部标识：

```text
文件（最多 8 MiB）
  → 校验 JSON、format、version、未知字段和 profiles 数量（最多 10,000）
  → 校验并规范化整个条目集合
  → 以 host + port + username + authenticationMethod 去重
  → 为每项生成新 Id 与新 CredentialKey
  → 逐项写入 IProfileStore
  → MainViewModel 重新加载会话库
```

在写入前会完成整包结构与字段校验，因此无效条目不会造成“校验到一半”的导入；但配置存储没有跨多条目的事务，若写盘本身在中途失败，之前成功保存的条目可能已经存在。会话包不包含凭据、私钥文件、已知主机、设置或当前标签。

## 已知主机管理边界

连接时的主机密钥验证仍由 `MainViewModel` 与 `IKnownHostStore` 完成。管理器只是对同一存储的审查界面：

- 列表展示规范化端点、算法、SHA-256 指纹、首次信任和最近验证时间；
- 可按端点、主机、算法或指纹筛选；
- 复制操作只写入 SHA-256 指纹，不把完整公钥暴露给剪贴板；
- 删除前显示破坏性确认，确认后按主机、端口和算法删除记录。

删除不影响会话配置或现有 SSH 连接；下一次连接该端点时，由正常的主机密钥确认流程重新建立信任。

## 会话与并发边界

- 每个终端标签拥有独立 `TerminalBuffer`、解码器、搜索状态和 `ISshSession`。
- 每个标签的生命周期令牌也传入连接握手；用户在连接中关闭标签时，释放标签会取消尚未完成的握手。
- SSH 输出读取在后台长任务中执行，单块最多 16 KiB；有界通道最多缓存 256 块，满时通过背压限制读取速度。
- 单个 SSH 会话只允许一个输出消费者。
- 写入与 PTY 尺寸更新共用异步锁，避免并发写坏流状态。
- 终端缓冲内部加锁，并向界面提供不可变快照；`TerminalView` 每 40 ms 检查修订号，只有状态变化时重绘。
- 日常绘制使用 `SnapshotViewport`，无论历史缓冲有多长，每次最多克隆当前屏幕行数；完整历史只在显式复制全部或搜索时遍历。
- 用户回看历史时，新增滚屏行会同步增加视口偏移，使正在阅读的内容保持锚定；普通输入、终端按键或 `End` 会恢复实时跟随。
- 关闭标签会取消读取、断开 SSH、释放 shell、认证对象与客户端资源。

## 终端能力与搜索边界

当前解析器面向常用交互 shell 与一般 TUI：

- CR、LF、退格、制表符和自动换行；
- 常见 CSI 光标移动、定位、擦除、插入/删除字符与行；
- 滚动区、正向/反向索引、保存/恢复光标；
- SGR 基础样式、16/256 色与 24 位 RGB；
- OSC 窗口标题；
- 普通屏幕/备用屏幕、应用光标键与 bracketed paste 模式；
- Unicode 宽字符、代理对与组合字符。

历史视口支持鼠标滚轮、`Shift+PageUp`、`Shift+PageDown` 和 `End` 返回，并显示当前偏移提示。备用屏幕始终停留在实时内容，不允许滚入普通屏幕历史。

`TerminalBuffer.Search` 在锁内搜索当前保留的滚屏和活动屏幕，并把 UTF-16 文本位置映射回单元格列，因而宽字符和组合字符仍能正确高亮。匹配不跨终端行，默认上限为 1,000 项，硬上限为 10,000 项；结果携带缓冲修订号与截断标记。`TerminalTabViewModel` 为每个标签维护查询和活动匹配；切换上一项/下一项时若缓冲修订号变化，会先刷新搜索。`TerminalView` 绘制全部可见匹配，并把活动匹配自动置于视口中。

`TerminalView` 自带右键菜单：复制选区、粘贴、选择当前屏幕、复制全部输出和清屏。复制全部显式导出有界滚屏与当前屏幕；清屏通过发送换页符（`Ctrl+L`）请求远端 shell 清屏，不直接清除客户端历史队列。

解析器仍不是 xterm 的逐序列兼容实现。目前没有终端鼠标协议、图片协议或超链接协议。加入新控制序列时应优先在 `MeowSSH.Core.Tests` 中补解析与边界测试，再接入绘制层。

## 持久化边界

`AppPaths` 只决定数据目录，三个 JSON 存储各自负责 `profiles.json`、`known-hosts.json` 和 `settings.json`。配置写入采用同目录临时文件后覆盖目标文件，避免正常写入中留下半截 JSON。进程之间没有文件锁；不建议同时运行多个实例并编辑同一份配置。

`profiles.json` 会保存收藏、最近成功连接时间和连接次数。`settings.json` 会保存设置中心的主题、插画、终端和确认选项。用户主动导出的会话包位于其选择的位置，不属于 `AppPaths` 管理的数据目录。

凭据与配置严格分开：`ConnectionProfile.CredentialKey` 是字典查找键，不是密码。当前实现固定使用 `MemorySecretStore`，因此应用重启后不会恢复凭据。更多安全边界见 [`SECURITY.md`](SECURITY.md)。

## 界面风格约束

视觉方向是 “Quiet Kawaii Ops”：

- 使用专业桌面工具的工作台层级，而不是营销页卡片集合；终端和可操作状态是视觉主体。
- 默认会话库宽 276 px，可用 `Ctrl/⌘+B` 收起；顶部命令区高 48 px，标签工具区高 40 px，底部状态栏高 28 px。
- 会话列表把“选择”和“连接”分开：单击只选择，双击/`Enter` 连接，`F2` 编辑，`Delete` 删除；快速连接框支持 `Enter`。
- 空工作区左侧是实际功能和最近会话，右侧才是独立插画区；角色不与命令、会话列表或终端文字争夺层级。
- 品牌强调色只用于关键操作、活动状态、焦点和光标；连接成功、警告和错误使用独立语义颜色。
- 图标统一来自 `Resources/Icons.axaml`，控件尺寸、间距、圆角和排版由令牌集中约束。
- 不显示虚构在线数量、假 IP、演示日志或其他非真实状态。
- 欢迎页插画默认不透明度来自 `AppSettings.AppArtworkOpacity = 0.62`；终端水印保持极淡并可关闭。
- 窗口图标由 `tools/GenerateBrandAssets.ps1` 生成纯色几何资源，不使用未采纳的霓虹 ImageGen 草稿。

## UI 回归与预览

`tests/MeowSSH.App.Tests` 包含以下层次：

- 生产 `MainWindow` XAML 加载与关键工作台控件检查；
- Light/Dark 主题下白天与夜晚空工作区预览；
- 带 ANSI 示例的真实终端控件预览；
- 会话库收藏/最近/复制行为；
- 命令面板匹配；
- 已知主机筛选、复制边界与删除；
- 标签级终端搜索状态。

渲染文件位于 `artifacts/ui-preview/meowssh-day.png`、`meowssh-night.png` 和 `meowssh-terminal.png`。这些测试不建立网络连接；SSH 协议、原生文件选择器、剪贴板和真实桌面合成仍需要单独回归。

插画资源与昼夜约束见 [`ARTWORK.md`](ARTWORK.md)。
