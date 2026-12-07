# Third-Party Notices and External Software Acknowledgments

**RFL Download Selector** (`GPL-3.0-only`) integrates with optional external applications and builds upon standard runtime and test dependencies. None of the external applications below are bundled into RFL Download Selector's distribution packages.

---

## 1. Optional External Applications (User-Installed)

| Application | Ownership / Upstream | Relationship | License / Distribution Conditions |
|---|---|---|---|
| **Free Download Manager (FDM)** | Softdeluxe / FreeDownloadManager.ORG | Optional external downloader (required for `.torrent` & `magnet:`) | Proprietary / vendor-licensed. Not bundled by RFL. Users must install FDM independently from [freedownloadmanager.org](https://www.freedownloadmanager.org/). |
| **Internet Download Manager (IDM)** | Tonec Inc. | Optional external HTTP/HTTPS downloader (`COM` & `/d` CLI) | Proprietary / commercial. Not bundled by RFL. Users must install and license IDM independently from [internetdownloadmanager.com](https://www.internetdownloadmanager.com/). |
| **Google Chrome** | Google LLC | Supported browser & Native Messaging host caller | Google Chrome Terms of Service / Chromium BSD components. Must be installed independently by the user. |
| **yt-dlp** | yt-dlp Contributors | Optional video/media extraction & downloading engine | The Unlicense ([github.com/yt-dlp/yt-dlp](https://github.com/yt-dlp/yt-dlp)). Not bundled by RFL; discovered automatically if installed (e.g., WinGet, Ghost Toolbox, PATH, or manual browse). |
| **FFmpeg** | FFmpeg Project | Optional media-processing helper (`--ffmpeg-location`) | GNU LGPL v2.1+ or GNU GPL v2+/v3+ depending on the user's build flags ([ffmpeg.org](https://ffmpeg.org/)). Not bundled by RFL; discovered automatically when installed locally. |

---

## 2. Development, Runtime, and Test Dependencies

| Component | Package / Version | Usage | License |
|---|---|---|---|
| **.NET 8 Desktop Runtime / SDK** | `net8.0-windows` | Runtime platform for Core, Desktop App (WPF), and Native Host | MIT License (Microsoft) |
| **xUnit** | `xunit` `2.5.3` / `xunit.runner.visualstudio` `2.5.3` | Automated unit & integration test framework (test project only) | Apache-2.0 License |
| **Microsoft.NET.Test.Sdk** | `17.8.0` | Test execution host (test project only) | MIT License |
| **coverlet.collector** | `6.0.0` | Code coverage collector (test project only) | MIT License |

All UI icons and graphics under `extension/icons/` and `src/RFL.DownloadSelector.App/Assets/` are original RFL Studios assets licensed under `GPL-3.0-only`. System typography uses Microsoft Windows Segoe UI / Segoe UI Variable system fonts provided by the host OS.
