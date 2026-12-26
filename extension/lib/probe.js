/**
 * The one place that fetches a manifest. Only the popup calls it: for the tab
 * the user opened it on, and for a stream of another tab when the user asks.
 * Nothing here runs in the background, because probing every detected stream
 * would mean an unprompted request to every CDN the user's browser touched.
 */

import { parseHlsMaster, parseDashManifest, parseTiming } from './manifest.js';
import { parseMssManifest } from './mss.js';
import { getCachedVariants, setCachedVariants } from './storage.js';
import { selectParser, describeProbeFailure, detectDrm } from './probe-policy.js';

const TIMEOUT_MS = 8000;
const MAX_BYTES = 2 * 1024 * 1024; // 2 MB limit

/**
 * Fetches the manifest from inside the capturing page.
 *
 * fetch() from an extension context cannot set Referer, Origin, Cookie or
 * User-Agent — they are forbidden header names and the browser drops them
 * silently. Rather than try to forge them, the request runs where they are
 * already true: the page that fetched the same manifest moments ago. It
 * inherits that page's origin, referrer policy and first-party cookies.
 */
async function fetchFromPage(tabId, url, timeoutMs, withCookies) {
  try {
    if (typeof chrome === 'undefined' || !chrome?.scripting?.executeScript) {
      return { ok: false, status: 0, error: 'Scripting API unavailable' };
    }

    // ponytail: MAIN world is required, not preferred — since Chrome 85 an
    // ISOLATED-world fetch uses the extension's own origin and would not
    // inherit the page's referrer or first-party cookies, which is the entire
    // reason for injecting. The cost is that this runs as page script, so a
    // page that overrides window.fetch could feed a fabricated manifest or
    // detect the probe. Accepted; do not "fix" this to ISOLATED.
    const injected = chrome.scripting.executeScript({
      target: { tabId },
      world: 'MAIN',
      injectImmediately: true, // the default waits until the page has loaded, and some never do
      args: [url, timeoutMs, MAX_BYTES, withCookies ? 'include' : 'same-origin'],
      func: async (target, limit, maxBytes, credentials) => {
        const controller = new AbortController();
        const timer = setTimeout(() => controller.abort(), limit);
        try {
          let response;
          try {
            response = await fetch(target, { credentials, signal: controller.signal });
          } catch (err) {
            if (controller.signal.aborted || credentials !== 'include') throw err;
            // A host that allows every origin (*) may not get cookies: the browser drops its answer.
            response = await fetch(target, { signal: controller.signal });
          }
          if (!response.ok) return { ok: false, status: response.status };

          const declared = Number.parseInt(response.headers.get('content-length') || '', 10);
          if (Number.isFinite(declared) && declared > maxBytes) {
            return { ok: false, status: response.status, error: 'TooLarge' };
          }

          if (!response.body || typeof response.body.getReader !== 'function') {
            const text = await response.text();
            if (text.length > maxBytes) return { ok: false, status: response.status, error: 'TooLarge' };
            return { ok: true, status: response.status, text, url: response.url };
          }

          const reader = response.body.getReader();
          const chunks = [];
          let totalBytes = 0;
          while (true) {
            const { done, value } = await reader.read();
            if (done) break;
            totalBytes += (value.byteLength || value.length || 0);
            if (totalBytes > maxBytes) {
              try { await reader.cancel(); } catch {}
              return { ok: false, status: response.status, error: 'TooLarge' };
            }
            chunks.push(value);
          }
          const decoder = new TextDecoder('utf-8');
          let text = '';
          for (const chunk of chunks) {
            text += decoder.decode(chunk, { stream: true });
          }
          text += decoder.decode();
          return { ok: true, status: response.status, text, url: response.url };
        } catch (err) {
          const msg = String(err && (err.name || err.message));
          return { ok: false, status: 0, error: msg.includes('TooLarge') ? 'TooLarge' : msg };
        } finally {
          clearTimeout(timer);
        }
      }
    });

    // The limit inside does not help when the page never runs the script or replaced its fetch.
    let timer;
    const tooLong = new Promise((resolve) => { timer = setTimeout(resolve, timeoutMs + 1000, [{ result: { ok: false, status: 0, error: 'Timeout' } }]); });
    const [injection] = await Promise.race([injected, tooLong]).finally(() => clearTimeout(timer));
    return injection?.result ?? { ok: false, status: 0, error: 'Injection failed' };
  } catch (err) {
    return { ok: false, status: 0, error: err.message || 'Script injection error' };
  }
}

/**
 * Direct fetch fallback when the tab is gone or unavailable.
 */
