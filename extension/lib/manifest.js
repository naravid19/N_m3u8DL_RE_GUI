/**
 * Pure manifest parsers for HLS master playlists and DASH MPD manifests.
 * Runs in both browser popup and node --test (pure JS, zero DOMParser dependency).
 */
import { formatBitrate } from './format.js';

/**
 * Parses an HLS attribute list (e.g. BANDWIDTH=5000000,CODECS="avc1,mp4a",AUDIO="aud").
 * Correctly preserves quoted strings containing commas.
 */
export function parseAttributeList(attrStr) {
  const result = {};
  if (!attrStr || typeof attrStr !== 'string') return result;

  let key = '';
  let value = '';
  let inQuotes = false;
  let parsingKey = true;

  for (let i = 0; i < attrStr.length; i++) {
    const char = attrStr[i];

    if (char === '"') {
      inQuotes = !inQuotes;
    } else if (char === '=' && parsingKey && !inQuotes) {
      parsingKey = false;
    } else if (char === ',' && !inQuotes) {
      if (key.trim()) {
        result[key.trim()] = value.trim();
      }
      key = '';
      value = '';
      parsingKey = true;
    } else {
      if (parsingKey) {
        key += char;
      } else {
        value += char;
      }
    }
  }

  if (key.trim()) {
    result[key.trim()] = value.trim();
  }

  return result;
}

/**
 * Describes a variant in a human-friendly string (e.g. "1080p · 5.0 Mbps", "audio · 128 kbps").
 */
export function describeVariant(v) {
  if (!v) return '';

  const bitrate = v.bandwidth ? formatBitrate(v.bandwidth) : '';

  if (v.height) {
    return bitrate ? `${v.height}p · ${bitrate}` : `${v.height}p`;
  }

  const kind = v.kind || 'video';
  if (bitrate) {
    return `${kind} · ${bitrate}`;
  }

  return kind;
}

function resolveUrl(uri, baseUrl) {
  try {
    return new URL(uri, baseUrl).href;
  } catch {
    return uri;
  }
}

/**
 * How long the video of a manifest is, in seconds, and whether it is still being broadcast.
 * An HLS list of qualities says neither; the playlist of one quality does.
 */
