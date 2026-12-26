/**
 * The only module that touches chrome.storage.
 *
 * Uses storage.session, not storage.local: session is memory-backed and
 * survives service-worker restarts, which is the only durability this data
 * needs. Captured requests carry Cookie headers, and storage.local would
 * persist them unencrypted on disk across browser restarts indefinitely.
 */

import { foldStreams, isManifest } from './list-policy.js';

const RECENT_KEY = 'recent_streams';
const VARIANTS_CACHE_PREFIX = 'variants_';
const DISMISSED_PREFIX = 'dismissed_';
const FAILURE_TTL_MS = 30 * 1000; // 30 seconds for failed probes
const SUCCESS_TTL_MS = 60 * 60 * 1000; // 1 hour for successful probes
const MAX_PER_TAB = 25;
const MAX_RECENT = 30;
const MAX_DISMISSED_PER_TAB = 200;
/**
 * A dismissal suppresses a URL for this long, not forever.
 *
 * The trash button dismisses everything it clears, so that a page still
 * fetching cannot refill the list milliseconds later. Storing that with no
 * expiry made the cure permanent: clearTabView never removes a dismissed key
 * (only clearTab does, on tab close or an origin change), so the stream the
 * user cleared could never come back for that tab -- reloading the page did
 * not help, because the URL and the tab id were unchanged.
 */
// Thirty seconds, as both clear specs promise: playback may continue that long
// with the cleared list staying empty.
const DISMISS_TTL_MS = 30 * 1000;

/**
 * The still-suppressed URLs from a stored dismissed list.
 *
 * Entries written before this had a TTL are bare strings with no timestamp.
 * They are treated as expired, which is both the safe default and what
 * releases anyone currently stuck behind a permanent dismissal.
 */
function activeDismissedUrls(raw, now = Date.now()) {
  const active = new Set();
  for (const entry of raw || []) {
    if (entry && typeof entry === 'object' && typeof entry.u === 'string') {
      if (now - (entry.at || 0) <= DISMISS_TTL_MS) active.add(entry.u);
    }
  }
  return active;
}

const tabKeyFor = (tabId) => `tab_${tabId}`;
// { url, title, titledDocument, cleared, answeredAt, since }: the address and title of the tab, the arrival
// time of the document that the title belongs to, the manifests cleared from its list, when its last document
// arrived, and when its site did. See setTabPage, setTabTitle, pageAnswered and dismissMany.
const pageKeyFor = (tabId) => `page_${tabId}`;
const dismissedKeyFor = (tabId) => (tabId && tabId > 0 ? `${DISMISSED_PREFIX}${tabId}` : `${DISMISSED_PREFIX}none`);

/**
 * Whether a media file is a segment of one of these manifests, not a separate video.
 * Players fetch segments by script, so a file that a video element loads itself stands on its
 * own: the page's own .mp4 next to an ad that streams. Only an element that also loaded the
 * manifest (HLS played by the browser) fetches segments.
 */
const isSegment = (item, manifests) =>
  (item.kind === 'Media' || item.kind === 'Audio') && manifests.some((m) => !item.viaElement || m.viaElement);

// Every mutation runs through this chain, so concurrent detections cannot
// read-modify-write over each other. A rejection must not poison the chain.
let writeChain = Promise.resolve();

function serialize(task) {
  const result = writeChain.then(task, task);
  writeChain = result.then(
    () => undefined,
    () => undefined
  );
  return result;
}

async function safeStorageSet(patch) {
  if (!patch || Object.keys(patch).length === 0) return;
  try {
    await chrome.storage.session.set(patch);
  } catch (err) {
    console.warn('chrome.storage.session.set failed:', err);
  }
}

/**
 * Returns the set of dismissed URLs for a tab (or for orphan/no-tab streams when null).
 */
export async function getDismissed(tabId) {
  const key = dismissedKeyFor(tabId);
  const data = await chrome.storage.session.get([key]);
  return activeDismissedUrls(data[key]);
}

/**
 * Dismisses a list of items against their source tab IDs (or dismissed_none if tabId is null).
 * Also removes the dismissed streams from the corresponding tab list and recent list.
 */
