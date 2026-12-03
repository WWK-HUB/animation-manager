# 开屏动画管理器

Windows 托盘应用。通过同一个看板管理多个桌面程序的开场和循环动画，从动画库选择一套动画，应用到当前打开的窗口。

[下载 Windows x64 ZIP](https://github.com/WWK-HUB/animation-manager/releases/latest/download/AnimationManager-win-x64.zip)

## 使用

1. 在 64 位 Windows 10/11 上完整解压 ZIP，运行 `AnimationManager.exe`。下载包已包含 .NET 桌面运行时。升级时，请先从托盘退出旧版。
2. 首次打开会进入「动画库」，显示 **两套原创动画和三套获授权的上游原版**。选择一套动画，点击「应用到其他程序」，再选一个已打开的窗口。动画可以被多个程序共用。
3. 在「动画库 → 新增动画」填写名称。开场和循环视频都可以粘贴完整文件路径、从资源管理器拖入，或点击「选择视频」。新增或替换视频需要 FFmpeg 和 FFprobe。把两个可执行文件放在程序的 `tools` 目录，或将它们加入 `PATH`。[FFmpeg 下载页](https://ffmpeg.org/download.html)

从源码运行需要 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。在仓库根目录执行：

```powershell
dotnet run --project .\AnimationManager.csproj -c Release
```

设置、导入视频与日志保存在当前用户的 `%LOCALAPPDATA%\AnimationManager`。从 v1.0.0 升级时会自动补齐缺少的上游动画，已有的程序绑定继续使用。

循环播放时，管理器会轻微压低视频里整体偏亮的帧，以减轻背景反复变亮的感觉。五套内置动画已附亮度采样。自定义动画首次播放时会在后台用 FFmpeg 分析，之后复用缓存。开场视频和原始素材保持原样。

## 原创动画

| 动画 | 内容 | 作者 |
| --- | --- | --- |
| DeepSeek Harness · 深海鲸语 | 深海场景中的蓝发鲸系角色，包含开场与循环。 | WWK-HUB |
| ChatGPT / Codex · 星海龙娘 | 星空中的银发龙娘，包含开场与循环。 | WWK-HUB |

两套原创动画中由 WWK-HUB 有权授权的部分采用 **CC BY-NC 4.0**。使用时须注明作者和本仓库来源，仅限非商业用途。转载或改编时保留许可链接并说明改动。[素材许可与署名示例](LICENSE-ANIMATIONS.md)

## 第三方动画来源

经原作者 **wynneceles** 授权，本仓库和 Windows 下载包收录以下三套原版动画。随附开场、循环、双段循环原视频，以及各套的许可与署名文件。看板也提供作者和来源链接。[原项目 ai-boot-animations](https://github.com/wynneceles/ai-boot-animations)

| 动画 | 作者及原包 | 素材授权 |
| --- | --- | --- |
| Claude 原版 | [wynneceles · v1.2.6](https://github.com/wynneceles/ai-boot-animations/releases/tag/v1.2.6) | [Claude 素材声明](https://github.com/wynneceles/ai-boot-animations/blob/v1.2.6/claude/assets/LICENSE.md) |
| ChatGPT / Codex 原版 | [wynneceles · gpt-v1.2.5](https://github.com/wynneceles/ai-boot-animations/releases/tag/gpt-v1.2.5) | [Codex 素材声明](https://github.com/wynneceles/ai-boot-animations/blob/gpt-v1.2.5/codex/assets/LICENSE.md) |
| Antigravity 原版 | [wynneceles · gemini-v1.1.0](https://github.com/wynneceles/ai-boot-animations/releases/tag/gemini-v1.1.0) | [Antigravity 素材声明](https://github.com/wynneceles/ai-boot-animations/blob/gemini-v1.1.0/antigravity/assets/LICENSE.md) |

上游作者有权授权的部分采用 **CC BY-NC-ND 4.0**，须署名，仅限非商业使用，禁止分发改编版。角色、商标及其他第三方权利仍归各权利人。请保留对应版本的原素材和署名文档。[第三方素材与代码声明](THIRD-PARTY-NOTICES.md)

## 程序许可

管理器源代码采用 **GPLv3**，播放模块改编自 `wynneceles/ai-boot-animations` 的 Windows 实现。分发时应保留版权与许可声明，并按 GPLv3 提供对应源码。程序许可与各套动画的素材许可分别适用。[GPLv3 全文](LICENSE)
