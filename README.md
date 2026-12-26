<!-- Improved compatibility of back to top link: See: https://github.com/othneildrew/Best-README-Template/pull/73 -->

<a id="readme-top"></a>

**English** | [简体中文](README.zh-CN.md)

<!-- PROJECT SHIELDS -->

[![Version][version-shield]][version-url]
[![Tests][ci-shield]][ci-url]
[![Firefox Add-on][firefox-shield]][firefox-url]
[![.NET][dotnet-shield]][dotnet-url]
[![WPF][wpf-shield]][wpf-url]
[![C#][csharp-shield]][csharp-url]
[![License][license-shield]][license-url]

<!-- PROJECT LOGO -->
<br />
<div align="center">
  <a href="https://github.com/naravid19/N_m3u8DL_RE_GUI">
    <img src="images/logo.ico" alt="Logo" width="80" height="80">
  </a>

  <h3 align="center">N_m3u8DL-RE GUI</h3>

  <p align="center">
    A modern, user-friendly Windows GUI wrapper for the powerful N_m3u8DL-RE CLI tool.
    <br />
    <br />
    <a href="https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/latest"><strong>Download for Windows x64</strong></a>
    ·
    <a href="https://addons.mozilla.org/en-US/firefox/addon/n-re-stream-bridge/"><strong>Firefox add-on</strong></a>
    <br />
    <br />
    <a href="#getting-started">Getting Started</a>
    ·
    <a href="https://github.com/nilaoda/N_m3u8DL-RE">Original CLI Tool</a>
    ·
    <a href="https://github.com/naravid19/N_m3u8DL_RE_GUI/issues/new?labels=bug">Report Bug</a>
    ·
    <a href="https://github.com/naravid19/N_m3u8DL_RE_GUI/issues/new?labels=enhancement">Request Feature</a>
  </p>
</div>

<!-- ABOUT THE PROJECT -->

## About The Project

<div align="center">
  <img src="images/screenshot.png" alt="Product Screenshot" width="80%">
</div>

**N_m3u8DL-RE GUI** provides a graphical interface for the [N_m3u8DL-RE](https://github.com/nilaoda/N_m3u8DL-RE) command-line tool. It makes downloading DASH, HLS, and MSS streams incredibly easy—no need to memorize complex command-line arguments anymore!

### Main Benefits:

- 🚀 **No command-line memorization** - Common options are available through simple UI controls.
- ⚡ **Multi-Job Concurrent Downloads** - Download multiple streams simultaneously with configurable concurrency (1–8 jobs), a job list with size, speed and time left for each download, and individual Resume, Stop, Open Folder, and Remove controls.
- ⏯️ **Resume Interrupted Downloads** - Resume stopped or failed downloads right from the job list with 1-click **Resume** or on application startup. Seamlessly attach a fresh stream link or new title (since signed CDN URLs expire quickly) and resume without losing previously downloaded chunks.
- 🎬 **Native Abyss & Hydrax Support** - Direct AES-CTR chunk decryption and assembly for Abyss / Hydrax links without external tools, with a picker when a video offers several qualities.
- 🌏 **Speaks Your Language** - The whole interface, status messages included, switches instantly between English, 简体中文, and 繁體中文.
- 📦 **Batch processing** - Download multiple streams from text files or folders with one click.
- 🔒 **Privacy First** - Your settings and headers are automatically saved between sessions and heavily encrypted using Windows DPAPI.
- 🛡️ **Cloudflare WAF Bypass** - Built-in TLS fingerprint impersonation to bypass Cloudflare security seamlessly.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

---

<!-- GETTING STARTED -->

<a id="getting-started"></a>

## Getting Started (Installation)

We have intentionally kept the installation process as simple as possible. No installers, no complicated setups.

### 1. Download

Download `N_m3u8DL_RE_GUI_v<version>.zip` from the [latest release](https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/latest).

### 2. Extract

Extract the `.zip` file anywhere on your computer. Inside the folder, you will find the app, the tools it needs and the optional browser extension:

```text
N_m3u8DL_RE_GUI_v<version>/
├── N_m3u8DL_RE_GUI.exe    <-- The main application (Double click this!)
├── N_m3u8DL-RE.exe        <-- The core download engine
├── ffmpeg.exe             <-- The video/audio muxing engine
├── m3u8_cf_bypass.py      <-- The Cloudflare TLS bypass script
├── python/                <-- Python with curl_cffi, which runs that script
├── extension-chrome/      <-- Optional Chrome / Edge / Brave companion extension
└── extension-firefox/     <-- Optional Firefox companion extension
```

### 3. Run

Simply double-click `N_m3u8DL_RE_GUI.exe` to launch the application.

> [!NOTE]
> **Cloudflare Bypass:** The release brings its own Python with `curl_cffi` in the `python` folder, so there is nothing to install. Keep that folder next to the app. Only when you run the app from source, install Python and run `pip install --upgrade curl_cffi`.

### Updating

- **From 2.1.9 on:** open **Settings, Updates**, press **Download update**, then **Restart now**. If you close the app instead, it installs the update then. Your settings stay. In Chrome, Edge and Brave, the extension popup then shows **Finish update**; one click runs the new extension. Firefox updates the add-on by itself.
- **From 2.1.8 or older, once:** close the app, unzip the new release, and copy its files over your old folder. Then press the reload button of the extension on `chrome://extensions`.
- The app folder must be writable. If the app sits in `Program Files`, move the folder somewhere else first.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

---

<!-- USAGE -->

## Usage Guide

### Quick Start

1. **Paste the link** - Open **New download** and paste your `.m3u8`, `.mpd`, or stream URL.
2. **Choose what to download** - Video and audio, audio only, or subtitles only. Every other setting is in the **Download options** view.
3. **Press Start download** - The application builds the CLI command, starts the download and shows it on the **Downloads** page.

### Input Methods Supported

| Method      | How to use                            |
| ----------- | ------------------------------------- |
| ⬇ 1-Click Download | Click **⬇ Download** in the Browser Extension to automatically queue and start downloads in the GUI over Native Messaging. |
| 📋 Paste from Browser | Copy a request as cURL from browser DevTools (F12) or click **Copy as cURL** in the Browser Extension, then click **📋 Paste from browser**. |
| 🗂️ HAR Capture Drop | Drag a `.har` network capture onto the GUI. If multiple streams are found, an interactive picker window lets you select the master stream. |
| 🎬 Abyss / Hydrax | Paste an Abyss / Hydrax player link (`https://<player host>/?v=...`) or its short link directly. The GUI fetches the available qualities and downloads chunks natively. When more than one quality is offered you pick one (largest listed first); a download started by the browser extension takes the largest automatically. |
| Direct URL  | Paste a standard `.m3u8`, `.mpd`, or `.mp4` stream URL directly into the link field on **New download**. |
| Drag & Drop | Drag `.m3u8`, `.mpd`, or `.txt` files directly into the window. |
| Batch File  | Drop a `.txt` file containing multiple URLs (one per line). |
| Folder      | Drop a folder containing stream files to batch process them all. |

### N-RE Stream Bridge Browser Extension

Use the companion browser extension **N-RE Stream Bridge** in `extension-chrome/` or `extension-firefox/` for 1-click stream capture, quality selection, and multi-URL batch queues in Chrome, Edge, Brave, and Firefox:

#### Installation
- **Firefox (≥ 128) — Recommended:**
  1. Install directly from **[Mozilla Add-ons (AMO)][firefox-url]** for permanent installation and automatic updates.
  2. Launch **N_m3u8DL-RE GUI** at least once so it registers the Native Messaging Host for Firefox in your Windows registry (`HKCU\Software\Mozilla\NativeMessagingHosts\com.nm3u8dlre.gui`).
  3. *(Optional)* In `about:addons` → **N-RE Stream Bridge**, toggle **Run in Private Windows** to allow capture in private tabs.
  *(Or for local development / testing: open `about:debugging#/runtime/this-firefox`, click **Load Temporary Add-on**, and select `extension-firefox/manifest.json`).*
- **Chrome / Edge / Brave (Chromium ≥ 111):**
  1. Open `chrome://extensions` (or `edge://extensions`) and enable **Developer mode**.
  2. Click **Load unpacked** and select the `extension-chrome/` folder from the release.

#### Usage
1. Play any video or audio in your browser → click the extension icon.
2. **Single Stream:** Pick your resolution on the card (1080p, 720p, etc.) or leave it at **Best** → **`⬇ Download`** (or **`📋 Copy as cURL`**).
3. **Batch Streams:** Check multiple stream rows → click **`⬇ Download selected`** to send each one to the GUI as its own download, or **`📋 Copy as list`** to paste them as one batch list.
4. In the GUI, click **`📋 Paste from browser`** (or Ctrl+V) → All stream URLs, headers, and quality selectors are filled instantly!

> [!TIP]
> **1-click download:** once the GUI has been run at least once, the popup shows a **`⬇ Download`** button beside `📋 Copy as cURL`. It hands the stream — URL, headers, merged cookies, and the selected quality — straight to the GUI and starts the download, with no copy-paste and no window switching. If the GUI is closed, the popup says **App ready** and the click opens it. Click it while a download is already running and the stream simply queues behind it.

> [!NOTE]
> **Stream Coverage & Privacy:** Supports **HLS** (`.m3u8`), **DASH** (`.mpd`), **Smooth Streaming** (`.ism`/`/Manifest`), **Abyss/Hydrax**, standalone audio (`.m4a`, `.opus`, `.flac`, `.wav`, `.aac`, `.mp3`), and progressive formats (`.mp4`, `.m4v`, `.webm`, `.mkv`, etc.). Automatically suppresses segment flooding to keep manifests visible, shows live file sizes and confidence badges, reads the qualities of the current tab when you open the popup, and uses memory-backed `chrome.storage.session` so sensitive cookies are never written unencrypted to disk.

### How to use Cloudflare Bypass

If a website is blocking you with Cloudflare, open **New download**, then the **Cloudflare bypass** section of the options:
1. Turn on **Enable Cloudflare bypass**.
2. Choose your bypass **Engine**:
   - **Auto (Recommended)** - Downloads plain HLS directly via multi-threaded `curl_cffi`, and spins up the local proxy server for DASH/MSS/CENC streams. If a direct HLS download finds something it cannot assemble (fMP4 init segments, separate audio tracks, byte-range segments), it hands the job to the proxy engine by itself.
   - **CF Direct (HLS only)** - Directly downloads and merges plain HLS streams using concurrent worker threads. It refuses fMP4 / separate-audio / byte-range playlists instead of writing a broken file; use *Auto* or *Proxy* for those.
   - **CF Proxy + RE (DASH / MSS / DRM)** - Starts a local `--serve` ephemeral proxy server (`127.0.0.1:0`) with token authentication and SSRF protection to rewrite manifests and forward requests to N_m3u8DL-RE. A custom or system proxy is not applied on this path, because N_m3u8DL-RE only talks to the local proxy.
3. Select a browser fingerprint (`chrome` for Chrome, Edge, Brave and Opera, `firefox` for Firefox; a capture from the extension picks it for you).
4. Enter `Referer` or `CF Cookie` if needed — or simply click **📋 Paste from browser** to populate them automatically from the extension.
5. Press **Start download**.

> [!TIP]
> **Credential Privacy:** The parameters preview bar shows the real command, credentials included, so that **📋 Copy** gives you something you can paste into a terminal and run as-is. A cookie you paste is therefore visible on screen — worth knowing before you share a screenshot or a recording. Once a Cloudflare-bypass download starts, the bar is replaced by a masked snapshot of that command (`--cookie "...(masked, 412 chars)"`) for the rest of the run, while the launched process receives the full value.

> [!TIP]
> **Resuming a Stopped Download:** If a Cloudflare-bypass download is stopped or fails partway through, press **Resume** on its row, or paste the same link and save name and start it again — segments already saved to disk are detected and skipped, so the download continues instead of restarting from 0%.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

---

<!-- FEATURES -->

## Detailed Features

### Core Features
- **Universal Stream Capture** - 1-click **⬇ Download** over Native Messaging, paste browser cURL commands directly, drag-and-drop `.har` captures with automated stream ranking and picking, or use the **N-RE Stream Bridge** browser extension. Every capture starts clean: the decryption key, Cloudflare bypass, and TLS profile are reset, so nothing carries over from the previous stream; your own proxy setting is kept.
- **Resume Interrupted Downloads** - Automatically derives deterministic temp directories (`<saveDir>/.nre-tmp/<saveName>`) and persists active job metadata. On startup, detects unfinished downloads with saved segments, offers a 1-click resume workflow with a fresh stream link, or clean discards.
- **Native Abyss / Hydrax Downloader** - Built-in zero-dependency C# crypto engine that decrypts and reassembles fragmented chunks from Abyss / Hydrax players. Verifies chunk sizes on disk and resumes a stopped or interrupted download from its exact byte offset instead of restarting, with honest cancellation reporting and accurate live progress tracking. Videos offered in several qualities open a quality picker (largest first).
- **Hardened Cloudflare WAF Bypass** - Multi-threaded segment downloader (`curl_cffi`), browser fingerprint impersonation, manifest rewriter & proxy mode (`--serve`) for DASH/MSS/DRM streams, honest exit code handling, and automatic segment resume from a deterministic per-download job directory (re-running the same URL and Save Name skips segments already on disk).
- **Three pages** - A sidebar with **Downloads**, **New download** and **Settings**. Download options are grouped in seven sections (Download, Network, Security, Media, Live, Advanced, Cloudflare bypass), each with a one-line summary. The window fits screens from 640×440 up to 4K.
- **Updates inside the app** - Looks for a new release on start (you can switch this off) and shows a notice in the sidebar. **Settings, Updates** downloads it, checks its SHA-256 checksum and installs it on restart, keeping your settings and unfinished downloads. It also looks for a newer N_m3u8DL-RE engine and links to its download page.
- **Tool Check** - Built-in inspection window running `N_m3u8DL-RE doctor --json` on demand to check system platform, CPU architecture, .NET runtime, and the operational status/versions of companion utilities (`ffmpeg`, `mkvmerge`, `mp4decrypt`, `shaka-packager`), complete with color-coded status badges and 1-click JSON report copying.
- **Multi-Language Interface** - English, 简体中文, and 繁體中文, switched live in Settings with no restart. Labels, dialogs, status messages, the resume banner, and update status are all translated; the technical log stays in English. The language follows your Windows display language on first launch.
- **Full RE Support** - Compatible with all major N_m3u8DL-RE command-line arguments.
- **Batch Downloads** - Process multiple URLs from text files or drop entire folders of streams.
- **Config Persistence** - Settings are saved automatically between sessions.

### Security and Stability
- **Windows DPAPI Secret Protection** - Your custom headers, proxies, decryption keys, and IVs are safely encrypted via Windows DPAPI in your `config.json` file. No plaintext secrets!
- **Credential Privacy on Resume** - Resume job records intentionally store only the source hostname (never raw stream URLs or signed access tokens). A running Cloudflare-bypass download also replaces the parameters preview with a cookie-masked snapshot of its command; the live preview itself stays verbatim so **📋 Copy** remains copy-and-run.
- **Thread-Safe Cancellation** - Responsive process cancellation with clean token lifetime management that safely terminates child process trees.
- **In-Window Live Feedback & Progress** - Real-time progress bar, live status messages with color-coded alerts (green success, amber warnings/partials, red errors), collapsible diagnostic log, and an "Open Folder" button on completion.
- **Accessible & Keyboard Ready** - High-contrast focus visual indicators, keyboard shortcuts (`Alt+G` or `Alt+S` to start, `Escape` to stop), and full UI automation properties.
- **Automated tests** - Unit, integration, parity and accessibility tests for the app (.NET), the browser extension (Node.js) and the Cloudflare helper (Python).

### Download Options
- **Concurrent Downloads & Job Scheduler** - Download multiple streams simultaneously with configurable concurrency (default 2, up to 8), a job list with per-job progress, Resume, Stop and Remove, and collision detection.
- **Audio/Subtitle Selection** - Download audio-only or subtitles-only easily.
- **Stream Selection (Regex)** - Select or drop video/audio/subtitle streams by standard regex.
- **VOD Part Dropping (`--vod-drop-parts`)** - Discard comma-separated part indexes or ranges (e.g. `0,2-4`) in VOD mode.
- **Network Interface Binding (`--interface`)** - Bind network traffic to a specific interface name or IP address (e.g., `eth0` or `192.168.1.10`).
- **Time Range** - Download specific portions of a stream (e.g., `00:05:00-00:10:00`).
- **Speed Limit** - Set a maximum download speed to avoid throttling.
- **Custom Proxy** - Support for HTTP and SOCKS5 proxies.

### Muxing and Output
- **Mux After Done** - Put video, sound and subtitles into one `.mp4` or `.mkv` with `ffmpeg` (on by default). If that fails, the separate files stay and the job row says so.
- **Mux Import** - Import external media files during muxing.
- **Subtitle Format** - Choose between SRT and VTT for subtitles saved as their own file.

### Live Recording
- **Perform as VOD** - Treat live streams as VOD, allowing full download and pausing.
- **Live Idle Timeout (`--live-idle-timeout`)** - Automatically stop recording after N seconds with no incoming segments.
- **Live Catch-Up (`--live-catchup`)** - Download live catch-up by duration (`HH:MM:SS`) or ISO 8601 start timestamp (e.g., `01:00:00` or `2026-10-10T21:00:00+08:00`), overriding take count.
- **Merge While Recording** - Write one growing video file (on by default). When off, the engine leaves only the separate parts.
- **Pipe Mux** - Direct pipe to muxer to save disk I/O.
- **Record Limit** - Set a maximum recording duration.

### Decryption
- **Engine Selection** - Choose between MP4DECRYPT, SHAKA_PACKAGER, or FFMPEG for real-time MP4 segment decryption.
- **HLS Method Override** - Set a custom HLS decryption method.
- **Key Text File** - Load a massive list of decryption keys directly from a file.

### Advanced Control
- **Netscape Cookies File (`--cookies`)** - Load session cookies from a Netscape format text file via a file selector.
- **Custom Headers** - Add HTTP headers (Cookie, User-Agent, Origin, etc.).
- **Thread Control** - Customize thread count, retry limits, and timeout parameters.
- **Auto Subtitle Fix** - Automatically fix subtitle synchronization issues. Like *Delete After Done*, it is on by default in N_m3u8DL-RE, and unticking it really turns it off. The engine needs it to write SRT, so it is always on for that format.
- **Save Pattern** - Custom naming pattern for downloaded files.
- **Log Level** - Control output verbosity (OFF/ERROR/WARN/INFO/DEBUG).

### Building a Release

GitHub builds every release from the source on `main`: the [Release workflow](.github/workflows/release.yml) runs all tests, builds the packages and puts them in a draft release with the text of `.github/release-notes.md`. `release.ps1` checks the version and the changelogs before it starts that workflow.

To build the same bundle on your own computer, run `publish.bat` from the repository root (add `/nopause` when calling it from another script). It reads the version from `Directory.Build.props` and `extension/manifest.json`, publishes the app as a self-contained single file, adds companion binaries and extension folders, verifies output hygiene, and packages everything into an isolated `Publish\v<version>\` bundle containing:
- `N_m3u8DL_RE_GUI_v<version>\` (unpacked application folder for local testing)
- `N_m3u8DL_RE_GUI_v<version>.zip` (primary release archive)
- `nre-stream-bridge-v<ext_version>-firefox.zip` (standalone Firefox extension package for AMO / GitHub)
- `nre-stream-bridge-v<ext_version>-chrome.zip` (standalone Chrome extension package)
- `SHA256SUMS.txt` (SHA-256 checksums for all release archives; upload it with every release, because the app installs no update without it)

`N_m3u8DL-RE.exe`, `ffmpeg.exe` and `m3u8_cf_bypass.py` must sit in the repository root; if one is missing it stops before building anything. Everything is assembled in `Publish\.staging` and moved into place only after every check passes, so a failed run never leaves a half-built release.

A complete release archive must contain: `N_m3u8DL_RE_GUI.exe`, `N_m3u8DL-RE.exe`, `ffmpeg.exe`, `m3u8_cf_bypass.py`, and the `python/`, `extension-chrome/` and `extension-firefox/` folders. `python-runtime.ps1` downloads the Python files once and checks them. The version is `AppVersion` in `Directory.Build.props`, the only place it is typed; `publish.bat` checks that the built exe reports the same number, so the folder name, the zip name and the binary cannot drift apart.

<p align="right">(<a href="#readme-top">back to top</a>)</p>

---

<!-- ROADMAP -->

## Roadmap

- [x] Full N_m3u8DL-RE argument support
- [x] Batch download from text files
- [x] Multi-Language UI (English, 简体中文, 繁體中文) with live dynamic hot-switching
- [x] Dark and Light themes
- [x] Stream selection with regex
- [x] Safe config parser and Windows DPAPI secret protection
- [x] GUI Auto-Update checking system
- [x] Download progress and live status visualization
- [x] Keyboard shortcuts, visible focus rings, and screen-reader names on every control
- [x] Full WCAG 2.1 AA contrast compliance and option-conflict dependency visibility
- [x] Options grouped by task, apart from the essentials
- [x] Download queue with several downloads at once
- [x] Updates installed inside the app

<p align="right">(<a href="#readme-top">back to top</a>)</p>

---

<!-- LICENSE & DISCLAIMER -->

## Disclaimer

This application is a **GUI wrapper only**. All downloading and processing is handled by [N_m3u8DL-RE](https://github.com/nilaoda/N_m3u8DL-RE) and [FFmpeg](https://ffmpeg.org/). For issues related to downloading or media processing failures, please refer to their respective repositories.

## License

Distributed under the MIT License. See `LICENSE` for more information.

<!-- MARKDOWN LINKS & IMAGES -->
[version-shield]: https://img.shields.io/github/v/release/naravid19/N_m3u8DL_RE_GUI?style=for-the-badge&label=version&color=blue
[version-url]: https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/latest
[ci-shield]: https://img.shields.io/github/actions/workflow/status/naravid19/N_m3u8DL_RE_GUI/ci.yml?branch=main&style=for-the-badge&label=tests
[ci-url]: https://github.com/naravid19/N_m3u8DL_RE_GUI/actions/workflows/ci.yml
[firefox-shield]: https://img.shields.io/badge/Firefox_Add--on-AMO-FF7139?style=for-the-badge&logo=firefox-browser&logoColor=white
[firefox-url]: https://addons.mozilla.org/en-US/firefox/addon/n-re-stream-bridge/
[dotnet-shield]: https://img.shields.io/badge/.NET-9.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white
[dotnet-url]: https://dotnet.microsoft.com/
[wpf-shield]: https://img.shields.io/badge/WPF-Windows-0078D6?style=for-the-badge&logo=windows&logoColor=white
[wpf-url]: https://docs.microsoft.com/en-us/dotnet/desktop/wpf/
[csharp-shield]: https://img.shields.io/badge/C%23-13.0-239120?style=for-the-badge&logo=csharp&logoColor=white
[csharp-url]: https://docs.microsoft.com/en-us/dotnet/csharp/
[license-shield]: https://img.shields.io/badge/License-MIT-green?style=for-the-badge
[license-url]: LICENSE
[product-screenshot]: images/screenshot.png