export function dismissMany(items) {
  if (!Array.isArray(items) || items.length === 0) {
    return Promise.resolve();
  }
  return serialize(async () => {
    const byTab = new Map();
    for (const item of items) {
      if (!item || !item.url) continue;
      const tid = item.tabId && item.tabId > 0 ? item.tabId : null;
      if (!byTab.has(tid)) byTab.set(tid, []);
      byTab.get(tid).push(item.url);
    }

    const allKeys = [RECENT_KEY];
    for (const tid of byTab.keys()) {
      allKeys.push(dismissedKeyFor(tid));
      if (tid) allKeys.push(tabKeyFor(tid), pageKeyFor(tid));
    }

    const data = await chrome.storage.session.get(allKeys);
    const patch = {};
    let currentRecent = data[RECENT_KEY] || [];

    for (const [tid, urls] of byTab) {
      const dKey = dismissedKeyFor(tid);
      const now = Date.now();
      const urlSet = new Set();
      const byUrl = new Map();
      for (const entry of data[dKey] || []) {
        if (entry && typeof entry === 'object' && typeof entry.u === 'string') {
          if (now - (entry.at || 0) <= DISMISS_TTL_MS) byUrl.set(entry.u, entry);
        }
      }
      for (const u of urls) {
        if (u) {
          byUrl.set(u, { u, at: now });
          urlSet.add(u);
        }
      }
      let array = Array.from(byUrl.values());
      if (array.length > MAX_DISMISSED_PER_TAB) {
        array = array.slice(-MAX_DISMISSED_PER_TAB);
      }
      patch[dKey] = array;

      if (tid) {
        const tKey = tabKeyFor(tid);
        const currentTabList = data[tKey] || [];
        // The page plays on and fetches the segments of the manifest that leaves the list here.
        const cleared = currentTabList.filter((s) => isManifest(s) && urlSet.has(s.url)).map(({ viaElement }) => ({ viaElement }));
        if (cleared.length > 0) {
          const page = data[pageKeyFor(tid)];
          patch[pageKeyFor(tid)] = { ...page, cleared: [...(page?.cleared || []), ...cleared] };
        }
        patch[tKey] = currentTabList.filter((s) => !urlSet.has(s.url));
      }

      currentRecent = currentRecent.filter((s) => {
        if (tid) {
          return !(s.tabId === tid && urlSet.has(s.url));
        }
        return !((!s.tabId || s.tabId <= 0) && urlSet.has(s.url));
      });
    }

    patch[RECENT_KEY] = currentRecent;
    await safeStorageSet(patch);
  });
}

/**
 * Dismisses a set of URLs for a specific tab so they do not immediately
 * reappear on subsequent requests while playback continues.
 */
export function dismissStreams(tabId, urls) {
  return dismissMany((urls || []).map((u) => ({ url: u, tabId })));
}

/** True when a session-storage change touches the lists the popup shows for this tab. */
export function touchesStreams(changes, tabId) {
  return RECENT_KEY in changes || tabKeyFor(tabId) in changes;
}

/** The stream lists as they are now, for Undo after a clear. */
export async function snapshotStreams() {
  const all = await chrome.storage.session.get(null);
  return Object.fromEntries(Object.entries(all).filter(([key]) => key === RECENT_KEY || key.startsWith('tab_')));
}

/** Undoes a clear: lifts its dismissals and puts the lists back behind anything captured since. */
export async function restoreStreams(snapshot, dismissedItems) {
  await undismissMany(dismissedItems);
  await serialize(async () => {
    const current = await chrome.storage.session.get(Object.keys(snapshot));
    const patch = {};
    for (const [key, before] of Object.entries(snapshot)) {
      const since = current[key] || [];
      const urls = new Set(since.map((s) => s.url));
      patch[key] = [...since, ...before.filter((s) => !urls.has(s.url))]
        .slice(0, key === RECENT_KEY ? MAX_RECENT : MAX_PER_TAB);
    }
    await safeStorageSet(patch);
  });
}

/**
 * Undismisses a list of items by removing them from the respective dismissed sets.
 */
