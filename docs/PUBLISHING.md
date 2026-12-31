# 发布与站点维护

## 项目小站

- 源文件：仓库 `docs/`，由 GitHub Pages 以 `main / docs` 发布。
- 地址：<https://yang-yty123.github.io/audiograb-video-audio-extractor/>。
- 页面只有 `docs/index.html` 一个入口，中英文共用该页：`?lang=zh`、`?lang=en`；主题用 `?theme=light`、`?theme=dark`，选择会写入 `localStorage`（`audiograb-lang`、`ayang-theme`）。
- `docs/sitemap.xml` 列出中文、英文两个语言版本，并带 `hreflang` 互指；`docs/.nojekyll` 关闭 Jekyll 处理。
- 站点的根 `robots.txt` 在个人主页仓库 `Yang-YTY123/Yang-YTY123.github.io`，本项目不另建 robots 文件；新增站点时只在其 `Sitemap:` 列表追加一行。

IndexNow key 文件为 `docs/d7c7647749664d62a8cf1590c582eb1a.txt`，内容即该 32 位 key。页面或 sitemap 更新并部署完成后，向 IndexNow 重新提交全部页面（中文与英文）：

```powershell
$body = @{
  host = 'yang-yty123.github.io'
  key = 'd7c7647749664d62a8cf1590c582eb1a'
  keyLocation = 'https://yang-yty123.github.io/audiograb-video-audio-extractor/d7c7647749664d62a8cf1590c582eb1a.txt'
  urlList = @(
    'https://yang-yty123.github.io/audiograb-video-audio-extractor/',
    'https://yang-yty123.github.io/audiograb-video-audio-extractor/?lang=en'
  )
} | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri 'https://api.indexnow.org/indexnow' -ContentType 'application/json; charset=utf-8' -Body $body
```

## Release

- 发布使用语义化版本，tag 形如 `v1.0.0`；Release 资产必须从该 tag 的提交构建，不替换已发布版本的资产。
- 二进制资产：`AudioGrab-v1.0.0-win-x64.zip`，包含 `AudioGrab.exe` 与 `ffmpeg\ffmpeg.exe`。
- 源码资产：从 `git archive` 生成的 `audiograb-video-audio-extractor-1.0.0-source.zip`，不包含 `ffmpeg.exe`、构建产物和测试截图。
- 发布前在同一提交上运行：

```powershell
dotnet build tests\AudioGrab.Tests\AudioGrab.Tests.csproj -c Release -warnaserror
dotnet run --project tests\AudioGrab.Tests\AudioGrab.Tests.csproj -c Release --no-build
```

- 发布说明包含版本摘要、安装方式、两个资产的 SHA-256 与字节数；校验值必须与 Release 资产一致。
- 更新站点下载链接或 README 中的版本号时，同步更新 `docs/index.html`、`README.md`、`README.en.md` 与 Release 说明，并重新执行上面的 IndexNow 提交。