async function fetchDirect(url, timeoutMs) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const response = await fetch(url, {
      credentials: 'include',
      signal: controller.signal
    });
    if (!response.ok) return { ok: false, status: response.status };

    const declared = Number.parseInt(response.headers.get('content-length') || '', 10);
    if (Number.isFinite(declared) && declared > MAX_BYTES) {
      return { ok: false, status: response.status, error: 'TooLarge' };
    }

    if (!response.body || typeof response.body.getReader !== 'function') {
      const text = await response.text();
      if (text.length > MAX_BYTES) return { ok: false, status: response.status, error: 'TooLarge' };
      return { ok: true, status: response.status, text, url: response.url };
    }

    const reader = response.body.getReader();
    const chunks = [];
    let totalBytes = 0;
    while (true) {
      const { done, value } = await reader.read();
      if (done) break;
      totalBytes += (value.byteLength || value.length || 0);
      if (totalBytes > MAX_BYTES) {
        try { await reader.cancel(); } catch {}
        return { ok: false, status: response.status, error: 'TooLarge' };
      }
      chunks.push(value);
    }
    const decoder = new TextDecoder('utf-8');
    let text = '';
    for (const chunk of chunks) {
      text += decoder.decode(chunk, { stream: true });
    }
    text += decoder.decode();
    return { ok: true, status: response.status, text, url: response.url };
  } catch (err) {
    if (err && err.name === 'AbortError') return { ok: false, status: 0, error: 'Timeout' };
    return { ok: false, status: 0, error: String(err && err.message) };
  } finally {
    clearTimeout(timer);
  }
}

/**
 * Fetches and parses variants for a given manifest stream.
 * Probes from the page context (inheriting auth/cookies) with direct fallback,
 * caching results in session storage (P9). { fresh: true } skips the cache read,
 * so a Retry is not answered by the failure it is retrying.
 * Returns { variants: Variant[], error: string|null, drm, duration, live }.
 */
export async function probeVariants(stream, tabId = null, options = {}) {
  const fetchPage = options.fetchFromPage ?? fetchFromPage;
  const fetchDirect_ = options.fetchDirect ?? fetchDirect;
  const remember = async (result) => {
    await setCachedVariants(stream.url, result).catch((err) => console.debug('[N-RE Stream Bridge] Probe not cached:', err));
    return result;
  };

  if (!stream || !stream.url) {
    return { variants: [], error: 'Invalid stream' };
  }

  // Check session cache first (P9)
  if (!options.fresh) {
    try {
      const cached = await getCachedVariants(stream.url);
      if (cached) {
        return cached;
      }
    } catch {
      // ignore cache lookup error in unit tests / standalone contexts
    }
  }

  let fetchResult = null;
  const targetTabId = tabId || stream.tabId || null;

  if (targetTabId && (options.fetchFromPage || (typeof chrome !== 'undefined' && chrome?.scripting?.executeScript))) {
    // Cookies go along when the page sent them too. Most hosts take none, and would need a second request.
    fetchResult = await fetchPage(targetTabId, stream.url, TIMEOUT_MS, Boolean(stream.cookie));
  }

  // Fall back if tab was closed, inaccessible, or no tabId
  if (!fetchResult || !fetchResult.ok) {
    const directResult = await fetchDirect_(stream.url, TIMEOUT_MS);
    if (directResult.ok) {
      fetchResult = directResult;
    } else {
      const errorMsg = describeProbeFailure({
        hadTab: Boolean(targetTabId),
        pageResult: fetchResult,
        directResult
      });

      return remember({ variants: [], error: errorMsg });
    }
  }

  const text = fetchResult.text;
  if (!text || typeof text !== 'string') {
    return remember({ variants: [], error: 'Empty manifest response' });
  }

  // Size guard: accurate byte length (P8) backstop
  const byteLength = typeof TextEncoder !== 'undefined' ? new TextEncoder().encode(text).byteLength : text.length;
  if (byteLength > MAX_BYTES) {
    return remember({ variants: [], error: 'Manifest exceeds maximum size limit (2 MB)' });
  }

  // By content alone: a login page behind a .m3u8 address is not a video with one quality.
  const parse = { hls: parseHlsMaster, dash: parseDashManifest, mss: parseMssManifest }[selectParser(null, text)];
  if (!parse) {
    return remember({ variants: [], error: 'The server did not send a manifest' });
  }

  // After a redirect, the addresses inside are relative to where it ended.
  const variants = parse(text, fetchResult.url || stream.url);
  return remember({ variants, error: null, drm: detectDrm(text), ...parseTiming(text) });
}

/**
 * What the page's own players know about the files they show: Map of address -> { height, duration }.
 * It reads the players and sends no request. A frame that refuses scripts is left out.
 */
export async function readPagePlayers(tabId) {
  const frames = await chrome.scripting.executeScript({
    target: { tabId, allFrames: true },
    func: () => [...document.querySelectorAll('video, audio')]
      .filter((el) => el.currentSrc && Number.isFinite(el.duration))
      .map((el) => [el.currentSrc.split('#')[0], { height: el.videoHeight || null, duration: el.duration }])
  }).catch((err) => {
    console.debug('[N-RE Stream Bridge] Players of the page not read:', err);
    return [];
  });
  return new Map(frames.flatMap((frame) => frame.result ?? []));
}
