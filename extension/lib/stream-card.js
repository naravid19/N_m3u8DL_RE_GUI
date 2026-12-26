/**
 * What a stream card says: pure functions from a stream and what is known of its manifest to text.
 */
import { elideUrl, formatBytes, formatDuration } from './format.js';
import { isManifest } from './list-policy.js';
import { trackSelector, videoSelector } from './manifest.js';

/**
 * What the manifests say about one card. `state` is 'unread', 'reading', 'failed' or 'read'.
 * For a plain file the popup adds the `height` and `duration` that the player on the page shows.
 * An HLS list of qualities does not say how long the video is; the playlist of a quality does.
 */
export function cardFacts(card, probeOf) {
  const own = probeOf(card.url);
  const known = [own, ...(card.links ?? []).map((link) => probeOf(link.url))].filter(Boolean);
  const timed = known.find((p) => p.duration || p.live);
  return {
    state: !own ? 'unread' : own.loading ? 'reading' : own.error ? 'failed' : 'read',
    error: own?.error ?? null,
    variants: own?.variants ?? [],
    drm: known.some((p) => p.drm),
    duration: timed?.duration ?? null,
    live: Boolean(timed?.live)
  };
}

/** The qualities the engine can tell apart: [{ selector, name, variant }], best first. Backup streams repeat one. */
export function qualityChoices(variants) {
  const bySelector = new Map();
  for (const v of variants) {
    if (v.kind === 'video' && !bySelector.has(videoSelector(v))) bySelector.set(videoSelector(v), v);
  }
  bySelector.delete('best'); // says neither size nor bitrate, so it cannot be picked

  const short = (v) => (v.height ? `${v.height}p` : v.label);
  const names = [...bySelector.values()].map(short);
  return [...bySelector].map(([selector, variant]) => {
    const name = short(variant);
    return { selector, variant, name: names.filter((n) => n === name).length > 1 ? variant.label : name };
  });
}

/** What a download without a pick takes. The engine and the Cloudflare downloader go by bitrate, not by height. */
export function bestChoice(choices) {
  return choices.reduce((best, c) => ((c.variant.bandwidth || 0) > (best?.variant.bandwidth || 0) ? c : best), choices[0]);
}

/**
 * Bytes of one quality with its sound, or null. DASH and Smooth Streaming give the sound its own
 * bitrate. Without a picked track it counts the best one, as the engine takes.
 */
export function estimateSize(variant, { variants, duration }, audio) {
  if (!variant?.bandwidth || !duration) return null;
  const sound = Math.max(0, ...variants.map((v) => (v.kind === 'audio' && (!audio || trackSelector(v) === audio) && v.bandwidth) || 0));
  return ((variant.bandwidth + sound) * duration) / 8;
}

const UNSURE = 'Might not be a video';

function describeQualities({ state, variants }, unsure) {
  if (state === 'reading') return 'Reading qualities…';
  if (state !== 'read' && unsure) return UNSURE;
  if (state === 'unread') return 'Qualities not read';
  if (state === 'failed') return 'Quality unknown';
  const videos = qualityChoices(variants).filter((c) => !c.variant.audioOnly);
  if (videos.length > 1) return `${videos.length} qualities`;
  if (videos.length === 1) return videos[0].variant.height ? `One quality, ${videos[0].name}` : 'One quality';
  const isSound = (v) => v.audioOnly || v.kind === 'audio';
  return variants.length > 0 && variants.every(isSound) ? 'Audio only' : 'One quality';
}

/** The line next to the kind. The size of a manifest is left out: it says nothing about the video. */
export function describeCard(card, facts) {
  const unsure = card.confidence === 'low';
  const length = facts.live ? 'Live' : formatDuration(facts.duration);
  if (isManifest(card)) {
    return [describeQualities(facts, unsure), length].filter(Boolean).join(' · ');
  }
  if (card.kind === 'Abyss') return 'Player page · full video';

  const size = formatBytes(card.sizeBytes, Boolean(card.isPartial));
  const role = unsure ? UNSURE : card.kind === 'Audio' ? 'Audio only' : 'Video file';
  return [role, facts.height && `${facts.height}p`, length, size].filter(Boolean).join(' · ');
}

function pickedChoice(facts, picked) {
  const choices = qualityChoices(facts.variants);
  return choices.find((c) => c.selector === picked) ?? bestChoice(choices);
}

/** "about 2.4 GB" for the picked quality and sound, or '' when the manifest does not tell. */
export function sizeText(card, facts, picked, audio) {
  const size = isManifest(card) ? estimateSize(pickedChoice(facts, picked)?.variant, facts, audio) : null;
  return size ? `about ${formatBytes(size)}` : '';
}

/** "Download 1080p · about 2.4 GB": what the button will really fetch. `picked` is a selector or 'best'. */
export function downloadLabel(card, facts, picked, audio) {
  const choice = pickedChoice(facts, picked);
  const height = choice?.variant.height ?? facts.height;
  const what = height ? ` ${height}p` : choice?.variant.audioOnly ? ' audio only' : '';
  return [`Download${what}`, sizeText(card, facts, picked, audio)].filter(Boolean).join(' · ');
}

/** Cuts the middle out of a long text, unless that is what tells it from the others. */
function shorten(text, others, max) {
  const cut = elideUrl(text, max);
  const alike = others.filter((o) => o !== text && elideUrl(o, max) === cut);
  if (alike.length === 0) return cut;
  const common = (o) => { let i = 0; while (text[i] === o[i]) i++; return i; };
  const start = Math.max(...alike.map(common)) - Math.floor(max / 2);
  return `…${text.slice(start, start + max - 2)}…`;
}

/**
 * The shortest name for each address that no other address in the list has: "master.m3u8", or
 * "ep1/master.m3u8" next to "ep2/master.m3u8". Addresses that differ only in the query get the
 * first parameter that tells them apart. All videos of a page have the same title, so this and
 * the length are what a user can go by.
 */
export function distinctNames(urls) {
  const parsed = urls.map((url) => {
    try {
      const u = new URL(url);
      const parts = u.pathname.split('/').filter(Boolean);
      return { url, path: parts.length > 0 ? parts : [u.hostname], query: u.searchParams };
    } catch {
      return { url, path: [url], query: new URLSearchParams() };
    }
  });
  const tail = (p, n) => p.path.slice(-n).join('/');

  const found = parsed.map((p) => {
    let n = 1;
    let same = parsed.filter((o) => o.url !== p.url && tail(o, n) === tail(p, n));
    while (same.length > 0 && n < p.path.length) {
      n++;
      same = same.filter((o) => tail(o, n) === tail(p, n));
    }
    if (same.length === 0) return { p, name: tail(p, n) };

    const key = [...p.query.keys()].find((k) => same.every((o) => o.query.get(k) !== p.query.get(k)));
    return { p, name: tail(p, 1), query: key ? `?${key}=${p.query.get(key)}` : '' };
  });
  const names = found.map((f) => f.name), queries = found.map((f) => f.query || '');
  return new Map(found.map(({ p, name, query }) =>
    [p.url, query === undefined ? shorten(name, names, 48) : elideUrl(name, 30) + shorten(query, queries, 24)]));
}
