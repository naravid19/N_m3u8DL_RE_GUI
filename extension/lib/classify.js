import { isAdCdnUrl } from './ad-blocklist.js';


/** Expansions shown on hover. The badge is the loudest element on a card and
 *  currently the least explained. */
export const KIND_TITLES = {
  HLS: 'HTTP Live Streaming — Apple’s adaptive format (.m3u8)',
  DASH: 'MPEG-DASH — the adaptive format most non-Apple players use (.mpd)',
  MSS: 'Smooth Streaming — Microsoft’s adaptive format',
  Media: 'A single video file, already at one fixed quality',
  Audio: 'An audio track with no video',
  Abyss: 'An Abyss / Hydrax player page rather than a stream file'
};

/** Media segments. Matched on the pathname's extension only — a substring
 *  search hits hostnames and query tokens and silently drops real streams. */
const SEGMENT_EXTENSIONS = new Set([
  '.ts', '.m4s', '.aac', '.mp3', '.vtt', '.cmfv', '.cmfa', '.cmft', '.init', '.key'
]);

const MANIFEST_EXTENSIONS = new Map([
  ['.m3u8', 'HLS'],
  ['.m3u', 'HLS'],
  ['.mpd', 'DASH'],
  ['.ism', 'MSS'],
  ['.isml', 'MSS']
]);

const MEDIA_EXTENSIONS = new Set([
  '.mp4', '.m4v', '.webm', '.mkv', '.mov', '.flv', '.ogv', '.3gp',
  // ASF family, MPEG program streams and AVI derivatives: still served by
  // older and regional CDNs, and previously dropped without a trace.
  '.avi', '.divx', '.f4v', '.asf', '.wmv', '.mpeg', '.mpg'
]);

const AUDIO_EXTENSIONS = new Set(['.m4a', '.opus', '.flac', '.wav', '.oga', '.weba', '.wma']);
const CONDITIONAL_AUDIO_EXTENSIONS = new Set(['.aac', '.mp3']);

/** Format hints a CDN may put in the query when the path carries no extension. */
const QUERY_HINTS = new Map([
  ['m3u8', 'HLS'],
  ['hls', 'HLS'],
  ['mpd', 'DASH'],
  ['dash', 'DASH'],
  ['ism', 'MSS'],
  ['mss', 'MSS']
]);

const high = (kind) => ({ kind, confidence: 'high' });
const low = (kind) => ({ kind, confidence: 'low' });

function classifyByMime(mime) {
  if (mime.includes('mpegurl')) return 'HLS';
  if (mime.includes('dash+xml') || mime.includes('dash.mpd') || mime.includes('vnd.mpeg.dash')) return 'DASH';
  if (mime.includes('sstr+xml') || mime.includes('ms-sstr')) return 'MSS';
  return null;
}

/** Parameter names that plausibly carry a format or a filename. Reading every
 *  parameter means ?theme=dash classifies as DASH. */
const FORMAT_PARAM_NAMES = new Set([
  'type', 'format', 'fmt', 'file', 'filename', 'url', 'src', 'stream', 'manifest', 'playlist',
  'source', 'video', 'vid', 'v', 'link', 'target', 'm3u8', 'mpd', 'hls', 'dash', 'stream_url',
  'video_url', 'file_url', 'play', 'media', 'uri', 'path', 'feed', 'input'
]);

/**
 * Last resort for CDNs that pass the real filename or a format flag through the
 * query string. Deliberately restricted to manifest kinds: promoting a media
 * extension found in a query is the F4 bug, where a tracking pixel carrying an
 * encoded .mp4 was reported as a downloadable video.
 */
function classifyByQuery(searchParams) {
  if (!searchParams) return null;
  for (const [key, value] of searchParams.entries()) {
    if (!FORMAT_PARAM_NAMES.has(key.toLowerCase())) continue;

    const lower = value.toLowerCase();

    for (const [ext, kind] of MANIFEST_EXTENSIONS) {
      if (lower.includes(ext)) return kind;
    }

    const hint = QUERY_HINTS.get(lower);
    if (hint) return hint;
  }
  return null;
}

/**
 * Splits a URL into the parts classification cares about.
 * Returns null for anything that is not an absolute http(s) URL.
 */
export function parseUrlParts(url) {
  if (!url || typeof url !== 'string') return null;

  let parsed;
  try {
    parsed = new URL(url);
  } catch {
    return null;
  }

  if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') return null;

  const path = parsed.pathname.toLowerCase();
  const lastDot = path.lastIndexOf('.');
  const lastSlash = path.lastIndexOf('/');

  return {
    href: parsed.href,
    path,
    // A dot before the final slash belongs to a directory, not the file.
    ext: lastDot > lastSlash ? path.slice(lastDot) : '',
    host: parsed.hostname.toLowerCase(),
    search: parsed.searchParams
  };
}

const GUESSABLE_TYPES = new Set(['xmlhttprequest', 'media', 'other']);

/** Statuses that mean the server actually served the thing. 0 is the
 *  content-script path, where no HTTP exchange was observed. */