export function undismissMany(items) {
  if (!Array.isArray(items) || items.length === 0) {
    return Promise.resolve();
  }
  return serialize(async () => {
    const byTab = new Map();
    for (const item of items) {
      if (!item || !item.url) continue;
      const tid = item.tabId && item.tabId > 0 ? item.tabId : null;
      if (!byTab.has(tid)) byTab.set(tid, []);
      byTab.get(tid).push(item.url);
    }

    const allKeys = Array.from(byTab.keys()).map((tid) => dismissedKeyFor(tid));
    const data = await chrome.storage.session.get(allKeys);
    const patch = {};

    for (const [tid, urls] of byTab) {
      const dKey = dismissedKeyFor(tid);
      const current = data[dKey] || [];
      const urlSet = new Set(urls);
      patch[dKey] = current.filter((entry) => {
        const url = entry && typeof entry === 'object' ? entry.u : entry;
        return !urlSet.has(url);
      });
    }

    if (Object.keys(patch).length > 0) {
      await safeStorageSet(patch);
    }
  });
}

/**
 * The content script and the network report the same stream, in either order. The first report stays
 * and takes what it lacks: only the network knows the size, the headers and who loaded the stream.
 */
function fillIn(known, item) {
  known.viaElement ||= item.viaElement;
  known.requested ||= item.requested;
  known.isCloudflare ||= item.isCloudflare;
  if (known.sizeBytes == null && item.sizeBytes != null) {
    known.sizeBytes = item.sizeBytes;
    known.isPartial = item.isPartial;
  }
  if (!known.headers?.length && item.headers?.length) {
    known.headers = item.headers;
    known.cookie = item.cookie;
    known.origin = item.origin;
  }
}

/**
 * Records a stream against its tab and in the global recent list.
 * Returns the new length of the tab's list, for the badge.
 */
export function addStream(tabId, item) {
  return serialize(async () => {
    const effectiveTabId = tabId && tabId > 0 ? tabId : null;
    const dismissedKey = dismissedKeyFor(effectiveTabId);
    const keys = effectiveTabId
      ? [tabKeyFor(effectiveTabId), RECENT_KEY, dismissedKey, pageKeyFor(effectiveTabId)]
      : [RECENT_KEY, dismissedKey];

    // Scoped read: pulling the whole area back on every detection is O(all tabs).
    const data = await chrome.storage.session.get(keys);
    const patch = {};
    let tabCount = 0;
    const page = effectiveTabId ? data[pageKeyFor(effectiveTabId)] : null;
    item = { ...item, pageUrl: item.pageUrl || page?.url || null };

    const dismissed = activeDismissedUrls(data[dismissedKey]);
    // The browser keeps a page that was left for a while, so answers to its requests still come in.
    const isFromLastSite = item.sentAt < page?.since;
    if (dismissed.has(item.url) || isFromLastSite) {
      if (effectiveTabId) {
        const currentList = data[tabKeyFor(effectiveTabId)] || [];
        return currentList.length;
      }
      return 0;
    }

    if (effectiveTabId) {
      const key = tabKeyFor(effectiveTabId);
      let list = data[key] || [];

      if (isSegment(item, [...list.filter(isManifest), ...(page?.cleared || [])])) {
        // Its manifest is the download target for this tab, or was until it was cleared.
        // Dropping the segment is what keeps the manifest visible.
        return list.length;
      }

      if (isManifest(item)) {
        // Evict the segments captured before their manifest.
        list = list.filter((s) => !isSegment(s, [item]));
      }

      const known = list.find((s) => s.url === item.url);
      if (known) {
        fillIn(known, item);
      } else {
        list.unshift(item);
        if (list.length > MAX_PER_TAB) {
          const oldestFile = list.findLastIndex((s, i) => i > 0 && !isManifest(s));
          list.splice(oldestFile > 0 ? oldestFile : list.length - 1, 1);
        }
      }

      patch[key] = list;
      tabCount = list.length;
    }

    let recent = data[RECENT_KEY] || [];
    const incomingIsManifest = isManifest(item);

    // M3: When a manifest arrives on a tab, purge earlier media segments from that tab in recent_streams
    if (incomingIsManifest && effectiveTabId) {
      recent = recent.filter((s) => !(s.tabId === effectiveTabId && isSegment(s, [item])));
    }

    const knownRecent = recent.find((s) => s.url === item.url);
    if (knownRecent) {
      fillIn(knownRecent, item);
    } else {
      recent.unshift(item);
      if (recent.length > MAX_RECENT) recent.length = MAX_RECENT;
    }

    patch[RECENT_KEY] = recent;

    if (Object.keys(patch).length > 0) {
      await safeStorageSet(patch);
    }

    return tabCount;
  });
}

