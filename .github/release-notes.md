## What's Changed

The app has a new layout, updates itself from now on, and brings everything the Cloudflare bypass needs. The browser extension shows one clear card per video.

> [!IMPORTANT]
> **Coming from 2.1.8 or older, update by hand one last time:** close the app, unzip this release and copy its files over your old folder. Then press the reload button of the extension on `chrome://extensions`. Your settings stay.

### ✨ Highlights

- **New layout.** A sidebar with **Downloads**, **New download** and **Settings** replaces the one long form. New download asks only for the link, the folder, the name and what to download. Every other option has a plain name and a one-line explanation, in a view of its own. It fits screens from 640×440 up to 4K.
- **The app updates itself.** **Settings, Updates** downloads the next release, checks its SHA-256 checksum and installs it on **Restart now** or when you close the app. Your settings and unfinished downloads stay. If a file cannot be replaced, the old version is put back.
- **Cloudflare bypass: nothing to install.** Python and `curl_cffi` are in the `python` folder beside the app. Keep that folder there. The zip is about 14 MB larger.
- **One card per video in the browser extension.** Each card shows the page title, the length and the qualities as buttons, and **Download** says what you get, for example `Download 1080p · about 2.2 GB`.
- **Download selected** sends several streams from the browser to the app at once, each with its own headers. Thanks to @biao-1010 for proposing it in #8.
- **Faster merge in CF Direct mode**, about twice as fast with 200 segments of 4 MB. It is slower with very large segments (200 of 15 MB: 6.0 s to 7.5 s). Thanks to @biao-1010 for proposing it in #7.

### ⚙️ Settings to check

These defaults are new. If you saved your settings before, your old values stay, so change them yourself:

- **Mux into one file** is on: one video with sound, not two files.
- **Merge while recording** is on: a live recording gives one video file.
- **Retries per segment** is 7. Before, the engine used 7 even when the box said 3. If yours says 3, you now get 3.

### 🔧 Fixes

- **Progress no longer flickers** between the video and the sound. The row adds all tracks up.
- **A picked quality downloads that quality.** 144p in the extension could download 1440p.
- **Live recordings no longer disappear** when *Merge while recording* is off or *Skip merge* is on.
- **A Download click in the browser that opens the closed app** downloads what you clicked. It could fail, or download a link from the clipboard.
- **Your own file in *Add files to mux* is no longer deleted.** The bundled engine is a newer official build (`7849be8`), which also reads HLS playlists with variables (`#EXT-X-DEFINE`).
- **A download with several video or audio tracks no longer hangs** when *Pick the best tracks automatically* is off.
- **Subtitles are saved in the format you pick**, SRT or VTT.
- **The Cloudflare bypass works in a folder with any name**, also with Thai or Chinese letters in the path.

<details>
<summary><b>More fixes and changes in the app</b></summary>

- **Downloads page:** a first-run check of the engine, FFmpeg and the browser bridge. Rows show the host, format, size, speed, time left and the last warning. Closing with active downloads asks first, and **Discard** names the folder it deletes.
- **Drag and drop** shows what each file will do and never starts a download by itself.
- **Tool Check** (was Environment Doctor) shows results and problems in one table.
- **Browser captures never open a dialog.** A name in use gets the next free name (`Movie (2)`). Any other problem shows as a Failed row with the reason, and **Resume** tries again.
- **Tracks that cannot be put into one file**, for example VP8 in MP4, stay as separate files, and the row says so.
- **The log level no longer changes the result.** At *WARN*, *ERROR* and *OFF* a finished download could count as failed.
- **The log of a Cloudflare download or a batch is readable**, also with names that are not in English.
- **A broken Python on the PATH** no longer opens a Windows "System Error" window.
- **Batch lists** start where Windows does not look for programs in the current folder, and no longer get the cookie of the last browser capture.
- **Resume** keeps the track choice of the row and asks before it uses a save name of another active job.
- **Cloudflare proxy engine:** DASH manifests with nested `BaseURL` elements or behind a redirect load from the right address, and a failed run is no longer shown as done.
- **A save name of only dots** can no longer point the cleanup at the temp folder itself.

</details>

<details>
<summary><b>More changes in the browser extension {extension}</b></summary>

- The header says **App linked** when the app is open and **App ready** when a click on Download will open it.
- Small files, such as hover previews, are folded away. **Delete temp files after download** moved to **Options**.
- Several videos on one page can be told apart by their length and address.
- Streams that a page loads through its service worker, and qualities on hosts that allow every site, are found.
- A video keeps the title of its own page when you go on to the next one in the same tab.
- The Cloudflare fingerprint fits your browser: Chrome, Edge, Brave and Opera, or Firefox.
- **Undo after Clear** brings the streams back, and **Select all streams** selects every stream.
- Better support for the keyboard, screen readers and high contrast.

</details>

### 🔒 Security

- **Browser extension:** only the `cf_clearance` cookie is taken from the page's cookie jar for a stream host.

### 📝 Known Limitations

- **CF Direct** does not support fMP4, separate audio tracks or byte-range HLS, and always takes the best quality. **Auto** hands such streams to the proxy engine.
- **CF Proxy + RE** does not use a custom or system proxy, because N_m3u8DL-RE talks only to the local proxy.
- **Copy as list** uses one set of headers for the whole list. Use **Download selected** for links from different sites.

The changelogs of the [app](https://github.com/naravid19/N_m3u8DL_RE_GUI/blob/v{version}/CHANGELOG.md) and the [extension](https://github.com/naravid19/N_m3u8DL_RE_GUI/blob/v{version}/extension/CHANGELOG.md) list everything.

**Full Changelog**: https://github.com/naravid19/N_m3u8DL_RE_GUI/compare/{previous}...v{version}

---

| Platform | Download | Contents |
| --- | --- | --- |
| **Windows x64** | [N_m3u8DL_RE_GUI_v{version}.zip](https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/download/v{version}/N_m3u8DL_RE_GUI_v{version}.zip) | The app with N_m3u8DL-RE, FFmpeg, Python for the Cloudflare bypass, and both extensions. Unzip and run, nothing to install. |
| **Chrome / Edge / Brave** | [nre-stream-bridge-v{extension}-chrome.zip](https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/download/v{version}/nre-stream-bridge-v{extension}-chrome.zip) | N-RE Stream Bridge extension only |
| **Firefox** | [nre-stream-bridge-v{extension}-firefox.zip](https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/download/v{version}/nre-stream-bridge-v{extension}-firefox.zip) | N-RE Stream Bridge extension only. Or install from [Firefox Add-ons](https://addons.mozilla.org/en-US/firefox/addon/n-re-stream-bridge/) |

Verify downloads with `SHA256SUMS.txt`. GitHub builds these files from the tagged source with [this workflow](https://github.com/naravid19/N_m3u8DL_RE_GUI/blob/v{version}/.github/workflows/release.yml).

---

This application is a **GUI wrapper only**. All downloading and processing is handled by [N_m3u8DL-RE](https://github.com/nilaoda/N_m3u8DL-RE) and [FFmpeg](https://ffmpeg.org/). For issues related to downloading or media processing failures, please refer to their respective repositories.

Distributed under the MIT License.
