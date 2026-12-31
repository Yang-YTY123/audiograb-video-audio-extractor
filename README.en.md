[简体中文](README.md) | **English**

# AudioGrab

Drop a video into the window and keep only the audio you need.

[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.0.0-blue.svg)](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/releases/tag/v1.0.0)
[![Runtime](https://img.shields.io/badge/runtime-.NET%2010-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4.svg)](#quick-start)
[![CI](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/actions/workflows/ci.yml/badge.svg)](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/actions/workflows/ci.yml)

AudioGrab is an offline Windows desktop tool: drop video files into its window and it immediately extracts the audio as MP3 files with the same names as the sources. When you need a rough cut, split the video repeatedly on a timeline, delete segments or trim the start and end, then extract the seamless join of the kept segments. The app has one main window and one trim window, makes no network requests and uploads nothing. On first launch it chooses Chinese or English from the Windows display language and keeps that choice afterward.

[Project page](https://yang-yty123.github.io/audiograb-video-audio-extractor/) · [Releases](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/releases) · [中文 README](README.md)

## Screenshots

| Chinese main window | English main window |
| --- | --- |
| ![Chinese main window](docs/screenshots/main.png) | ![English main window](docs/screenshots/main-en.png) |
| ![Chinese trim window](docs/screenshots/trim.png) | ![English trim window](docs/screenshots/trim-en.png) |

## What it is

AudioGrab turns “keep the sound from this video” into a desktop tool without projects, tracks or render settings. Supported videos enter a queue as soon as they are dropped, and by default produce an MP3 with the same base name in the source folder; one shared output folder can be selected instead. The trim window only decides which audio ranges to keep: its timeline shows original video time, gray areas mark deleted or trimmed spans, and confirming the edit feeds those ranges directly into the extraction pipeline without writing an intermediate video.

## What problem it solves

- Screen recordings, lectures, interviews and stream captures only need the sound, yet using a general video transcoder means setting containers and codecs for each file.
- Removing the start, the end or several sections in the middle of a video usually means exporting a trimmed video first and extracting its audio second.
- Online converters require uploading the original file, which is unsuitable for local or private recordings and inconvenient for batches of files with Chinese names.
- Dropping several files at once needs a clear queue order, a concurrency limit, per-item status and a failure reason; one bad file must not stop the batch.

## Key features

| Feature | Description |
| --- | --- |
| Drop and start | Accepts 24 video file extensions; dropping onto the window or clicking to choose files queues them immediately, with no project setup. |
| Same-name MP3 | Writes to the source video's folder by default, keeping the source base name and using the `.mp3` extension; output is 192 kbps stereo MP3 with ID3v2.3. |
| Output folder | A shared output folder can be selected; restoring the default returns to each source video's folder. |
| Bounded queue | Files queue in drop order and run 1–8 at a time, default 3. |
| Per-task state and retry | Each file shows Queued / Processing / Completed / Failed with progress; a failed item explains why and can be retried after selection. |
| Load and file location | The status bar shows the number of concurrent tasks and the combined working set of AudioGrab and its running FFmpeg children; show the exported file or open the output folder from the window. |
| Trim preprocessing | Playback preview, repeated splits at any position, multi-select segment deletion, start/end handle dragging, undo / redo / reset; playback skips deleted ranges. |
| Seamless joining | After confirming, kept segments are joined in their original order and extracted directly; no intermediate video, black frames or manual alignment. |
| Trim is optional | Videos that are never trimmed go straight to full-track extraction. |
| Compatible preview | MP4/M4V files with allowed codecs play directly; other H.264 sources are remuxed without re-encoding; everything else gets a temporary 854×480 H.264/AAC proxy for the trim window only. |
| Chinese and English UI | First launch detects the Windows display language: Simplified Chinese, Traditional Chinese and Hong Kong/Macao/Taiwan Chinese environments use Chinese, all others use English; later launches keep the last choice. The toggle button always names its target language, and the main window, trim window, statuses, error reasons, custom dialogs, file picker and text-box context menus switch immediately. |
| Local and portable | No network access, installer or administrator rights. The first-run result, output directory and concurrency are saved in `%LocalAppData%\AudioGrab\settings.json`. |

If AudioGrab saves you a step, a GitHub star helps support its maintenance.

## How it differs from similar tools

This table compares intended focus, not the upper limits of each tool:

| Tool | Primary focus | Difference from AudioGrab |
| --- | --- | --- |
| AudioGrab | Drop videos → same-name MP3, with optional trim before extraction | Focused on batch video intake and an audio deliverable; trim edits only feed audio extraction and do not produce video output. |
| HandBrake | General video transcoder | Broader codec, container, filter and preset coverage; not a single drop-to-same-name-MP3 workflow, and it has no interaction that directly joins any number of kept segments into the audio output. |
| LosslessCut | Lossless cutting and joining of video | Stronger video cutting and cross-platform support; not centered on batch MP3 extraction, and it does not use the trim result directly as the audio extraction input. |
| Audacity | Audio editor | Suited to waveform editing and post-production; no video preview and no batch video intake queue. |
| Online converters | Convert files in a browser | Require uploading; usually offer start/end trimming only, not local multi-segment delete-and-join workflows, and cannot work offline. |
| FFmpeg CLI | General media processing | The most flexible foundation, but queues, timelines, per-item status, error explanations and retries all have to be built from commands or scripts. |

## Technology choices and implementation notes

### WinForms main window and WPF trim window

The main window uses native WinForms controls for the task list, output folder bar, concurrency selector and status bar; startup and ordinary list operations do not depend on a browser engine. The trim window uses WPF `MediaElement` for playback, with a custom-drawn WinForms timeline hosted in WPF's `WindowsFormsHost`. Electron, Tauri and WebView2 were not used: this tool needs no cross-platform UI and no web front-end ecosystem, so avoiding a browser runtime reduces resident overhead and dependency surface. The tradeoff is two UI lifecycles and window-ownership rules that have to be handled deliberately.

### Trimming without producing an intermediate video

The common “trim the video, then extract audio” route decodes and re-encodes a trimmed video first: it costs time and disk space and adds an unnecessary generation loss. AudioGrab treats kept segments as inputs to a single FFmpeg audio filter graph:

```text
[0:a:0]atrim=start=0:end=3,asetpts=PTS-STARTPTS[a0];
[0:a:0]atrim=start=5:end=7,asetpts=PTS-STARTPTS[a1];
[a0][a1]concat=n=2:v=0:a=1[aout]
```

Audio is encoded once, as MP3. Segment boundaries are maintained in original source time, so deleting segments preserves the order of the rest; confirming does not export a video first, so there are no black frames or manual alignment. If playback is unavailable, the trim window's preview files are irrelevant to the extraction ranges.

### One ffmpeg.exe, isolated in its own processes

Probing and extraction use the external `ffmpeg.exe`; the app does not require `ffprobe` and does not link libav into the main process. FFmpeg handles the 24 accepted container extensions, failures stay inside a child process, and cancelling a task terminates its process tree. Background FFmpeg processes run at low priority. Each task has its own cancellation token and generation, so a stale result cannot overwrite a newer task after re-trimming. Extraction writes `~ag_*.part.mp3` next to the final output and atomically replaces the same-name file only after validation.

### The timeline uses original source coordinates

`TrimProject` tracks both source and edited coordinates. The timeline uses source time: gray spans are removed portions, dragging the head or tail handle only moves the corresponding boundary of the first or last kept segment, and deleting any number of segments does not shift the positions shown for the others. During playback a timer checks whether the playhead enters a removed range and jumps to the start of the next kept segment, so preview and the visible timeline agree. The minimum kept segment is 0.1 seconds.

### Compatibility preview instead of guessing at the system decoder

WPF `MediaElement` supports a limited set of containers and audio codecs. AudioGrab checks file extensions and codecs first: MP4/M4V with H.264 and AAC, MP3, MP2, AC-3, E-AC-3 or ALAC plays directly; H.264 in other containers is first remuxed with `-c copy` into a temporary faststart MP4; only if that fails does it generate an 854×480 proxy with libx264 veryfast / CRF 28 and AAC 128 kbps. Proxies live under `AudioGrab\Preview` in the system temp folder, are cleaned on exit, and stale remnants are removed at startup. Long or unusual videos can take time to prepare a preview, but preview preparation only affects the editing experience.

### One resource set, not two separate UIs

UI text lives in `src/AudioGrab/Localization/Strings.zh-Hans.json` and `Strings.en.json`, with the same key set in both. `Loc.T` reads the current language, falls back to the other language and then to the key itself when a key is missing, and never throws or renders a blank. Dynamic errors use `LocalizedText` to store a key and arguments and resolve them when drawn, so existing task statuses and failure reasons update immediately when the language changes. The first run detects the Windows display language from `CultureInfo.CurrentUICulture`, chooses Chinese for any Chinese culture name and English otherwise, and saves the result immediately; later launches use only the stored `Language` value.

Windows' built-in MessageBox, file pickers and text-box context menus follow the operating-system language and cannot switch inside the app. AudioGrab therefore provides matching custom message, file/folder picker, name-input and text-box context-menu components, all reading current language resources when created. The toggle button label also comes from the resource table: the Chinese UI shows `Switch to English`, and the English UI shows `切换为中文`, naming the target language in both cases.

### Queue, memory and state

The task list is scoped to the current session; settings are persisted separately. The scheduler starts queued tasks in list order up to the concurrency limit and starts the next one as soon as a task completes or fails. The memory figure is the sum of the current process and tracked FFmpeg child working sets, not system-wide free memory. Failed items stay in the list with their reason; retry increments the task generation and queues it again.

## Quick start

1. Download `AudioGrab-v1.0.0-win-x64.zip` from [Releases](https://github.com/Yang-YTY123/audiograb-video-audio-extractor/releases/tag/v1.0.0).
2. Extract it anywhere and run `AudioGrab.exe`. The release includes `ffmpeg\ffmpeg.exe`; no .NET runtime installation or administrator rights are required. Keep `AudioGrab.exe` and `ffmpeg\ffmpeg.exe` in their relative locations.
3. Drop one or more videos onto the large area at the top of the window, or click it to choose files. Processing starts immediately without further confirmation.
4. By default the MP3 goes to the source video's folder with the same base name and a `.mp3` extension. Select a task and click **Show output file** to select the result in File Explorer, or **Open output folder**.
5. To trim, select a task and click **Trim...**. Click the timeline to seek, then **Split** as many times as needed; use **Delete selected** for Ctrl/Shift multi-selection; drag the head/tail handles to trim the start or end. Playback skips gray areas. Confirming joins the kept segments in order and immediately extracts audio; cancelling leaves the task unchanged.
6. Set the output folder and concurrency at the top: **Choose...** selects a shared folder, **Default** restores the source-folder behavior, and concurrency ranges from 1 to 8 with a default of 3. The status bar shows concurrency and working-set usage.
7. The language button sits to the right of the output-folder row and at the lower right of the trim window; an English UI shows `切换为中文`, a Chinese UI shows `Switch to English`, and clicking switches immediately. The first choice persists. Delete `%LocalAppData%\AudioGrab\settings.json` or the whole AudioGrab settings folder to make the next launch detect the Windows display language again.

### Build from source

Requirements: Windows 10/11 x64 and the .NET 10 SDK. The repository does not commit `ffmpeg.exe` (about 105 MB as a single file); put FFmpeg at `ffmpeg\ffmpeg.exe`, install it on `PATH`, or set `AUDIOGRAB_FFMPEG` before building or testing. Runtime lookup order is `AUDIOGRAB_FFMPEG` → `ffmpeg\ffmpeg.exe` next to the app → `ffmpeg.exe` next to the app → `PATH`.

```powershell
git clone https://github.com/Yang-YTY123/audiograb-video-audio-extractor.git
Set-Location audiograb-video-audio-extractor

# 1) Build; release builds are checked with warnings as errors
dotnet build src\AudioGrab\AudioGrab.csproj -c Release -warnaserror

# 2) Run the automated tests (fixtures in the repo root + FFmpeg from env/PATH or ffmpeg\ffmpeg.exe)
dotnet run --project tests\AudioGrab.Tests\AudioGrab.Tests.csproj -c Release

# 3) Publish a self-contained single-file win-x64 build; FFmpeg stays alongside it
dotnet publish src\AudioGrab\AudioGrab.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
  -o artifacts\publish
```

The repository's CI runs the same build and test commands on `windows-latest` after installing FFmpeg; it does not rely on a committed FFmpeg binary.

## Honest limitations

- Windows 10/11 x64 only; the verified environment is Windows 11 10.0.26200 with a Chinese display language and 150% scaling. There are no Linux, macOS, ARM or 32-bit builds.
- MP3 only: 192 kbps, stereo, ID3v2.3. No AAC, FLAC, WAV, bitrate or channel-layout choices; multichannel sources are mixed to stereo and only the title metadata is written.
- Trimming only affects audio extraction. There is no trimmed-video export and no video re-encoding, subtitle handling, filters or frame-accurate cutting.
- Cut points depend on FFmpeg audio timing and MP3 frame boundaries, not sample-level lossless editing. With the test fixtures, a 10-second source, a six-second keep after removing two sections and an eight-second head/tail trim all stay within the 0.25-second assertion tolerance. Each segment needs at least 0.1 seconds and at least one segment must remain.
- Preview depends on the Windows WPF media stack and temporary proxies. Long videos and unusual codecs can take a while to prepare and use temp space. A preview failure does not stop direct audio extraction, but the trim window may not show video.
- The task list is not persisted: closing the app loses the queue and any trim selections. Only output folder, concurrency and UI language are saved.
- All 24 extensions are accepted by extension filtering and checked through FFmpeg, but automated coverage uses only two synthetic fixtures: H.264/AAC MP4 and video-only MPEG-4 AVI. Not every container/codec pair is guaranteed to decode. DRM-protected, damaged or audio-less files fail with a reason.
- Output files use the source base name; an existing `.mp3` of the same name in the output folder is overwritten. A failure does not leave a partial final file, but a successful overwrite is not confirmed first.
- Tasks queue in drop order; there is no recursive folder scan, playlist import or command-line batch mode.
- UI languages are Chinese and English only. First-run detection was exercised on a Chinese system; other languages are covered by culture-name unit tests but not by a full UI pass on a real English Windows installation.
- The file picker is a simplified built-in picker without Quick Access, search, recent locations or network-location navigation.
- The build is an unsigned portable executable, so Windows SmartScreen may show an unknown-publisher warning. There is no installer, auto-update or code signature. The bundled FFmpeg adds about 105 MB and brings GPLv3 redistribution obligations.
- Automated tests do not include UI automation: GUI verification was performed with scripts and manual checks on a Chinese Windows 11 system; CI builds and runs the 62 core/localization checks only.

## If you are looking for…

If you are looking for a free offline Windows tool that converts videos to MP3 without uploading files, accepts several videos at once and processes them in a queue, and lets you split a video, delete several sections or trim the start or end before directly joining the kept audio into one MP3, AudioGrab is built for those scenarios.

## Maintenance

AudioGrab is a personal project. It will continue to be maintained and issues will be read carefully; fixes and replies depend on available personal time, and no response time is promised. When reporting, include the Windows version, the source's rough container/codec, steps to reproduce and the error shown in the app. Please do not upload original videos or audio that contain private material.

## Tests and quality

Verified environment: Windows 11 x64 10.0.26200 (Chinese display language, 150% scaling), .NET SDK 10.0.403, FFmpeg 9.0.2 essentials build.

### Standard tests

| Test type | Content | Result |
| --- | --- | --- |
| Automated logic and integration tests | `tests/AudioGrab.Tests`: 35 core checks + 27 localization checks | 62/62 passed |
| Release smoke test | Release extracted to a fresh directory with a fresh settings directory: first-run Chinese detection, persistence, English switch, real MP3 extraction, trim window open/close, clean exit | 12/12 passed |
| UI walkthrough | Chinese Windows 11 environment: immediate switching in the main and trim windows, first-run detection, persistence across restarts, re-detection after deleting settings, custom file/folder/name/message dialogs, text-box context menu, Chinese and space-containing paths | all passed |
| CI | `.github/workflows/ci.yml` installs FFmpeg on `windows-latest`, builds with warnings as errors and runs the 62 checks | latest status in the CI badge above |
| Static checks | Release build: 0 warnings; 213 keys in each language resource with matching key sets; no hard-coded Chinese UI text in UI source and no system MessageBox/file-dialog calls left | passed |

### Project-specific verification

- **Real FFmpeg output path.** The synthetic fixture `testdata/sample10s.mp4` (H.264/AAC, 10 seconds) yields a 10.00-second MP3 on full extraction; splitting it into five segments, deleting B and D and keeping three yields a 6.00-second MP3; a head/tail trim yields 8.00 seconds. Probed durations stay inside the assertion tolerance. `testdata/video_only.avi` (3 seconds, no audio) is expected to fail with the “no audio track” reason.
- **Trim order and output.** Tests cover multi-segment deletion from a five-segment 10-second source, head/tail trimming, undo/restore, rejection of invalid splits, direct/proxy preview preparation, temp cleanup, final 100% progress and partial-file cleanup.
- **Bilingual state after switching.** All 213/213 resource keys match; missing keys fall back to the other language then to the key, and missing format arguments do not throw; Chinese culture names (zh-CN, zh-SG, zh-TW, zh-HK, zh-MO, zh-Hant) select Chinese while en-US, ja-JP, de-DE and fr-FR select English; first-run detection is saved, a manual choice persists, deleting settings re-detects, and stored error messages re-resolve in the new language.
- **Observed UI footprint.** Status-bar working-set readings observed around 66–80 MB with the main window idle and around 90 MB when three queued tasks started in one Windows 11 run. This is the sum of process working sets; it varies with OS, media complexity and phase and is not a memory limit or a performance benchmark.
- **Not covered.** There are no long soak/leak tests, disk-full or permission-denial fault injection, or dedicated multi-monitor, high-contrast or screen-reader testing, and no item-by-item walkthrough on real English or other non-Chinese Windows. UI automation does not run in CI. Fixtures are synthetic and contain no real user media.

## License

AudioGrab's own code is released under the MIT License; see [LICENSE](LICENSE). The release bundles FFmpeg 9.0.2 essentials build under the GPLv3; source, license links and redistribution notes are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