export async function getTabStreams(tabId) {
  if (!tabId || tabId <= 0) return [];
  const key = tabKeyFor(tabId);
  const data = await chrome.storage.session.get([key]);
  return data[key] || [];
}

export async function getRecentStreams() {
  const data = await chrome.storage.session.get([RECENT_KEY]);
  return data[RECENT_KEY] || [];
}

/**
 * Gives the streams of the page that a tab leaves the title it had. A stream has none of its own (null)
 * while its page is there, and the popup shows the one of the tab. '' says that the page had none.
 */
const keepTitle = (streams, tabId, title) =>
  (streams || []).map((s) => (s.tabId === tabId && s.pageTitle == null ? { ...s, pageTitle: title || '' } : s));

export function clearTab(tabId) {
  if (!tabId || tabId <= 0) return Promise.resolve();
  return serialize(async () => {
    const data = await chrome.storage.session.get([RECENT_KEY, pageKeyFor(tabId)]);
    if (data[RECENT_KEY]) await safeStorageSet({ [RECENT_KEY]: keepTitle(data[RECENT_KEY], tabId, data[pageKeyFor(tabId)]?.title) });
    await chrome.storage.session.remove([tabKeyFor(tabId), dismissedKeyFor(tabId), pageKeyFor(tabId)]);
  });
}

export function originOf(url) {
  try {
    return new URL(url).origin;
  } catch {
    return null;
  }
}

/**
 * Records the address a tab shows; another site drops the streams of the one before.
 * In storage, not in the worker: Chrome stops an idle worker after 30 seconds, and with the
 * address forgotten the streams of one site stayed listed on the next.
 * ponytail: a segment asked for in the last ~25 ms of the old page still gets in, because the new
 * document had arrived by then. The webNavigation permission would tell the exact moment.
 * ponytail: a page that sets its new title before its new address gives the streams it had the new one.
 * If that is ever seen, remember the title before the last as well.
 */
export function setTabPage(tabId, url) {
  if (!tabId || tabId <= 0) return Promise.resolve();
  return serialize(async () => {
    const key = pageKeyFor(tabId), listKey = tabKeyFor(tabId);
    const data = await chrome.storage.session.get([key, listKey, RECENT_KEY]);
    const { url: from, title, titledDocument, answeredAt, since } = data[key] || {};
    const isNewSite = Boolean(from) && originOf(from) !== originOf(url);
    // Without a new document the page only changed its own address, and may still get its title.
    const isNewDocument = isNewSite || answeredAt !== titledDocument;
    const patch = {
      [key]: { url, title: isNewDocument ? undefined : title, titledDocument: answeredAt, answeredAt, since: isNewSite ? answeredAt : since }
    };
    if (url !== from && (title || isNewDocument)) {
      for (const list of [listKey, RECENT_KEY]) if (data[list]) patch[list] = keepTitle(data[list], tabId, title);
    }
    if (isNewSite) {
      delete patch[listKey];
      await chrome.storage.session.remove([listKey, dismissedKeyFor(tabId)]);
    }
    await safeStorageSet(patch);
  });
}

/** Remembers the title of a tab for the moment the tab leaves the page. */
export function setTabTitle(tabId, title) {
  if (!tabId || tabId <= 0) return Promise.resolve();
  return serialize(async () => {
    const key = pageKeyFor(tabId);
    const page = (await chrome.storage.session.get([key]))[key];
    await safeStorageSet({ [key]: { ...page, title } });
  });
}