export function parseTiming(text) {
  const vod = (duration) => ({ duration: duration > 0 ? duration : null, live: false });
  const live = { duration: null, live: true };

  if (text.includes('#EXTM3U')) {
    if (!text.includes('#EXTINF:')) return vod(null);
    if (!/^#EXT-X-(ENDLIST|PLAYLIST-TYPE:\s*VOD)/m.test(text)) return live;
    return vod([...text.matchAll(/^#EXTINF:\s*([\d.]+)/gm)].reduce((sum, m) => sum + Number(m[1]), 0));
  }

  const mpd = /<MPD\b[^>]*>/i.exec(text)?.[0];
  if (mpd) {
    if (/\btype=["']dynamic["']/i.test(mpd)) return live;
    const [, d, h, m, s] = /mediaPresentationDuration=["']P(?:\d+Y)?(?:\d+M)?(?:(\d+)D)?T?(?:(\d+)H)?(?:(\d+)M)?(?:([\d.]+)S)?["']/i.exec(mpd) ?? [];
    return vod((d || 0) * 86400 + (h || 0) * 3600 + (m || 0) * 60 + Number(s || 0));
  }

  const mss = /<SmoothStreamingMedia\b[^>]*>/i.exec(text)?.[0] ?? '';
  if (/\bIsLive=["']true["']/i.test(mss)) return live;
  return vod(Number(/\bDuration=["'](\d+)["']/i.exec(mss)?.[1]) / Number(/\bTimeScale=["'](\d+)["']/i.exec(mss)?.[1] ?? 1e7));
}

/**
 * Parses an HLS Master Playlist text into a sorted list of Variant objects.
 */
export function parseHlsMaster(text, baseUrl) {
  if (!text || typeof text !== 'string' || !text.includes('#EXTM3U')) {
    return [];
  }

  const lines = text.split(/\r?\n/);
  const variants = [];

  for (let i = 0; i < lines.length; i++) {
    const line = lines[i].trim();
    if (!line.startsWith('#EXT-X-STREAM-INF:')) continue;

    const attrStr = line.slice('#EXT-X-STREAM-INF:'.length);
    const attrs = parseAttributeList(attrStr);

    // Look for the next non-empty, non-comment line for the variant URI
    let uri = null;
    for (let j = i + 1; j < lines.length; j++) {
      const nextLine = lines[j].trim();
      if (!nextLine) continue;
      if (nextLine.startsWith('#EXT-X-STREAM-INF:')) break;
      if (nextLine.startsWith('#')) continue;
      uri = nextLine;
      break;
    }

    if (!uri) continue;

    let width = null;
    let height = null;
    if (attrs.RESOLUTION) {
      const resMatch = /^(\d+)x(\d+)$/i.exec(attrs.RESOLUTION);
      if (resMatch) {
        width = Number.parseInt(resMatch[1], 10);
        height = Number.parseInt(resMatch[2], 10);
      }
    }

    // The engine reads the average when there is one, and videoSelector filters on it.
    const bandwidth = Number.parseInt(attrs['AVERAGE-BANDWIDTH'] || attrs.BANDWIDTH, 10) || null;
    const codecs = attrs.CODECS || null;

    // Apple asks for a sound-only variant for slow connections. It is picked like any other.
    const audioOnly = Boolean(codecs) && codecs.split(',').every((c) => /^\s*(mp4a|ac-3|ec-3|ac-4|opus|flac|alac)/i.test(c));

    const variant = {
      kind: 'video',
      width: Number.isFinite(width) ? width : null,
      height: Number.isFinite(height) ? height : null,
      bandwidth: Number.isFinite(bandwidth) ? bandwidth : null,
      codecs,
      audioOnly,
      url: resolveUrl(uri, baseUrl),
      label: ''
    };
    variant.label = describeVariant(audioOnly ? { ...variant, kind: 'audio only' } : variant);

    variants.push(variant);
  }

  // Sort descending by height, then by bandwidth
  variants.sort((a, b) => (b.height || 0) - (a.height || 0) || (b.bandwidth || 0) - (a.bandwidth || 0));

  // Alternate audio and subtitle renditions (#EXT-X-MEDIA) come after the video variants.
  const MEDIA_KINDS = { AUDIO: 'audio', SUBTITLES: 'subtitle' };
  for (const line of lines) {
    const trimmed = line.trim();
    if (!trimmed.startsWith('#EXT-X-MEDIA:')) continue;
    const attrs = parseAttributeList(trimmed.slice('#EXT-X-MEDIA:'.length));
    const mediaKind = MEDIA_KINDS[attrs.TYPE];
    if (!mediaKind) continue;

    variants.push({
      kind: mediaKind,
      width: null,
      height: null,
      bandwidth: null,
      codecs: null,
      lang: attrs.LANGUAGE || null,
      name: attrs.NAME || null,
      url: attrs.URI ? resolveUrl(attrs.URI, baseUrl) : null,
      label: attrs.NAME || attrs.LANGUAGE || mediaKind
    });
  }

  return variants;
}

/**
 * The --select-audio / --select-subtitle expression for one audio or subtitle
 * rendition, or null when it has neither a language nor a name to match on.
 * Quotes are dropped from the values because the engine's filter syntax has no
 * escape for them.
 */
export function trackSelector(v) {
  if (!v || (v.kind !== 'audio' && v.kind !== 'subtitle')) return null;
  const clean = (value) => String(value).replace(/"/g, '');
  if (v.lang) return `lang="${clean(v.lang)}":for=best`;
  if (v.name) return `name="${clean(v.name)}":for=best`;
  return null;
}

/**
 * The --select-video expression for exactly this rendition. `res` is a regular expression over
 * "WIDTHxHEIGHT" in the engine, so a bare height also matched other sizes ("144*" took
 * 2560x1440), and two renditions of one size differ only in bandwidth, which it takes in Kbps.
 */
export function videoSelector(v) {
  const parts = [];
  if (v.width && v.height) parts.push(`res="${v.width}x${v.height}$"`);
  if (v.bandwidth) parts.push(`bwMin=${Math.floor(v.bandwidth / 1000)}:bwMax=${Math.ceil(v.bandwidth / 1000)}`);
  return parts.join(':') || 'best';
}

/**
 * ponytail: Regex-based MPD parser for standard single-period DASH manifests.
 * Upgrade path: if complex multi-Period dynamic MPDs are needed, replace with lightweight XML parser.
 */
export function parseDashManifest(text, baseUrl) {
  if (!text || typeof text !== 'string' || !/<MPD/i.test(text)) {
    return [];
  }

  const variants = [];
  const adaptationChunks = text.split(/<AdaptationSet/i).slice(1);

  for (const chunk of adaptationChunks) {
    // Determine AdaptationSet kind from mimeType / contentType / lang
    const mimeMatch = /mimeType=["']([^"']+)["']/i.exec(chunk);
    const mime = (mimeMatch ? mimeMatch[1] : '').toLowerCase();
    if (mime.startsWith('image/')) continue; // thumbnails for the seek bar
    const isAudio = mime.includes('audio') || /contentType=["']audio["']/i.test(chunk);
    const isText = /contentType=["']text["']/i.test(chunk) || /^(text\/|application\/(ttml|x-subrip))/.test(mime) ||
      /\bcodecs=["'](stpp|wvtt)/i.test(chunk);
    const kind = isAudio ? 'audio' : isText ? 'subtitle' : 'video';
    const langMatch = /\blang=["']([^"']+)["']/i.exec(chunk.split(/<Representation/i)[0]);

    // The AdaptationSet's height (or maxHeight) names a Representation that has none. Its width
    // is left out: the engine reads sizes from the Representation only, and a variant with
    // both would be filtered by a size the engine never sees.
    const adaptHeightMatch = /\b(?:height|maxHeight)=["'](\d+)["']/i.exec(chunk);
    const adaptHeight = adaptHeightMatch ? Number.parseInt(adaptHeightMatch[1], 10) : null;

    // Parse each <Representation ... /> or <Representation ...> inside
    const repRegex = /<Representation\b([^>]*)/gi;
    let repMatch;

    while ((repMatch = repRegex.exec(chunk)) !== null) {
      const repAttrs = repMatch[1];

      const widthMatch = /\bwidth=["'](\d+)["']/i.exec(repAttrs);
      const heightMatch = /\bheight=["'](\d+)["']/i.exec(repAttrs);
      const bwMatch = /\bbandwidth=["'](\d+)["']/i.exec(repAttrs);
      const codecsMatch = /\bcodecs=["']([^"']+)["']/i.exec(repAttrs);

      const width = widthMatch && heightMatch ? Number.parseInt(widthMatch[1], 10) : null;
      const height = heightMatch ? Number.parseInt(heightMatch[1], 10) : adaptHeight;
      const bandwidth = bwMatch ? Number.parseInt(bwMatch[1], 10) : null;
      const codecs = codecsMatch ? codecsMatch[1] : null;

      const variant = {
        kind,
        width: Number.isFinite(width) ? width : null,
        height: Number.isFinite(height) ? height : null,
        bandwidth: Number.isFinite(bandwidth) ? bandwidth : null,
        codecs,
        lang: langMatch ? langMatch[1] : null,
        url: null,
        label: ''
      };
      variant.label = describeVariant(variant);

      variants.push(variant);
    }
  }

  // Sort video, audio, subtitle; then highest height, then bandwidth
  const rank = { video: 0, audio: 1, subtitle: 2 };
  return variants.sort((a, b) => {
    if (a.kind !== b.kind) return rank[a.kind] - rank[b.kind];
    return (b.height || 0) - (a.height || 0) || (b.bandwidth || 0) - (a.bandwidth || 0);
  });
}
