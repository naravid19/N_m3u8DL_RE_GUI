# N-RE Stream Bridge — Browser Extension (v1.4.7)

[![Firefox Add-on](https://img.shields.io/badge/Firefox_Add--on-AMO-FF7139?style=for-the-badge&logo=firefox-browser&logoColor=white)](https://addons.mozilla.org/en-US/firefox/addon/n-re-stream-bridge/)

A lightweight Chrome / Edge / Brave / Firefox extension (Manifest V3) that observes network activity while you play a video, automatically detects stream manifests (HLS `.m3u8`, DASH `.mpd`, Smooth Streaming `.ism`/`.isml`, Abyss/Hydrax), audio streams (`.m4a`, `.opus`, `.flac`, `.wav`, `.oga`, `.weba`, `.wma`, `.aac`, `.mp3`), and progressive media (`.mp4`, `.m4v`, `.webm`, `.mkv`, `.mov`, `.flv`, `.ogv`, `.3gp`, `.avi`, `.wmv`, `.asf`, `.divx`, `.f4v`, `.mpeg`, `.mpg`), and lets you copy the exact cURL command with required headers (`Referer`, `User-Agent`, `Cookie`, `Origin`) into **N_m3u8DL-RE GUI** with 1 click.

---

## 🌟 Key Features

* **Deep In-Page Interception (MAIN World):** Hooks `JSON.parse` within the page's execution environment to discover hidden manifest URLs delivered inside API payloads that never make direct network requests. Hardened with a strict node walk budget (`MAX_NODES = 5000`), a bounded LRU cache, and non-blocking event-channel relays. Encryption keys are not sniffed; paste a `--key` yourself.
* **Ad & Tracker CDN Blocklist:** Silently drops video ad prerolls, tracking beacons, and analytics traffic from DoubleClick, Google Ad Services, imasdk, Criteo, Taboola, and Outbrain before classification.
* **Auto Page Title & Windows Sanitization:** Takes the title of the page a stream came from, also after the tab went on to the next video, strips OS-forbidden filename characters, and attaches a clean title hint to detected streams for automatic GUI naming.
* **One Card per Video:** Each card leads with the page title, then says how many qualities there are and how long the video is. The qualities (e.g. `1080p`, `720p`) are buttons on the card, and **Download** names what it takes: `Download 1080p · about 2.2 GB`. When a manifest names the address of another captured stream, that stream moves into the card, under **Links in this video**. The popup shows the cards at once, reads the manifests of the tab you opened it on (three at a time, at most 2 MB each) and keeps the answers for an hour, so opening it again sends no request. For a stream of another tab, click **Read qualities**.
* **Direct Quality Handoff via `# nre-*:` Directives:** Selecting a quality attaches a shell comment `# nre-select-video: res="1920x1080$":bwMin=5000:bwMax=5000` to the cURL payload. The GUI automatically applies the selector to the download configuration without breaking bash cURL compatibility.
* **Delete Temp Files Toggle:** The **Delete temp files after download** switch under **Options** in the popup header (on by default, remembered) is sent with both **Download** and **Copy as cURL** as `# nre-del-after-done: 1` or `0`. The GUI sets its *Delete Temporary Files After Done* box to match; a payload without the directive leaves the GUI's own setting alone.
* **Content-Disposition Header Classification:** Fallback filename detection from `Content-Disposition: attachment; filename="..."` headers so streams with extensionless or opaque query URLs are classified properly.
* **Multi-Select & Batch Export:** Select multiple stream URLs using checkboxes or Select All, then click **`📋 Copy as list`**. Pasting into **N_m3u8DL-RE GUI** instantly generates a numbered batch run.
* **Download selected:** With the desktop app found, **Download selected** in the multi-select bar sends every selected stream to the app, one after another, each with its own headers and cookies. Streams with the same page title get unique save names (`Movie`, `Movie (2)`). Sending runs in the extension's background worker, so closing the popup does not stop it.
* **Page Grouping & 420px Adaptive UI:** "All Recent" streams are neatly grouped by origin domain with visible card hierarchy, live relative timestamps, and WCAG AA contrast compliance.

---

## 📺 Supported Stream Formats

| Format / Kind | Detection Rules & MIME Types |
|---|---|
| **HLS** | `.m3u8`, `.m3u` path extension; `*mpegurl*` content types (`application/x-mpegurl`, `audio/x-mpegurl`) |
| **DASH** | `.mpd` path extension; `application/dash+xml`, `video/vnd.mpeg.dash.mpd` |
| **Smooth Streaming (MSS)** | `.ism`, `.isml` path extensions, paths ending in `/Manifest`; `application/vnd.ms-sstr+xml` |
| **Abyss / Hydrax** | Known player hosts with `/?v=`, and their short links |
| **Progressive Media** | `.mp4`, `.m4v`, `.webm`, `.mkv`, `.mov`, `.flv`, `.ogv`, `.3gp`, `.avi`, `.wmv`, `.asf`, `.divx`, `.f4v`, `.mpeg`, `.mpg` extensions or `Content-Disposition` filename; `video/*` content type |
| **Standalone Audio** | `.m4a`, `.opus`, `.flac`, `.wav`, `.oga`, `.weba`, `.wma` extensions or `Content-Disposition` filename; `.aac`/`.mp3` with explicit `audio/*` content type |
| **Low-confidence Hints** | Manifest extensions or format hints (`?type=m3u8`, `?format=hls`, `?format=mpd`) in query strings (labeled "Might not be a video" until the manifest is read) |

> [!NOTE]
> **What is NOT detected:** DRM-encrypted streams (Widevine/PlayReady keys are not bypassed by network capture) and streams that the browser itself cannot access.

---

## 🚀 Installation (Takes 30 seconds)

> [!NOTE]
> **Browser Requirements:** Requires Chrome 111 or newer (or equivalent Chromium build in Edge/Brave) or Firefox 128 or newer.

> [!NOTE]
> **Incognito windows are isolated in Chrome, Edge and Brave.** If you enable the extension in incognito mode, anything it captures there stays there — it runs as its own instance with its own memory, so a stream sniffed in an incognito window never appears in the normal window's list. Firefox runs one instance for both: if you turn on **Run in Private Windows**, streams of private windows also show under **All Recent** in normal windows.

### Chrome / Edge / Brave
1. Open your browser's extensions page:
   - **Google Chrome / Brave:** Navigate to `chrome://extensions`
   - **Microsoft Edge:** Navigate to `edge://extensions`
2. Enable **Developer mode** (toggle switch in the top-right corner).
3. Click **Load unpacked** (top-left).
4. Select the `extension-chrome/` folder from the release (or `extension/` in a source checkout).
5. Keep that folder and keep Developer mode on. When the app updates itself, it updates this folder too, and the popup shows **Finish update**: one click runs the new version.
6. (Optional) Click the puzzle piece icon in the browser toolbar and pin **N-RE Stream Bridge**.

### Mozilla Firefox
1. **Install from Mozilla Add-ons (Recommended):**
   Install directly from **[Mozilla Add-ons (AMO)](https://addons.mozilla.org/en-US/firefox/addon/n-re-stream-bridge/)** for permanent installation and automatic updates.
2. **Manual / Development Install:**
   - Open `about:debugging#/runtime/this-firefox`, click **Load Temporary Add-on**, and choose `extension-firefox/manifest.json` from the release (or run `npm run build:firefox` inside `extension/` and choose `extension/dist-firefox/manifest.json`).
   - Do not load `extension-chrome/` (or `extension/`) in Firefox: its manifest uses the Chrome `service_worker`.
3. Run **N_m3u8DL-RE GUI (v2.1.6+)** at least once so it automatically registers the native messaging host under Windows registry (`HKCU\Software\Mozilla\NativeMessagingHosts\com.nm3u8dlre.gui`).
4. (Optional) In `about:addons` → **N-RE Stream Bridge**, toggle **Run in Private Windows** if you wish to capture streams in private tabs.

---

## 🎬 How to Use

### Single Stream with Quality Choice
1. Navigate to any video/streaming webpage and play the video.
2. Click the extension icon.
3. Click a quality on the card (e.g. `1080p`, `720p`), or leave it at **Best**.
4. Click **`⬇ Download`** to send straight to the GUI and start downloading immediately (or **`📋 Copy as cURL`**).
5. If using cURL copy: switch to **N_m3u8DL-RE GUI** and click **`📋 Paste from browser`** (or press Ctrl+V).
6. Stream URL, headers, and the quality selector are filled automatically. Press **Start download**.

### Batch Multi-Stream Download
1. Browse to multiple episodes or open several video tabs.
2. In the popup, switch to **All Recent** or select desired streams via checkboxes.
3. Click **`⬇ Download selected`** to send every selected stream to the GUI, each as its own download. Or click **`📋 Copy as list`**, then in the GUI click **`📋 Paste from browser`** or paste into the URL box.
4. A pasted list loads as a batch queue. Press **Start download** to download all in order. A list shares one set of headers, so use **Download selected** for links from different sites.

---

## 🔒 Permissions & Privacy

When installing this extension unpacked or from source, the browser prompts for host permissions (`<all_urls>`). Here is a clear, transparent explanation of what is used and why:

* **Why `nativeMessaging` is required:** it is what lets the `⬇ Download` button hand a stream to N_m3u8DL-RE GUI directly instead of going through the clipboard. Chrome will only connect the extension to the one host the GUI registers (`com.nm3u8dlre.gui`), and only that host's manifest — which names this extension's ID explicitly — is allowed to answer. No web page can reach this channel; the permission grants no network access and no access to any other program.
* **Why `<all_urls>` is required:** Video streams and manifests are hosted on third-party Content Delivery Networks (CDNs) and dynamic media servers whose domains cannot be known in advance. Intercepting outgoing request headers (such as `Cookie` and `Referer` required for protected stream playback) requires host permission matching the CDN origin.
* **Why `cookies` is required:** Cloudflare's `cf_clearance` cookie is issued against the *page's* origin, not the CDN a stream is fetched from, so the header captured off the network request alone can miss it. On "Download" or "Copy as cURL", the extension reads `chrome.cookies.getAll()` for the stream's own domain, and only the `cf_clearance` cookie from the page's domain, and merges the result into the payload. No other page cookie is ever sent to a stream host. The request's own captured `Cookie` header always wins on a name collision. This only runs when you click; it is never read in the background.
* **What is captured:** Only requests that classify as video streams or manifests (HLS, DASH, MSS, Abyss, progressive MP4/WebM, audio). For each detected stream, the extension records:
  - Stream URL
  - Every request header that survives the forwarding policy (drops transport-level headers like `Host`/`Content-Length` and browser fingerprint headers like `Sec-*`) — not just `Referer`/`User-Agent`/`Cookie`/`Origin`, so sites gating a manifest behind `Authorization` or a custom token header are still capturable
  - Originating Tab ID and timestamp
* **Where it is kept:** Stored strictly in `chrome.storage.session` (in-memory only). Data survives background service-worker sleeps within the browsing session, but is **instantly purged when the browser is closed**. Captured session cookies are **never written unencrypted to disk**. Incognito browsing runs a separate instance with separate storage (`"incognito": "split"`), so captures never cross from a private window into the normal one.
* **Where it is sent:** **Nowhere.** The extension has no telemetry and no trackers. The popup asks `github.com` about once a day which release of the app is the newest; that request carries nothing about you or your streams. Captured stream details leave the extension only when you explicitly click **"📋 Copy as cURL"** or **"Copy as list"** to place them on your local system clipboard, or **"Download"** or **"Download selected"** to hand them to N_m3u8DL-RE GUI on this computer through native messaging.
* **When a manifest is requested:** Opening the popup requests the manifests that the current tab has already requested, to show their qualities and length. An address that the page only names in its data, and never requested, waits for a click on "Read qualities". The request runs inside that page, goes to the same address the page used, and is not repeated for an hour (30 seconds when it failed). If the page cannot read the answer, the extension asks once more itself. For an HLS video, one of its playlists is read too, because only that says how long the video is. Streams of other tabs are requested **only when you click "Read qualities"**, and nothing is requested while the popup is closed. The length of a plain video file comes from the page's own player, without a request.

---

## 🧪 Testing

From inside `extension/`:

```bash
npm test
```

Or from the repository root:

```bash
node --test "extension/test/*.test.js"
```

> [!NOTE]
> On Windows, use the quoted glob `"extension/test/*.test.js"` (or `cd extension && node --test`) rather than a bare directory argument so Node resolves test files accurately.

---

## 📜 Changelog

See [CHANGELOG.md](CHANGELOG.md) for full release history and version notes.