/** A document arrives for the tab, maybe the same one again: its media is no longer the rest of a cleared stream. */
export function pageAnswered(tabId, at) {
  if (!tabId || tabId <= 0) return Promise.resolve();
  return serialize(async () => {
    const key = pageKeyFor(tabId);
    const { url, title, titledDocument, since } = (await chrome.storage.session.get([key]))[key] || {};
    await safeStorageSet({ [key]: { url, title, titledDocument, since, answeredAt: at } });
  });
}

/**
 * Clears streams for a specific tab view and prunes only that tab's streams from recent_streams.
 */
export function clearTabView(tabId) {
  if (!tabId || tabId <= 0) return Promise.resolve();
  return serialize(async () => {
    const tabKey = tabKeyFor(tabId);
    const data = await chrome.storage.session.get([RECENT_KEY]);
    const currentRecent = data[RECENT_KEY] || [];
    const filteredRecent = currentRecent.filter((s) => s.tabId !== tabId);

    await chrome.storage.session.remove([tabKey]);
    await safeStorageSet({ [RECENT_KEY]: filteredRecent });
  });
}

/**
 * Retrieves cached probe variants for a manifest URL, respecting TTL.
 */
export async function getCachedVariants(url, now = Date.now()) {
  if (!url) return null;
  return (await getCachedProbes([url], now)).get(url) ?? null;
}

/** The same for many addresses in one read: Map of address -> result, without the unknown and the expired ones. */
export async function getCachedProbes(urls, now = Date.now()) {
  const data = await chrome.storage.session.get(urls.map((url) => VARIANTS_CACHE_PREFIX + url));
  const found = new Map();
  for (const url of urls) {
    const { timestamp, ...result } = data[VARIANTS_CACHE_PREFIX + url] ?? {};
    if (now - timestamp <= (result.error ? FAILURE_TTL_MS : SUCCESS_TTL_MS)) found.set(url, result);
  }
  return found;
}

/** The streams of a tab as the popup shows them, one card per video. The badge counts these. */
export async function getTabCards(tabId) {
  const streams = await getTabStreams(tabId);
  const probes = await getCachedProbes(streams.map((s) => s.url));
  return foldStreams(streams, (url) => probes.get(url));
}

/** True when a session-storage change holds a manifest that was just read. */
export const touchesProbes = (changes) => Object.keys(changes).some((key) => key.startsWith(VARIANTS_CACHE_PREFIX));

/**
 * Caches probe variants for a manifest URL in session storage.
 */
export function setCachedVariants(url, result, now = Date.now()) {
  if (!url || !result) return Promise.resolve();
  const key = `${VARIANTS_CACHE_PREFIX}${url}`;
  return serialize(async () => {
    await safeStorageSet({ [key]: { ...result, timestamp: now } });
  });
}

/**
 * Clears all tab streams, recent streams list, and variant caches in a serialized transaction.
 * Deliberately preserves dismissed sets so still-playing tabs do not refill.
 */
export function clearAll() {
  return serialize(async () => {
    const all = await chrome.storage.session.get(null);
    const keys = Object.keys(all).filter(
      (k) =>
        k.startsWith('tab_') ||
        k.startsWith(VARIANTS_CACHE_PREFIX) ||
        k === RECENT_KEY
    );
    if (keys.length > 0) {
      await chrome.storage.session.remove(keys);
    }
  });
}

/**
 * Drops per-tab lists and dismissed sets whose tab no longer exists.
 * onRemoved only fires while the service worker is awake, so tabs closed
 * during an idle period leak keys.
 * Called from the popup, which is the one moment the full key list matters.
 */
export function sweepOrphanTabs(liveTabIds) {
  return serialize(async () => {
    const liveTabKeys = new Set(liveTabIds.map((id) => tabKeyFor(id)));
    const liveDismissedKeys = new Set(liveTabIds.map((id) => dismissedKeyFor(id)));
    const all = await chrome.storage.session.get(null);
    const stale = Object.keys(all).filter(
      (key) =>
        (key.startsWith('tab_') && !liveTabKeys.has(key)) ||
        (key.startsWith(DISMISSED_PREFIX) && key !== `${DISMISSED_PREFIX}none` && !liveDismissedKeys.has(key))
    );
    if (stale.length > 0) {
      await chrome.storage.session.remove(stale);
    }
    return stale.length;
  });
}

