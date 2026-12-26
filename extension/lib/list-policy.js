/**
 * Pure policy functions for stream ranking, grouping, selection, and filtering.
 */

const KIND_RANK = { HLS: 0, DASH: 0, MSS: 0, Abyss: 1, Media: 2, Audio: 2 };

/** Kinds that are a download target in their own right. Abyss is excluded: it is a
 *  player page, which says nothing about what else on the tab is a segment. */
const MANIFEST_KINDS = new Set(['HLS', 'DASH', 'MSS']);

export const isManifest = (item) => MANIFEST_KINDS.has(item?.kind);

/**
 * One entry per video. A player loads the list of qualities and then the playlist of the quality it
 * plays, and both are captured. The second goes into the `links` of the first, but only when the
 * first names its address: a look-alike address proves nothing. Two lists that name the same
 * playlists (an address and where it redirects to) are one video too.
 * `probeOf(url)` gives what is known of a manifest, so a list folds once its manifests are read.
 */
export function foldStreams(streams, probeOf) {
  const playlistsOf = (s) => (probeOf(s.url)?.variants ?? []).map((v) => v.url).filter(Boolean);
  const cardOf = new Map(); // address of a playlist -> the card that names it
  const cardOfAll = new Map(); // all the playlists of a list, joined -> its card
  const cards = [];
  for (const stream of streams) {
    const playlists = playlistsOf(stream);
    const all = playlists.sort().join('\n');
    if (cardOfAll.has(all)) {
      cardOfAll.get(all).links.push(stream);
      continue;
    }
    const card = { ...stream, links: [] };
    cards.push(card);
    if (all) cardOfAll.set(all, card);
    for (const url of playlists) if (!cardOf.has(url)) cardOf.set(url, card);
  }
  return cards.filter((card) => {
    const parent = cardOf.get(card.url);
    if (!parent || playlistsOf(card).length > 0) return true;
    const { links, ...stream } = card;
    parent.links.push(stream);
    return false;
  });
}

/** Hover previews seen on real pages have 100 to 150 KB; a clip of 30 seconds in 720p can have 860 KB. */
const SMALL_FILE_BYTES = 500_000;

/**
 * Sets the small files apart from the videos: { videos, small }. Only behind a video of the same tab:
 * on a page with nothing larger, the small files are what there is.
 */
export function splitSmallFiles(cards) {
  const isSmall = (c) => (c.kind === 'Media' || c.kind === 'Audio') && c.sizeBytes != null && !c.isPartial && c.sizeBytes < SMALL_FILE_BYTES;
  const tabsWithVideo = new Set(cards.filter((c) => !isSmall(c) && c.confidence !== 'low').map((c) => c.tabId));
  const stepsBack = (c) => isSmall(c) && tabsWithVideo.has(c.tabId);
  return { videos: cards.filter((c) => !stepsBack(c)), small: cards.filter(stepsBack) };
}

/** What the user picked on a card that is now a link of another one goes with it. */
export function followPicks(cards, selectedUrls, pickMaps) {
  for (const card of cards) {
    for (const { url } of card.links) {
      if (selectedUrls.delete(url)) selectedUrls.add(card.url);
      for (const picks of pickMaps) {
        if (picks.has(url) && !picks.has(card.url)) picks.set(card.url, picks.get(url));
      }
    }
  }
}

/**
 * The next manifest worth a request, or undefined. The oldest first: players load the list of
 * qualities before the playlist of one, and a playlist that has found its list needs no request
 * of its own, except one per video to learn its length. An address that the page never requested
 * is left out: a page can name any address, also one inside the user's network.
 */
export function nextToRead(cards, probeOf) {
  const oldestFirst = cards.filter(isManifest).sort((a, b) => (a.timestamp || 0) - (b.timestamp || 0));
  const unread = oldestFirst.find((card) => card.requested && !probeOf(card.url));
  if (unread) return unread;
  for (const { url, links } of oldestFirst) {
    const known = [url, ...links.map((l) => l.url)].map(probeOf);
    if (known.some((p) => p?.loading || p?.duration || p?.live)) continue;
    const link = links.find((l) => l.requested && !probeOf(l.url));
    if (link) return link;
  }
  return undefined;
}

/**
 * Ranks streams: manifests first (HLS, DASH, MSS), then Abyss, then Media/Audio,
 * high confidence before low, newest timestamp first.
 * Does not mutate the input array.
 */
export function rankStreams(streams) {
  if (!Array.isArray(streams)) return [];
  return [...streams].sort((a, b) =>
    (KIND_RANK[a.kind] ?? 3) - (KIND_RANK[b.kind] ?? 3) ||
    (a.confidence === 'low') - (b.confidence === 'low') ||
    (b.timestamp || 0) - (a.timestamp || 0)
  );
}

/**
 * Groups streams by referer origin, with null referer streams placed in a trailing bucket.
 * Returns Array<{ origin: string|null, items: Array }>.
 */
export function groupByOrigin(streams) {
  if (!Array.isArray(streams) || streams.length === 0) return [];

  const map = new Map();
  const noRefererItems = [];

  for (const item of streams) {
    if (!item.referer) {
      noRefererItems.push(item);
    } else {
      let origin;
      try {
        origin = new URL(item.referer).origin;
      } catch {
        origin = item.referer;
      }
      if (!map.has(origin)) {
        map.set(origin, { origin, items: [] });
      }
      map.get(origin).items.push(item);
    }
  }

  const groups = Array.from(map.values());
  if (noRefererItems.length > 0) {
    groups.push({ origin: null, items: noRefererItems });
  }

  return groups;
}

/**
 * Returns a new Set of selected URLs that are still present in streams.
 * Does not mutate the input selectedUrls Set.
 */
export function reconcileSelection(selectedUrls, streams) {
  const result = new Set();
  if (!selectedUrls || !streams || selectedUrls.size === 0) return result;

  const streamUrls = new Set();
  for (const s of streams) {
    if (s && s.url) streamUrls.add(s.url);
  }

  for (const url of selectedUrls) {
    if (streamUrls.has(url)) {
      result.add(url);
    }
  }
  return result;
}

/**
 * The select-all box: selects every visible stream, or clears them when all are selected already.
 * The box only shows once something is selected, so a partial selection has to fill up.
 */
export function toggleAll(selectedUrls, visibleStreams) {
  const clear = visibleStreams.every((s) => selectedUrls.has(s.url));
  for (const s of visibleStreams) {
    if (clear) selectedUrls.delete(s.url);
    else selectedUrls.add(s.url);
  }
}

/**
 * Tests whether a stream matches a case-insensitive search query against url, kind or page title.
 */
export function matchesFilter(stream, query) {
  if (!query || typeof query !== 'string' || !query.trim()) return true;
  if (!stream) return false;

  const q = query.trim().toLowerCase();
  const links = (stream.links ?? []).map((link) => link.url);
  return [stream.url, stream.kind, stream.pageTitle, ...links].some((text) => Boolean(text) && text.toLowerCase().includes(q));
}
