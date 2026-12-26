# Changelog

All notable changes to the **N-RE Stream Bridge** browser extension will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [Unreleased]

## [1.4.7] - 2026-12-26

### Added

- **A card says what you get.** It leads with the page title, then the number of qualities and the length of the video (`4 qualities · 1:03:12`). The qualities are buttons on the card, and the main button names its pick and rough size: `Download 1080p · about 2.2 GB`. The size of the manifest itself, a few hundred bytes, is no longer shown.
- **One card per video.** Players load the list of qualities and then the playlist of one quality, and both used to get a card. When a manifest names the address of the other stream, that stream is now under **Links in this video**. Streams that only look alike stay apart. The count on the icon follows.
- **Several videos on one page can be told apart**, although they share a title: by length, and by the part of the address that differs (`ep1/playlist.m3u8`, `ep2/playlist.m3u8`).
- **Download selected** in the multi-select bar sends every selected stream to the desktop app, one after another (#8, proposed by @biao-1010). Each stream keeps its own Cookie, Referer, Origin and User-Agent. Streams with the same page title get unique save names (`Movie`, `Movie (2)`). The button shows only when the app is found. If the app stops answering, sending stops and the streams not yet sent stay selected.
- **Small files are folded away.** Hover previews of about 100 KB each got a card as large as the video. When the tab has a real video, files under 500 KB wait under **Small files** at the end of the list, and the counts leave them out. The filter still finds them.
- **Finish update** at the bottom: when the app has updated the Unpacked Extension Directory, one click runs the new version. When the browser still uses another folder, the notice says which one to load.

### Changed

- **Qualities are read when the popup opens**, for the current tab only, three manifests at a time. The cards show first and fill in as the answers come. An answer is kept for an hour, so opening the popup again sends no request. For streams of other tabs, click *Read qualities*.
- **All Recent shows the page title** on each card, and the filter also finds it, so two `master.m3u8` files of one site can be told apart.
- **Easier to use and read**: buttons use the same typeface as the rest of the popup, small controls are at least 24 px high, scroll bars are thin, and messages say "app" and count correctly ("1 stream").
- **Without the app, the card still names the size**, next to the length, because there is no Download button to carry it.
- **More room for the list**: **Delete temp files after download** moved from the footer to the new **Options** button in the header, with the version. The bottom line shows only while an update waits. The address under the title is one quiet line. When a manifest cannot be read, *Retry* stays at the end of its row.
- **The header tells whether the app is open.** *App linked* means its window is open. *App ready* means it is closed and **Download** opens it, and the message after the click says so. App 2.1.8 does not tell, so it always shows *App linked*.
- **"Might not be a video"** replaces the `guess` label. A manifest that was read loses it, because it is a manifest.
- **Screen readers and high contrast**: the buttons of a card can be reached, messages are announced, and the selected tab and the switch can be seen in high contrast.

### Fixed

- **A video keeps the title of its own page.** When you opened the next video of a site in the same tab, the one before took over the new title, and its file got the wrong name. All streams of a page now have one title, the one of the tab; before, a file seen in the player took `og:title` or the title of the player frame.
- **A page that never finishes loading no longer keeps a card on "Reading qualities…".** The popup waited for the page before it asked. It now asks at once, and gives up after 9 seconds.
- **Thumbnails and subtitles are not qualities.** A DASH or Smooth Streaming video with preview pictures or subtitles in MP4 offered them next to 1080p.
- **A playlist of one quality no longer claims "every quality".** Every HLS, DASH and Smooth Streaming card said that, even when there was nothing to choose. A page that is not a manifest, such as a sign-in page, now says "Quality unknown".
- **A video file keeps its size, cookies and headers** when the page's player was seen before its request. The later report was dropped, so the card had no size and the app got no cookie.
- **The update notice is about the app you run.** It compared GitHub with the release this extension came with, so it stayed up to a day after an update, and an add-on that Firefox had updated hid that the app was old. The app now tells its version; an app that does not is 2.1.8 or older.
- **A picked quality downloads that quality.** The popup sent only the height, and the engine read it as a search text, so 144p could download 1440p, and the smaller of two 1080p qualities could not be picked. The pick now names the exact size and bandwidth. Qualities that the engine cannot tell apart show once.
- **A stream that a page loads through its service worker** shows in *Current Tab* and on the badge. Before, it was only under *All Recent*. With several tabs of the site open, it goes to the page that asked, or else to the tab in use. In Firefox, a stream of a private window never goes to a normal tab.
- **Qualities can be read from hosts that allow every site** (`Access-Control-Allow-Origin: *`). The popup always asked with cookies, the browser dropped the answer, and the card said that the server refused the request even from the page. The request from the page now sends cookies only when the page did, and the card says that only when the page itself was refused.
- **The Cloudflare fingerprint fits your browser.** Chrome, Edge, Brave and Opera now ask for the newest Chrome fingerprint, not one of 2022 to 2024, and Firefox asks for a Firefox one. App 2.1.8 does not know `firefox` and uses `chrome`, as before.
- **Undo after Clear** puts the streams back, with their headers. Before, it only let them be detected again. Undo stays for 8 seconds.
- **The list keeps still while you use it.** A new stream no longer moves the card you look at, takes the keyboard focus, or turns a Download that is still sending back into a button that would send it twice.
- **Smooth Streaming and Unified Streaming pages list the stream, not its fragments.** Every fragment inside an `.ism` folder became an MSS card, up to 25 of them, and pushed the real manifest off the list.
- **Leaving a site empties its list.** When the browser had put the extension to sleep, or a segment was still on its way, the streams of the old site stayed in *Current Tab*.
- **Clear stays clear while the video plays on.** The segments of the cleared stream came back as videos. They now stay out until the page loads again.
- **An ad that streams no longer hides the video file of the page.** A file that a video element loads itself stays in the list next to a manifest. When the list is full, files leave it before manifests do.
- **A player page is no longer listed as a stream** because its own address contains the address of a manifest.
- **A sound-only quality** says "audio only" instead of "video".
- **The DRM warning** in Qualities also shows when you open the popup again.
- **The setup steps** can be scrolled when the "App not found" message leaves too little room. On a browser page such as `chrome://extensions` the popup says that nothing can be captured there.
- **The warning about streams from another site** no longer says that downloads will fail. Only *Copy as list* keeps one site's headers; *Download selected* sends each stream with its own.
- **Download selected keeps going after the popup closes.** The popup builds every payload, then the background worker sends them. The worker takes a batch only from an extension page, never from a web page.
- **Select all streams** selects every stream in the list. Before, the box showed only after you picked a stream, and then a click cleared the selection, so it could never select them all.
- **Streams of other tabs get the page title as save name** in *All Recent*, as long as the tab still shows that page. Before, the app named them by date and time.
- **Copy as list** copies only the selected streams that the search filter shows, in the order the list shows them, matching the selected count and Download selected.
- **Referer and User-Agent are kept** when a cookie is merged into a stream found in the page (DOM or deep detect). Before, the merged cookie made the cURL drop them.
- **A title of only dots or spaces** (`...`) no longer becomes a save name. Windows drops trailing dots and spaces, so such a name pointed at the Temp Dir itself. Trailing dots and spaces are trimmed from every save name.

### Security

- **Limit which cookies go to stream hosts.** From the page's own cookie jar, only `cf_clearance` is added to a stream's request. Cookies for the stream's own domain are unchanged.

## [1.4.6] - 2026-10-16

### Fixed

- **Waiting-state scan line** stayed still or vanished when the OS asks for reduced motion, because the global reduced-motion rule jumped it to its last frame, off the track. It now sweeps back and forth in every motion setting.
- **Copied button** no longer shows an accent ring around its green fill.
- **Desktop-app notice** came back right after *Dismiss*: the missing-app toast repeated on every Download click and spelled out the steps again. Dismiss now snoozes the notice for 7 days (it returns sooner if the app was found in between and then lost), a failed storage write no longer re-shows it in the same popup, and the toast appears once per popup open.

### Changed

- **Popup matches the redesign more closely**: the desktop-app notice sits under the header with *Check again* as the accent action and *Get the app* / *Dismiss* as text buttons; toasts float above the footer instead of resizing it; filled buttons carry the accent border; *URL only* is a text button; the header keeps the extension icon and name and drops the stream-count badge (the tabs already show counts); the *App linked* dot breathes.
- **Popup Redesign (flat rows, shared app palette)**: the popup now uses the desktop app's dark palette. Stream cards become flat rows divided by hairlines, the scope tabs are a segmented control with live counts (*Current Tab 3*, *All Recent 14*), and the *Delete temp files after download* option is a switch in the footer with a note that it applies to both Download and Copy as cURL. Every stream carries the same two button rows, so no single stream looks like "the one to download"; the best-match ranking only shows as a quiet border. The waiting state is rewritten ("Listening on this tab", three steps, and a card for streams captured on other tabs).
- **Step numbers in the waiting state** use the muted text colour to meet AA contrast.

### Added

- **App Link Status in the Header**: a pill shows *Checking app*, *App linked* or *App not found*. The native-host probe now starts when the popup opens, so the pill settles even when no stream is detected.
- **Subtitle Track Choice in Qualities Panel**: HLS `#EXT-X-MEDIA:TYPE=SUBTITLES` and DASH text `AdaptationSet`s appear as a *Subtitles* radio group (default *No subtitles*), sent as `# nre-select-subtitle: lang="xx":for=best`. DASH text sets are no longer mistaken for video renditions. One subtitle track per download; `CLOSED-CAPTIONS` are not listed.

- **Audio Track Choice in Qualities Panel**: when a manifest lists two or more distinct audio renditions (HLS `#EXT-X-MEDIA:TYPE=AUDIO`, DASH audio `AdaptationSet` with `lang`), `▸ Qualities` shows an *Audio* radio group. The pick is sent as `# nre-select-audio: lang="xx":for=best` (or `name="…"` when there is no language); the GUI already reads that directive. `parseHlsMaster` now also returns the audio entries (`kind: 'audio'`, after the video variants). Subtitles are not covered yet.

- **DRM Warning in Qualities Panel**: `▸ Qualities` now shows "DRM protected — needs a decryption key (--key)" when the manifest declares Widevine, PlayReady or FairPlay (HLS `#EXT-X-KEY`/`#EXT-X-SESSION-KEY` key formats, DASH `ContentProtection`, MSS `ProtectionHeader`). Plain AES-128 and SAMPLE-AES with an ordinary key URI are not flagged. Limit: a master playlist rarely carries key tags, so HLS DRM that lives only in a media playlist is not detected yet.

- **Delete Temp Files Toggle**: the popup has a *Delete temp files after download* checkbox (default on, stored in `chrome.storage.local` as `del_after_done`). `toCurl` emits `# nre-del-after-done: 1|0` for it, so Download and Copy as cURL carry the same choice. Nothing is emitted when the option is not a boolean.

- **Firefox Extension Support (`dist-firefox/`)**:
  - `build:firefox` script derives a Manifest V3 distribution for Firefox with Gecko ID `nre-stream-bridge@naravid19`, `strict_min_version: "128.0"`, and module event page background scripts.
  - Firefox-tolerant `webRequest` handling with automatic fallback when `extraHeaders` is rejected, and referer recovery from `details.originUrl`.
  - Added unit test suite covering Firefox manifest generation (`test/firefox-manifest.test.js`) and cross-project C# constant parity.

## [1.4.5] - 2026-09-30

### Added

- **Dynamic Action Hierarchy & Primary CTA Promotion (`popup/`)**:
  - Stream cards now feature a distinct two-row action structure based on GUI Native Host connectivity.
  - When the GUI Native Host is online: Row 1 displays a full-width `⬇ Download` button (`.btn-primary`); Row 2 (Secondary Toolbar) hosts `📋 Copy as cURL`, `URL only`, and `▸ Qualities`.
  - When the GUI Native Host is offline: `⬇ Download` hides via `[hidden]`, and `📋 Copy as cURL` dynamically promotes to the full-width Primary CTA in Row 1 (`.btn-primary`), with Row 2 displaying `URL only` and `▸ Qualities`.
- **Manifest Loading Skeleton Shimmer Loader**:
  - Replaced the hollow text status box with a 3-row animated shimmer skeleton loader (`.skeleton-line`, `@keyframes shimmer`) matching actual quality option dimensions when probing manifests.
  - Full accessibility compliance respecting `@media (prefers-reduced-motion: reduce)`.
- **Monospace Filename & Query Parameter Separation**:
  - Card headers now split URLs into logical stream filenames (bold monospace text) and query string tokens (`.url-query`, muted secondary tone), preventing authentication/session tokens from obscuring clean media titles.
- **Automated Test Suite Expansion (361 Passing Tests)**:
  - Added dedicated unit tests covering CTA promotion (`test/popup-cta.test.js`), CSS specificity and display invariants (`test/popup-css.test.js`), design system tokens (`test/design-system.test.js`), manifest probing retry behavior (`test/probe.test.js`), and version synchronization (`test/version.test.js`).

### Changed

- **Stream Card Visual Alignment**: Replaced the asymmetrical 3.5px left border slab on active/primary stream cards with a uniform 1px `--accent-dim` border and subtle surface tint, maintaining WCAG AA contrast compliance.
- **Suite Release Update Check**: `checkSuiteUpdate()` queries GitHub releases against the generated `suite-version` with a 24-hour cache TTL and non-throwing network resilience when offline.
- **Tab-Scoped Stream Dismissals**: Clearing or dismissing streams (`clearTab`, `dismissStreams`) scopes state cleanly to the active tab ID with bounded LRU eviction, preventing tab cross-contamination.

### Fixed

- **CSS Specificity `[hidden]` Display Override Bug**: `.btn` (`display: inline-flex;`) and `.bulk-bar` (`display: flex;`) previously overrode the browser User-Agent `hidden` attribute due to missing specificity rules in `popup.css`. This squashed all four buttons into a single 400px row when offline with awkward multi-line wraps ("Copy \n as \n cURL") and kept an empty bulk selection bar permanently visible. Fixed with explicit `[hidden] { display: none !important; }` and button `white-space: nowrap`.
- **Manifest Probing Retry Re-fetch**: Clicking `Retry` on failed manifest quality probes now forces an active network re-probe instead of replaying the cached error response.

---

## [1.4.4] - 2026-08-27

### Fixed

- **Deep In-Page Interception Hardening (`deep-detect.js`)**:
  - **Main-Thread CPU Stall Guard**: Enforced a strict node walk budget (`MAX_NODES = 5000`) and max string length limit (`MAX_STRING = 2048`) on `JSON.parse` inspection, eliminating UI thread lag when web applications load wide data payloads.
  - **Bounded Seen-URLs Cache**: Replaced unbounded sets with a 512-item LRU eviction cache matching `content.js` policy.
  - **Single Listener Attachment per XHR**: Attached `load` event listeners once per `XMLHttpRequest` instance on `open()`, preventing duplicate event cascades on reused XHR instances.
  - **Isolated Relay Channel**: Cleaned up invalid `chrome.runtime.sendMessage` calls from the MAIN world context, funneling all in-page detections through `window.postMessage`.

### Removed

- **Dead Inline Manifest Blob URLs**: Dropped un-revoked `#EXTM3U` blob URL generation in `deep-detect.js` which generated un-revoked `Blob` objects that were unusable by CLI engines and produced memory leaks.
- **Arbitrary 16-Number Array Sniffing**: Removed the loose 16-number array heuristic from JSON object walks to prevent false positive key detection warnings.

---

## [1.4.3] - 2026-08-27

### Added

- **Deep In-Page Interception (MAIN World Execution Context)**: Injected `deep-detect.js` into the page execution environment (`world: "MAIN"`) at `document_start` to intercept `JSON.parse` returns and uncover hidden manifest URLs (`.m3u8`, `.mpd`, `.ism`) inside API payloads that never make direct browser network requests.
- **Ad & Tracker CDN Blocklist**: Substring filtering in `lib/ad-blocklist.js` silently drops video ad prerolls, tracking beacons, and analytics traffic (DoubleClick, Google Ad Services, imasdk, Criteo, Taboola, Outbrain) before classification.
- **Page Title Extraction & Windows Filename Sanitization**: Scrapes page titles from `og:title`, `twitter:title`, and `document.title`, sanitizing illegal Windows filename characters (`\/:*?"<>|`) to provide clean filename hints (`# nre-save-name:`) for the GUI.

---

## [1.4.2] - 2026-08-27

### Added

- **Content-Disposition Filename Parsing**: Added header classification fallback to parse `Content-Disposition: attachment; filename="..."` when a media stream URL has an opaque or query-only extension.

### Changed

- **Debounced Background Storage Writes**: Bounded and debounced sequential stream detections to reduce disk and session storage write churn.

### Fixed

- **Manifest Probing OOM Protection**: Replaced unconstrained `response.text()` calls in `lib/probe.js` with a chunked streaming reader enforcing a strict 2MB ceiling, aborting immediately on oversized manifests.

---

## [1.4.1] - 2026-08-24

### Added

- **1-Click Download via Native Messaging (`com.nm3u8dlre.gui`)**: Added `⬇ Download` button in stream cards to transmit capture payloads directly to N_m3u8DL-RE GUI over Chrome Native Messaging without touching the clipboard.
- **Pinned Extension ID**: Added fixed public `key` in `manifest.json` ensuring deterministic extension identity across environments.
- **Cookie Store Merging (`lib/cookies.js`)**: Merges captured request headers with full session cookies from `chrome.cookies.getAll()` on copy/download to preserve Cloudflare clearance tokens.
- **Wire Format v3 (`lib/curl.js`)**: Emits extended capture directives (`# nre-page-url:`, `# nre-impersonate:`, `# nre-cf:`, `# nre-select-video:`).