const GUI_HINT_SNOOZE_KEY = 'gui_hint_snoozed_until';
const GUI_HINT_SNOOZE_MS = 7 * 24 * 60 * 60 * 1000;

/**
 * Whether the user snoozed the "install the desktop app" banner. Uses
 * chrome.storage.local so the choice survives browser restarts: someone who only
 * ever copies cURL should not be nagged on every popup open. Holds a timestamp,
 * never user data. A snooze, not a permanent dismissal: a user who forgot to
 * install the app is reminded again after a week.
 */
export async function isGuiHintDismissed(now = Date.now()) {
  try {
    const data = await chrome.storage.local.get([GUI_HINT_SNOOZE_KEY]);
    return Number(data[GUI_HINT_SNOOZE_KEY]) > now;
  } catch {
    return false;
  }
}

/** Returns false when the choice could not be persisted, so the caller can keep it in memory. */
export async function dismissGuiHint(now = Date.now()) {
  try {
    await chrome.storage.local.set({ [GUI_HINT_SNOOZE_KEY]: now + GUI_HINT_SNOOZE_MS });
    return true;
  } catch (err) {
    console.debug('Failed to persist GUI hint dismissal', err);
    return false;
  }
}

/** The app answered, so a later disappearance deserves a fresh banner. */
export async function clearGuiHintDismissal() {
  try {
    await chrome.storage.local.remove([GUI_HINT_SNOOZE_KEY]);
  } catch (err) {
    console.debug('Failed to clear GUI hint dismissal', err);
  }
}

const DEL_AFTER_DONE_KEY = 'del_after_done';

/**
 * The popup's "Delete temp files after download" choice. Uses chrome.storage.local so
 * it survives browser restarts. Defaults to true, the same as the engine's own default.
 * Holds a boolean, never user data.
 */
export async function getDelAfterDone() {
  try {
    const data = await chrome.storage.local.get([DEL_AFTER_DONE_KEY]);
    return data[DEL_AFTER_DONE_KEY] !== false;
  } catch {
    return true;
  }
}

export async function setDelAfterDone(value) {
  try {
    await chrome.storage.local.set({ [DEL_AFTER_DONE_KEY]: value === true });
  } catch (err) {
    console.debug('Failed to persist delete-after-done choice', err);
  }
}

const UPDATE_CHECK_CACHE_KEY = 'suite_update_cache';
const UPDATE_SUCCESS_TTL_MS = 24 * 60 * 60 * 1000; // 24 hours
const UPDATE_FAILURE_TTL_MS = 5 * 60 * 1000; // 5 minutes

/**
 * Gets cached suite update result from chrome.storage.local if still within TTL.
 * Uses chrome.storage.local (survives browser restarts) because update check results
 * contain no private user/cookie data — only a public version string and URL.
 */
export async function getCachedUpdateResult(now = Date.now()) {
  try {
    const data = await chrome.storage.local.get([UPDATE_CHECK_CACHE_KEY]);
    const entry = data[UPDATE_CHECK_CACHE_KEY];
    if (!entry || typeof entry !== 'object') return null;

    const timestamp = entry.timestamp || 0;
    const ttl = entry.status === 'check-failed'
      ? UPDATE_FAILURE_TTL_MS
      : UPDATE_SUCCESS_TTL_MS;

    if (now - timestamp > ttl) {
      return null;
    }

    return entry.result || null;
  } catch {
    return null;
  }
}

/**
 * Sets cached suite update result in chrome.storage.local.
 */
export async function setCachedUpdateResult(result, now = Date.now()) {
  if (!result) return;
  try {
    const entry = {
      status: result.status,
      result,
      timestamp: now
    };
    await chrome.storage.local.set({ [UPDATE_CHECK_CACHE_KEY]: entry });
  } catch (err) {
    console.debug('Failed to cache update result', err);
  }
}
