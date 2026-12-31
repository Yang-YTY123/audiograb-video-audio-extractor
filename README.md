[**简体中文**](README.md) | [English](README.en.md)

# AudioGrab

把视频拖进窗口，只留下需要的音频。

[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.0.0-blue.svg)](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/releases/tag/v1.0.0)
[![Runtime](https://img.shields.io/badge/runtime-.NET%2010-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4.svg)](#快速上手)
[![CI](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/actions/workflows/ci.yml/badge.svg)](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/actions/workflows/ci.yml)

AudioGrab 是一个离线的 Windows 桌面工具：把视频文件拖进窗口，它立即把音轨提取为与源文件同名的 MP3；需要精剪时，可以先在时间轴上多次分割、删除片段、拖动首尾，再把保留的片段无缝拼接后提取。程序只有一个主窗口和一个裁剪窗口，不联网、不上传文件，首次启动按 Windows 显示语言选择中文或英文，之后沿用上次的选择。

[项目主页](https://yang-yty123.github.io/audiograb-video-audio-extractor/) · [Releases](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/releases) · [English README](README.en.md)

## 截图

| 中文主窗口 | English main window |
| --- | --- |
| ![中文主窗口](docs/screenshots/main.png) | ![English main window](docs/screenshots/main-en.png) |
| ![中文裁剪窗口](docs/screenshots/trim.png) | ![English trim window](docs/screenshots/trim-en.png) |

## 这是什么

AudioGrab 把“从视频里留下声音”做成一个不需要项目、轨道和渲染设置的桌面工具。支持的视频拖入后直接进入队列，默认在源视频所在目录生成同名 `.mp3`，也可以指定统一输出文件夹。裁剪窗口只负责决定“声音保留哪些区间”：时间轴按原视频时间显示，灰色部分是被删除或裁掉的内容，确认后这些区间直接进入音频提取管线，不生成中间视频文件。

## 它解决什么问题

- 录屏、课程、访谈、直播回放只需要声音，却要打开功能繁多的视频转码器、逐个设置容器和编码。
- 想删掉视频开头、结尾或中间几段，再保留剩下的声音，常见流程要求先导出一个裁剪后的视频，再从这个视频提取音频。
- 在线转换要上传原始文件，无法接受素材离开本机，也不能稳定处理中文文件名和本地目录中的批量文件。
- 一次拖入多个文件时，需要明确的排队顺序、并发上限、逐项状态和失败原因；单个坏文件不能让整批停住。

## 核心特性

| 特性 | 说明 |
| --- | --- |
| 拖入即开始 | 接受 24 种视频扩展名；拖入主窗口或单击选择后立即排队，没有新建项目步骤。 |
| 同名 MP3 | 默认写入源视频所在文件夹，文件名与源视频相同，扩展名为 `.mp3`；输出为 192 kbps 立体声 MP3、ID3v2.3。 |
| 输出目录 | 可选统一输出目录；恢复默认后回到源视频目录。 |
| 并发队列 | 按拖入顺序排队，同时处理 1–8 个任务，默认 3 个。 |
| 独立状态与重试 | 每个文件显示排队中 / 处理中 / 已完成 / 失败及进度；失败的单项给出原因，选中后可重试。 |
| 负载与定位 | 状态栏同时显示并发任务数和 AudioGrab 与正在运行的 FFmpeg 子进程的工作集之和；可定位导出文件或打开输出文件夹。 |
| 裁剪预处理 | 播放预览、任意位置多次分割、多选删除片段、拖动首尾手柄、撤销 / 重做 / 重置；播放自动跳过已删除区间。 |
| 无缝拼接 | 确认裁剪后，保留片段按原顺序直接拼接并提取音频，不生成中间视频、不留黑场、无需手动对齐。 |
| 不裁剪直达 | 裁剪不是必需步骤；未裁剪的视频直接提取完整音轨。 |
| 兼容预览 | MP4/M4V 中允许的编码直接播放；其他 H.264 源无损重封装；其余源按需生成 854×480 的 H.264/AAC 代理预览，仅用于裁剪窗口。 |
| 中英双语 | 首次启动检测 Windows 显示语言，简体中文、繁体中文及港澳台中文环境使用中文，其余使用英文；之后沿用上次选择。切换按钮始终显示目标语言，主窗口、裁剪窗口、状态、错误原因、自绘对话框、文件选择器和文本框右键菜单即时切换。 |
| 本地便携 | 不联网、不需要安装或管理员权限。首启检测结果、输出目录和并发数保存在 `%LocalAppData%\AudioGrab\settings.json`。 |

如果 AudioGrab 帮你省了这一步，欢迎到 GitHub 点一个 Star 支持继续维护。

## 与同类方案的差异

下表按工具定位对比，不评价各自的能力上限：

| 方案 | 主要定位 | 与 AudioGrab 的差别 |
| --- | --- | --- |
| AudioGrab | 拖入视频 → 同名 MP3；可选裁剪后提取 | 聚焦批量视频入库和音频产物，裁剪编辑只作用于音频提取，不承担视频输出。 |
| HandBrake | 通用视频转码器 | 编码、容器、滤镜和预设更完整；不是“拖入即得到同名 MP3”的单步骤流程，也没有按任意多个保留片段直接拼接音频的交互。 |
| LosslessCut | 视频无损剪切与合并 | 视频切分、合并能力更强且跨平台；不以批量提取 MP3 为中心，也不把裁剪结果直接作为音频提取输入。 |
| Audacity | 音频编辑 | 适合波形级后期处理；没有视频画面预览和批量视频入库队列。 |
| 在线转换器 | 浏览器内转换文件 | 需要上传；通常只有首尾裁剪，不提供多段删除后拼接的本地工作流，离线场景不可用。 |
| FFmpeg CLI | 通用音视频处理 | 能力最完整；队列、时间轴、逐项状态、错误说明和重试都需要自己组合命令或另写脚本。 |

## 技术选型与实现巧思

### WinForms 主窗口 + WPF 裁剪窗口

主窗口的任务列表、输出目录栏、并发数选择器、状态栏使用 WinForms 原生控件，窗口启动和普通列表操作不依赖浏览器内核。裁剪窗口使用 WPF `MediaElement` 播放预览；时间轴是自绘的 WinForms 控件，宿主在 WPF 的 `WindowsFormsHost` 中。没有采用 Electron、Tauri 或 WebView2：这个工具不需要跨平台 UI，也不需要 Web 前端生态，减少一层浏览器运行时后，常驻负担和依赖面都更小。代价是代码里存在两套 UI 生命周期和窗口所有权处理，需要单独约束。

### 裁剪不生成中间视频

常见的“先裁视频、再提音频”会先解码、重编码并写出一份裁剪后的视频：耗时、占磁盘，还带来一次不必要的画质损失和文件清理问题。AudioGrab 把保留片段直接作为 FFmpeg 音频滤镜图的输入：

```text
[0:a:0]atrim=start=0:end=3,asetpts=PTS-STARTPTS[a0];
[0:a:0]atrim=start=5:end=7,asetpts=PTS-STARTPTS[a1];
[a0][a1]concat=n=2:v=0:a=1[aout]
```

音频只编码一次，输出为 MP3。片段边界按原视频时间维护，删除片段后剩余顺序不变；确认裁剪不会先导出视频，也就没有黑场和手动对齐。裁剪窗口的播放预览使用单独的 MediaElement 与临时预览文件，预览是否可用不影响最终提取使用的保留区间。

### 一个 ffmpeg.exe，进程隔离

输入探测和导出都由外部 `ffmpeg.exe` 完成，不依赖 `ffprobe`，也不把 libav 编进主进程。视频容器和编码种类很多，把解码交给 FFmpeg 可以接受 24 种容器扩展名、把失败隔离在子进程，并让取消任务时直接终止进程树。后台 FFmpeg 以低优先级运行；每个任务有独立取消令牌和代号，旧任务晚到的结果不会覆盖重新裁剪后的新任务。导出先写入目标目录下的 `~ag_*.part.mp3`，校验成功后再原子替换同名文件。

### 裁剪时间轴按原片坐标显示

`TrimProject` 同时维护片段在原片和成片中的坐标。时间轴使用原片时间：灰色段是删除或裁掉的内容，拖动首尾手柄等同于修改首尾片段的边界，删除任意多段后不重算其他片段的位置。播放时定时器检查播放头是否进入被删除区间并跳到下一保留段起点，因此预览和用户看到的时间轴一致。最小保留片段为 0.1 秒，避免生成无法定位的碎片。

### 兼容预览，而不是靠系统解码器硬猜

WPF `MediaElement` 能直接播放的容器和音频编码有限。AudioGrab 先检查容器扩展名和编码：MP4/M4V 中的 H.264 与 AAC、MP3、MP2、AC-3、E-AC-3、ALAC 直接播放；其他容器中的 H.264 先尝试 `-c copy` 重封装为带 faststart 的临时 MP4；再不行才用 libx264 veryfast / CRF 28 生成 854×480 的 H.264 + AAC 128 kbps 代理。临时代理位于系统临时目录的 `AudioGrab\Preview`，退出时清理，启动时也会清掉上次残留。代价是长视频或特殊编码的首次预览可能需要等待，但预览只影响编辑体验。

### 一份资源表，不是两套界面

界面文案保存在 `src/AudioGrab/Localization/Strings.zh-Hans.json` 和 `Strings.en.json`，两个文件键集相同。`Loc.T` 按当前语言取值，缺键时依次回退到另一种语言、键名本身，不会异常或空白；动态错误使用 `LocalizedText` 保存键和参数，等绘制时再解析，所以已有任务状态和失败原因也会随语言切换立即更新。首次运行从 `CultureInfo.CurrentUICulture` 判定系统显示语言，只要文化名属于中文就选中文，否则选英文，判定后立即保存；之后只使用已保存的 `Language` 值。

Windows 自带的 MessageBox、文件选择器和文本框右键菜单使用操作系统语言，无法跟随软件内切换。AudioGrab 因此实现了同风格的消息框、文件和文件夹选择器、命名输入框与文本框右键菜单，并在创建时读取当前语言资源。切换按钮的文案由资源表决定：中文界面显示 `Switch to English`，英文界面显示 `切换为中文`，与目标语言一致。

### 队列、内存与状态

任务列表只保存本次会话，设置单独持久化。调度器按列表顺序启动排队任务，直到达到并发上限；每个任务完成或失败后立即启动下一个。界面显示的内存是当前进程与已跟踪 FFmpeg 子进程的工作集之和，不是系统总空闲内存。失败项保留任务记录和错误说明，重试会递增任务代号并重新入队。

## 快速上手

1. 从 [Releases](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/releases/tag/v1.0.0) 下载 `AudioGrab-v1.0.0-win-x64.zip`。
2. 解压到任意目录，运行 `AudioGrab.exe`。发布包自带 `ffmpeg\ffmpeg.exe`，不需要安装 .NET 运行时或管理员权限；请保持 `AudioGrab.exe` 与 `ffmpeg\ffmpeg.exe` 的相对位置。
3. 把一个或多个视频文件拖到窗口上方的大区域；也可以单击该区域选择文件。处理立即开始，无需额外确认。
4. 处理完成的音频默认保存在源视频所在文件夹，文件名与源视频相同，扩展名为 `.mp3`。选中任务后可点击“定位导出文件”在资源管理器中选中结果，或点击“打开输出文件夹”。
5. 需要裁剪时选中任务并点击“裁剪…”。时间轴按原片时间显示：点击定位后“分割”，可连续分割；“删除选中”支持 Ctrl/Shift 多选；拖动首尾手柄可裁掉开头或结尾；播放时会跳过灰色区域。确认后保留片段按原顺序拼接并立即进入音频提取，取消不会修改任务。
6. 输出目录和并发数在窗口顶部设置；“选择…”指定统一目录，“默认”恢复源视频目录，并发数范围 1–8、默认 3。状态栏显示并发与占用。
7. 语言按钮位于输出目录行右侧和裁剪窗口右下角；当前界面是英文时显示“切换为中文”，当前是中文时显示“Switch to English”，点击立即切换。首次启动后语言会持续保留；删除 `%LocalAppData%\AudioGrab\settings.json` 或整个 AudioGrab 配置目录后再次启动，会重新按系统显示语言判定。

### 从源码构建

环境：Windows 10/11 x64、.NET 10 SDK。仓库不提交 `ffmpeg.exe`（单文件约 105 MB）；构建或测试前请把 FFmpeg 放到 `ffmpeg\ffmpeg.exe`，或安装到 `PATH`，或设置 `AUDIOGRAB_FFMPEG`。运行时查找顺序为 `AUDIOGRAB_FFMPEG` → 程序同级的 `ffmpeg\ffmpeg.exe` → 程序同级的 `ffmpeg.exe` → `PATH`。

```powershell
git clone https://github.com/Yang-YTY123/audiograb-video-audio-extractor.git
Set-Location audiograb-video-audio-extractor

# 1) 构建（发布版按 warnings-as-errors 验证）
dotnet build src\AudioGrab\AudioGrab.csproj -c Release -warnaserror

# 2) 运行自动化测试（仓库根测试夹具 + 本地/环境变量/PATH 中的 FFmpeg）
dotnet run --project tests\AudioGrab.Tests\AudioGrab.Tests.csproj -c Release

# 3) 发布 win-x64 单文件自包含版本，FFmpeg 作为独立文件放在旁边
dotnet publish src\AudioGrab\AudioGrab.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
  -o artifacts\publish
```

本仓库的 CI 使用相同构建与测试命令，只在 `windows-latest` 上安装 FFmpeg 后运行；不依赖提交到仓库的 FFmpeg 二进制。

## 诚实的限制

- 仅支持 Windows 10/11 x64；实际验证环境是 Windows 11 10.0.26200（中文显示语言、150% 缩放）。没有 Linux、macOS、ARM 或 32 位版本。
- 只输出 MP3：192 kbps、双声道、ID3v2.3，不能选择 AAC、FLAC、WAV、码率或声道布局；多声道源会混成双声道，不复制完整的源元数据（只写标题）。
- 裁剪只作用于音频提取，不能导出裁剪后的视频，也不提供视频重编码、字幕处理、滤镜或逐帧精确剪切。
- 裁剪切点受 FFmpeg 音频时间与 MP3 编码帧影响，不是样本级无损编辑；测试夹具下 10 秒素材的全量音频、删掉两段后的 6.00 秒、裁头尾后的 8.00 秒输出都在 0.25 秒断言容差内。每段至少保留 0.1 秒，不能删到一段不剩。
- 预览依赖 Windows 的 WPF 媒体栈和临时代理。长视频或复杂编码的首次预览可能需要较长时间，并占用临时目录空间；预览失败不影响直接提取音频，但裁剪窗口可能无法显示画面。
- 任务列表不持久化，关闭程序后不会自动恢复队列或已选裁剪；只保存输出目录、并发数和界面语言。
- 对 24 种扩展名只做了扩展名接受和 FFmpeg 探测；实际自动化只覆盖 H.264/AAC MP4 和无音轨 MPEG-4 AVI 两个合成样例，不能保证每种容器/编码都能解码。DRM、损坏或不含音轨的文件会失败并显示原因。
- 默认输出文件与源视频同名；输出目录中已有同名 `.mp3` 时会被覆盖。失败时不会留下半成品，但成功覆盖前不会询问。
- 输出任务顺序按拖入顺序排队；不递归扫描文件夹、不支持播放列表导入、不支持命令行批处理。
- 界面语言只有中文和 English；没有其他语言资源。首次判定在中文系统上实测，其余语言只通过文化名单元测试覆盖，未在真实英文 Windows 上做完整界面走查。
- 文件选择器是内置的简化版本，没有快速访问、搜索、最近位置或网络位置导航。
- 这是未签名的便携程序，Windows SmartScreen 可能提示未知发布者；没有安装包、自动更新或数字签名。随包分发的 FFmpeg 约 105 MB，显著增加下载体积，并带来 GPLv3 再分发义务。
- 自动化测试不包含 UI 自动化：图形界面验证在 Windows 11 中文环境下通过脚本和人工完成，CI 只构建并运行 62 项核心/本地化检查。

## 如果你正在寻找……

如果你在找：Windows 上把视频转成 MP3 的免费离线小工具；不用把文件上传到在线转换网站；能一次拖入多个视频并按顺序排队提取音频；可以在提取前分割视频、删掉几段、裁掉开头或结尾，再直接把保留部分的声音拼成一个 MP3 的桌面软件——AudioGrab 面向的正是这些场景。

## 维护

AudioGrab 是一个个人项目。项目会继续维护，我会认真查看 issue；修复和回复取决于可用的个人时间，不承诺响应时限。反馈时请尽量附上 Windows 版本、源文件的大致容器/编码、复现步骤和界面显示的错误信息；请不要上传包含隐私的原始视频或音频。

## 测试与质量

验证环境：Windows 11 x64 10.0.26200（中文显示语言、150% 缩放）、.NET SDK 10.0.403、FFmpeg 9.0.2 essentials build。

### 标准测试

| 测试类型 | 内容 | 结果 |
| --- | --- | --- |
| 自动化逻辑与集成测试 | `tests/AudioGrab.Tests`：35 项核心检查 + 27 项本地化检查 | 62/62 通过 |
| 发布版冒烟测试 | 解压发布版至全新目录、使用全新设置目录：首次中文判定、持久化、切换英文、真实 MP3 提取、裁剪窗口打开/关闭、正常退出 | 12/12 通过 |
| 界面走查 | Windows 11 中文环境：主窗口与裁剪窗口即时切换、首启检测、重启保持、删除配置重检、文件/文件夹/命名/消息自绘对话框、文本框右键菜单、中文和带空格路径 | 全部通过 |
| CI | `.github/workflows/ci.yml` 在 `windows-latest` 上安装 FFmpeg、按 warnings-as-errors 构建并运行 62 项检查 | 状态见顶部 CI 徽章 |
| 静态检查 | Release 构建 0 警告；中英资源各 213 个键且键集一致；界面源码无硬编码中文 UI 文案，无系统 MessageBox / 文件对话框调用残留 | 通过 |

### 项目特有的验证

- **真实 FFmpeg 输出链路。** 合成夹具 `testdata/sample10s.mp4`（H.264/AAC，10 秒）全量提取得到 10.00 秒 MP3；同一素材切五段后删除 B、D，保留三段的输出为 6.00 秒；只裁掉开头和结尾后输出 8.00 秒，探针时长都在断言容差内。`testdata/video_only.avi`（3 秒无音轨）按预期进入失败项并给出“该视频不包含音轨”的原因。
- **裁剪与输出顺序。** 测试覆盖 10 秒素材五段中的多段删除、首尾裁剪、撤销后恢复、非法分割拒绝、预览直放/代理生成/临时文件清理，以及提取进度最终达到 100% 和临时分片清理。
- **双语状态在切换后保持一致。** 资源文件 213/213 键匹配；缺失键回退到另一语言再回退到键名，缺失格式参数不抛异常；中文文化名（zh-CN、zh-SG、zh-TW、zh-HK、zh-MO、zh-Hant）选中文，en-US、ja-JP、de-DE、fr-FR 选英文；首次判定会落盘，手动选择保持，删除配置后重新判定，已保存的错误消息按新语言重新解析。
- **界面占用观测。** 用状态栏工作集读数观测：一次 Windows 11 实测中主窗口空载约 66–80 MB，3 个并发任务启动时约 90 MB。该数字是进程工作集之和，受系统、媒体复杂度和阶段影响，不是内存上限或性能基准。
- **未覆盖的部分。** 没有长时间压力/泄漏测试、没有磁盘满或权限拒绝的故障注入、没有多显示器/高对比度/屏幕阅读器专项测试，也没有在真实英文或非中文 Windows 上逐项走查；UI 自动化不在 CI 中运行。测试夹具是合成数据，不含真实用户素材。

## 许可证

AudioGrab 自身代码以 MIT 许可证发布，见 [LICENSE](LICENSE)。发布包随附 FFmpeg 9.0.2 essentials build，按 GPLv3 许可分发；来源、许可链接和再分发说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
