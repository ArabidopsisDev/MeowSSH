# MeowSSH 插画与昼夜方案

## 来源与角色约束

仓库中的二次元角色图由本项目通过 OpenAI 图像生成功能专门生成，是不指向任何现有动漫、游戏或商业角色的原创视觉资产。生成与筛选遵循以下硬性约束：

- 成年、可爱的二次元女性系统工程师形象；
- **不戴眼镜，不出现墨镜、单片眼镜或其他眼部佩饰**；
- 不使用第三方角色名、品牌 Logo、签名或水印；
- 白天与夜晚使用同一 MeowSSH 气质，但色温、光照和背景分别设计；
- 角色是环境氛围，不遮挡会话管理和终端内容。

后续替换资源时也应保持这些约束。尤其不要为了“程序员感”自动补上眼镜。

## 资源清单

| 文件 | 当前用途 |
| --- | --- |
| `src/MeowSSH.App/Assets/Artwork/app-day.png` | 白天主题空工作区右侧独立插画区 |
| `src/MeowSSH.App/Assets/Artwork/app-night.png` | 夜晚主题空工作区右侧独立插画区 |
| `src/MeowSSH.App/Assets/Artwork/watermark-day.png` | 白天主题终端底层；24-bit RGB，当前沿用日间主图画布，不是真透明图 |
| `src/MeowSSH.App/Assets/Artwork/watermark-night.png` | 夜晚主题终端底层的紧凑角色构图；32-bit ARGB，带真实 Alpha 通道 |

所有文件都作为 `AvaloniaResource` 打包进应用，不依赖运行时网络下载。

## 品牌窗口图标

窗口图标与角色插画采用不同制作流程：

| 文件 | 来源与用途 |
| --- | --- |
| `src/MeowSSH.App/Assets/Brand/meowssh-mark.png` | `tools/GenerateBrandAssets.ps1` 确定性生成的 256×256 窗口图标 |
| `src/MeowSSH.App/Assets/Brand/meowssh.ico` | 同一脚本生成的 16、24、32、48、64、128、256 像素多尺寸应用图标；由 MSBuild 嵌入 Windows 可执行文件 |

图标是纯色几何构图：深海军蓝背景、梅粉猫形轮廓和青色 `>_` 终端字形。它没有角色、眼镜、渐变、霓虹光晕或照片质感，也不依赖 ImageGen。项目曾探索过图像生成的霓虹图标草稿，但该稿**未被采用，也不在运行时资源路径中**。

在具备 `System.Drawing` 的 PowerShell 环境中，可从仓库根目录重新生成图标：

```powershell
pwsh -File tools/GenerateBrandAssets.ps1
```

脚本同时输出 `meowssh-mark.png` 与 `meowssh.ico`。`MainWindow.axaml` 通过 `/Assets/Brand/meowssh-mark.png` 设置窗口图标，项目文件通过 `ApplicationIcon` 将 ICO 嵌入 Windows 应用宿主。角色插画提示中的“no logo”只表示不要让生成模型把 Logo 烘焙进插画，并不禁止这个独立的项目品牌图标。

README 横幅与软件截图由 `tools/GenerateReadmeMedia.ps1` 从真实 Headless UI 预览确定性生成到 `docs/images`。横幅只组合项目品牌与实际界面，不生成额外人物或概念界面。

## 当前显示方式

`MainWindow.axaml` 不再把角色图铺在全部功能内容背后，而是根据用途分层处理：

- 没有打开标签时，工作区按约 `44% / 56%` 分成实际操作区与右侧独立插画区。白天/夜晚主图只在右侧使用 `UniformToFill`；默认 `AppArtworkOpacity` 为 `0.62`。
- 设置中心可以关闭欢迎页插画，或在 `0.25`–`0.85` 范围内调整主图强度。该设置同时作用于白天和夜晚方案。
- 白天终端水印是 RGB 图片，使用 `UniformToFill` 铺满终端；整体不透明度来自 `TerminalArtworkOpacity`。
- 夜晚终端水印具有真实 Alpha，以 `440 px` 宽靠右下显示；它与白天水印使用同一个 `TerminalArtworkOpacity`。
- 设置中心的“显示水印”和强度滑块同时控制昼夜终端水印；默认不透明度为 `0.045`，设置范围为 `0.015`–`0.08`。
- `TerminalView` 自身保持透明背景，让水印可见；终端底色、文字、选区以及搜索匹配/活动匹配使用独立语义颜色保证对比度。

项目曾尝试使用内置图像透明提取生成其他裁切稿，但这些草稿没有得到可用的真实 Alpha，**未被采用，也不在运行时资源中**。当前不要把 `watermark-day.png` 宣称为透明图：它仍是 RGB，只是 UI 显示得极淡。也不要在图片本身烘焙棋盘格“伪透明”背景。若以后替换白天水印，应先检查 PNG 是否为 RGBA 且 Alpha 通道真实有效。

## 生成提示摘要

下面是用于保持风格连续性的提示摘要，不冒充生成服务内部保存的逐字原始提示。

### 白天方案

```text
Original adult anime-style female systems engineer in a calm daylight workstation,
soft ivory and restrained dusty-pink palette, subtle cat-themed details,
professional but cute expression, clean eyes, absolutely no glasses or eyewear,
flat readable composition with negative space for a desktop application,
no existing franchise character, no logo, no text, no signature, no watermark.
```

### 夜晚方案

```text
Original adult anime-style female systems engineer at a quiet night workstation,
deep navy and muted violet environment with restrained pink/cyan light,
subtle cat-themed details, calm competent expression, clean visible eyes,
absolutely no glasses or eyewear, character weighted to the lower-right,
large dark negative space suitable behind terminal UI,
no existing franchise character, no logo, no text, no signature, no watermark.
```

### 共同负面约束

```text
glasses, spectacles, sunglasses, monocle, eyewear, goggles,
existing anime character, franchise costume, brand logo, UI text,
signature, watermark, checkerboard transparency, busy center composition
```

## 视觉维护原则

MeowSSH 的界面方向是“Quiet Kawaii Ops”，而不是把整块界面做成插画海报：

- 运维信息密度和终端可读性优先；
- 插画只用于空状态右侧独立区域和终端底层，不放进按钮、会话行、设置页或安全弹窗；
- 空状态左侧保留新建、快速连接、导入和真实最近会话，右侧才展示昼夜插画，功能层与品牌层明确分开；
- 白天强调中性灰、象牙白和少量梅粉；夜晚强调炭黑、深蓝和少量柔粉；
- 不添加渐变玻璃卡片、虚构在线数量、假的服务器日志或大面积发光；
- 任何新图都要分别在白天和夜晚终端上检查浅色文字、ANSI 色与选区的对比度。

替换图片时，请保留相同文件名或同步修改 `MainWindow.axaml` 中的资源 URI，并在两种主题、空工作区和终端搜索高亮状态下进行实际渲染检查。当前设置中心没有自定义图片选择器；`AppSettings` 中的背景路径字段仍是预留模型，不代表用户可以从界面换图。
