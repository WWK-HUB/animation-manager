# 第三方代码与素材声明

## 播放器代码

`Playback.cs` 改编自 **wynneceles** 的 `ai-boot-animations` Windows 播放器。保留 Copyright (C) 2026 wynneceles。管理器版调整了目标窗口的接入、循环视频交接和播放器控制，以支持同一看板下配置多个程序。管理器代码使用 GPLv3。[上游项目](https://github.com/wynneceles/ai-boot-animations) · [上游许可证](https://github.com/wynneceles/ai-boot-animations/blob/main/LICENSE) · [本仓库 GPLv3 许可证](LICENSE)

## 上游动画

经原作者 **wynneceles** 授权，仓库和 Windows 下载包在 `assets/upstream/` 收录下列动画的原版视频，并保留各套的 `ASSETS-LICENSE.md` 和 `CREDITS.md`。上游作者有权授权的部分采用 **CC BY-NC-ND 4.0**。原样共享需署名并保留出处，限非商业使用，改编版不得分发。[原项目 ai-boot-animations](https://github.com/wynneceles/ai-boot-animations)

| 本地动画库名称 | 原包 | 许可与音效署名 |
| --- | --- | --- |
| Claude 原版 | [v1.2.6](https://github.com/wynneceles/ai-boot-animations/releases/tag/v1.2.6) | [许可](https://github.com/wynneceles/ai-boot-animations/blob/v1.2.6/claude/assets/LICENSE.md) · [音效](https://github.com/wynneceles/ai-boot-animations/blob/v1.2.6/claude/CREDITS.md) |
| ChatGPT / Codex 原版 | [gpt-v1.2.5](https://github.com/wynneceles/ai-boot-animations/releases/tag/gpt-v1.2.5) | [许可](https://github.com/wynneceles/ai-boot-animations/blob/gpt-v1.2.5/codex/assets/LICENSE.md) · [音效与配音](https://github.com/wynneceles/ai-boot-animations/blob/gpt-v1.2.5/codex/CREDITS.md) |
| Antigravity 原版 | [gemini-v1.1.0](https://github.com/wynneceles/ai-boot-animations/releases/tag/gemini-v1.1.0) | [许可](https://github.com/wynneceles/ai-boot-animations/blob/gemini-v1.1.0/antigravity/assets/LICENSE.md) · [音效与配音](https://github.com/wynneceles/ai-boot-animations/blob/gemini-v1.1.0/antigravity/CREDITS.md) |

上游声明另行说明了角色原设计者的权利、Freesound 音效和 ElevenLabs 配音。请参阅相应的 `LICENSE.md` 和 `CREDITS.md`。程序中的视频导入会准备本地播放副本。分享上游作品时请使用作者发布的原件。[CC BY-NC-ND 4.0 条款](https://creativecommons.org/licenses/by-nc-nd/4.0/legalcode.en)

## 产品名称与外部工具

DeepSeek、ChatGPT、Codex、Claude 和 Antigravity 等名称用于指明目标程序或素材主题。相关商标、标识归各自权利人，本项目为社区独立项目。

自定义视频导入可调用用户自行安装的 FFmpeg 和 FFprobe。两者按各自发行版本的许可提供。[FFmpeg 许可说明](https://ffmpeg.org/legal.html)

随上游动画附带的 Libre Bodoni Italic 字体采用 SIL Open Font License 1.1，许可随各套素材保存在 `LibreBodoni-OFL.txt`。[字体项目](https://github.com/googlefonts/Libre-Bodoni/)

Windows 下载包随附的 .NET 运行时许可与第三方声明见包内的 `Runtime-Notices/`。[.NET 运行时](https://github.com/dotnet/runtime) · [WPF](https://github.com/dotnet/wpf) · [Windows Forms](https://github.com/dotnet/winforms)