const USABLE_STATUSES = new Set([0, 200, 204, 206, 301, 302, 303, 304, 307, 308]);

export function extractDispositionFilename(headerValue) {
  if (!headerValue || typeof headerValue !== 'string') return null;
  const matchUtf8 = headerValue.match(/filename\*\s*=\s*(?:UTF-8''|utf-8'')([^;]+)/i);
  if (matchUtf8 && matchUtf8[1]) {
    try {
      return decodeURIComponent(matchUtf8[1].trim().replace(/^["']|["']$/g, ''));
    } catch {}
  }
  const matchStandard = headerValue.match(/filename\s*=\s*(?:"([^"]+)"|'([^']+)'|([^;\s]+))/i);
  if (matchStandard) {
    return matchStandard[1] || matchStandard[2] || matchStandard[3] || null;
  }
  return null;
}

export function classify(url, mimeType, status, type, dispositionFilename = null) {
  const parts = parseUrlParts(url);
  if (!parts) return null;

  if (isAdCdnUrl(url)) return null;

  const lowerUrl = url.toLowerCase();

  // Synthetic player routing URLs. Only ever reachable from the content-script
  // path — webRequest strips fragments before the listener sees them.
  if (lowerUrl.includes('#mp4/') || lowerUrl.includes('#hls/') || lowerUrl.includes('maxchunksize=')) {
    return null;
  }

  // --- Abyss / Hydrax player pages. Unchanged from v1.0.1 by design. ---
  if (
    lowerUrl.includes('abysscdn.com/?v=') ||
    lowerUrl.includes('playhydrax.com/?v=') ||
    lowerUrl.includes('zplayer.io/?v=') ||
    lowerUrl.includes('abyss.to/?v=') ||
    lowerUrl.includes('short.ink/')
  ) {
    return high('Abyss');
  }
  // --- end unchanged block ---

  if (!USABLE_STATUSES.has(status)) return null;

  const mime = (mimeType || '').toLowerCase();

  // Manifests win outright: a playlist served from a directory called
  // "assets.ts" is still a playlist.
  const byExtension = MANIFEST_EXTENSIONS.get(parts.ext);
  if (byExtension) return high(byExtension);

  // Path-level manifest check (e.g. /hls/master.m3u8/index or /video.mpd/manifest)
  if (/\.m3u8(\/|$)/i.test(parts.path)) return high('HLS');
  if (/\.m3u(\/|$)/i.test(parts.path)) return high('HLS');
  if (/\.mpd(\/|$)/i.test(parts.path)) return high('DASH');

  const byMime = classifyByMime(mime);
  if (byMime) return high(byMime);

  // An .ism folder also holds the fragments of the stream, for HLS and DASH too. Only its
  // manifest is a stream: a list full of fragments pushes the manifest out.
  if (/\.isml?\//.test(parts.path) && !MEDIA_EXTENSIONS.has(parts.ext)) {
    return /\/manifest(\([^/]*\))?$/.test(parts.path) ? high('MSS') : null;
  }

  const NON_MANIFEST_MIMES = ['application/json', 'text/html', 'text/plain'];

  // MSS commonly has no extension at all — the path just ends in /Manifest.
  if (/\/manifest$/.test(parts.path) && !NON_MANIFEST_MIMES.some((m) => mime.startsWith(m))) {
    return high('MSS');
  }

  // Audio files by extension or explicit audio content-type
  if (AUDIO_EXTENSIONS.has(parts.ext)) return high('Audio');
  if (CONDITIONAL_AUDIO_EXTENSIONS.has(parts.ext) && mime.startsWith('audio/')) {
    return high('Audio');
  }

  // Segments are excluded only after manifests and standalone audio have had every chance.
  if (SEGMENT_EXTENSIONS.has(parts.ext)) return null;

  if (MEDIA_EXTENSIONS.has(parts.ext)) return high('Media');
  if (mime.startsWith('video/')) return high('Media');
  if (mime.startsWith('audio/')) return high('Audio');

  // Content-Disposition fallback when the URL pathname has no recognisable extension
  if (dispositionFilename && typeof dispositionFilename === 'string') {
    const rawOrParsed = extractDispositionFilename(dispositionFilename) || dispositionFilename;
    const dLower = rawOrParsed.toLowerCase();
    const dDot = dLower.lastIndexOf('.');
    const dExt = dDot >= 0 ? dLower.slice(dDot) : '';
    if (dExt) {
      const dManifest = MANIFEST_EXTENSIONS.get(dExt);
      if (dManifest) return high(dManifest);
      if (AUDIO_EXTENSIONS.has(dExt)) return high('Audio');
      if (MEDIA_EXTENSIONS.has(dExt)) return high('Media');
    }
  }

  // Below here we are guessing. Manifest kinds only, and only for requests that can fetch one:
  // a player page often has the address of its stream in its own.
  const byQuery = GUESSABLE_TYPES.has(type) ? classifyByQuery(parts.search) : null;
  if (byQuery) return low(byQuery);

  if (type === 'media') return low('Media');

  return null;
}
