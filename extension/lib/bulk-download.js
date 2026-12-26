import { toCurl as defaultToCurl } from './curl.js';
import { getMergedCookies as defaultGetMergedCookies, applyMergedCookie as defaultApplyMergedCookie } from './cookies.js';
import { rankStreams, groupByOrigin, matchesFilter } from './list-policy.js';
import { sendEach } from './native.js';
import { countStreams } from './format.js';

/**
 * Strips filesystem-unsafe characters and collapses whitespace for `# nre-save-name`.
 */
export function sanitizeSaveName(rawTitle) {
  if (!rawTitle || typeof rawTitle !== 'string') return '';
  // Windows drops trailing dots and spaces: a "..." name would be the Temp Dir itself.
  return rawTitle.replace(/[#*?<>|"\\/:]/g, ' ').replace(/\s+/g, ' ').trim().replace(/[. ]+$/, '');
}

/**
 * Allocates case-insensitively unique save names for a batch of titles.
 * Pre-reserves all non-empty sanitized titles before assigning numeric suffixes
 * so `['Movie', 'Movie', 'Movie (2)']` yields `['Movie', 'Movie (3)', 'Movie (2)']`.
 * Untitled entries remain `''`.
 */
export function allocateSaveNames(titles) {
  if (!Array.isArray(titles)) return [];

  const sanitized = titles.map((t) => sanitizeSaveName(t));
  const reserved = new Set();
  for (const name of sanitized) {
    if (name) reserved.add(name.toLowerCase());
  }

  const seen = new Set();
  return sanitized.map((base) => {
    if (!base) return '';

    const key = base.toLowerCase();
    if (!seen.has(key)) {
      seen.add(key);
      return base;
    }

    let n = 2;
    while (reserved.has(`${key} (${n})`)) {
      n++;
    }
    const candidate = `${base} (${n})`;
    const candidateKey = candidate.toLowerCase();
    reserved.add(candidateKey);
    seen.add(candidateKey);
    return candidate;
  });
}

/**
 * Names streams of other tabs after their page. The network listener sees a stream before the
 * page has a title, so the title comes from the tab, as long as it still shows that page.
 */
export function withTabTitles(streams, tabs) {
  const byId = new Map(tabs.map((tab) => [tab.id, tab]));
  return streams.map((item) => {
    const tab = byId.get(item.tabId);
    return !item.pageTitle && tab && tab.title && tab.url === item.pageUrl
      ? { ...item, pageTitle: tab.title }
      : item;
  });
}

/**
 * Resolves fallback pageTitle and pageUrl for a stream, scoping active-tab fallback
 * strictly to streams captured from the currently active tab.
 */
export function resolveStreamTabFallback(item, activeTab = {}) {
  const { activeTabId = null, activeTabTitle = '', activeTabUrl = '' } = activeTab || {};
  const isCurrentTab =
    activeTabId != null &&
    activeTabId !== '' &&
    item != null &&
    item.tabId != null &&
    item.tabId !== '' &&
    item.tabId === activeTabId;

  return {
    // '' is a stream of an earlier page that had no title: the one now on the tab is not its own.
    pageTitle: item?.pageTitle ?? (isCurrentTab ? activeTabTitle : '') ?? '',
    pageUrl: (item && item.pageUrl) || (isCurrentTab ? activeTabUrl : '') || null
  };
}

/**
 * Filters selected streams by active search query and orders them to match the popup list.
 */
export function orderStreamsForBulk(streams, { filterQuery = '', currentView = 'current', selectedUrls } = {}) {
  if (!Array.isArray(streams)) return [];

  const normalizedQuery = typeof filterQuery === 'string' ? filterQuery.trim() : '';
  const visible = streams.filter((item) => item && item.url && matchesFilter(item, normalizedQuery));

  const ranked = rankStreams(visible);
  const ordered = currentView === 'all' && !normalizedQuery
    ? groupByOrigin(ranked).flatMap((g) => g.items)
    : ranked;

  return selectedUrls ? ordered.filter((item) => selectedUrls.has(item.url)) : ordered;
}

/**
 * Computes visibility and disabled state for `#btn-bulk-download`.
 */
export function getBulkButtonState({ guiAvailable = null, selectedCount = 0, busy = false } = {}) {
  const visible = guiAvailable === true;
  const disabled = !visible || selectedCount <= 0 || Boolean(busy);
  return { visible, disabled };
}

/**
 * Formats `#bulk-warning` copy so offline state never advertises hidden Download actions.
 */
export function getBulkWarningParts(mismatch, selectedCount, guiAvailable) {
  if (!mismatch || !mismatch.mismatched) return null;
  // Download selected sends every stream with its own headers; only the list has one set for all.
  const guidance = guiAvailable === true ? 'Use Download selected instead.' : 'Copy one site at a time.';
  return {
    strong: `${mismatch.offCount} of ${selectedCount} selected ${mismatch.offCount === 1 ? 'is' : 'are'} from another site.`,
    rest: ` Copy as list keeps the headers of one site only. ${guidance}`
  };
}

/**
 * Builds a cURL payload for one stream with tab-scoped fallback, merged cookies, and directives.
 */
export async function buildStreamCurl(item, {
  activeTabId = null,
  activeTabTitle = '',
  activeTabUrl = '',
  delAfterDone = true,
  saveName,
  selectVideo = null,
  selectAudio = null,
  selectSubtitle = null,
  getMergedCookies = defaultGetMergedCookies,
  applyMergedCookie = defaultApplyMergedCookie,
  toCurl = defaultToCurl
} = {}) {
  const fallback = resolveStreamTabFallback(item, { activeTabId, activeTabTitle, activeTabUrl });
  const cleanTitle = saveName !== undefined
    ? sanitizeSaveName(saveName)
    : sanitizeSaveName(fallback.pageTitle);

  const options = { delAfterDone };
  if (selectVideo) options.selectVideo = selectVideo;
  if (selectAudio) options.selectAudio = selectAudio;
  if (selectSubtitle) options.selectSubtitle = selectSubtitle;
  if (cleanTitle) options.saveName = cleanTitle;

  const mergedCookie = await getMergedCookies(item.url, fallback.pageUrl, item.cookie);
  const streamForCurl = applyMergedCookie({ ...item, pageUrl: fallback.pageUrl }, mergedCookie);

  return toCurl(streamForCurl, options);
}

function formatSuccessToast(sent) {
  return `Sent ${countStreams(sent)} to the app. ${sent === 1 ? 'The download is' : 'The downloads are'} starting.`;
}

function formatUnavailableToast(sent, total, unsent) {
  if (sent === 0) {
    return `Desktop app not found. ${countStreams(unsent)} not sent. Run N_m3u8DL_RE_GUI.exe once or use Copy as list.`;
  }
  return `Sent ${sent} of ${total} streams. Desktop app not found; ${unsent} not sent.`;
}

function formatFailureToast(sent, total, unsent, reason) {
  const detail = reason ? ` (${reason})` : '';
  if (sent === 0) {
    return `Could not send ${countStreams(unsent)} to the app${detail}.`;
  }
  return `Sent ${sent} of ${total} streams; ${unsent} not sent${detail}.`;
}

/**
 * Creates a single-flight controller for bulk sending selected streams to the desktop GUI.
 */
export function createBulkDownloadController({
  loadStreams,
  selectedUrls,
  getFilterQuery = () => '',
  getCurrentView = () => 'current',
  getActiveTab = () => ({ activeTabId: null, activeTabTitle: '', activeTabUrl: '' }),
  getDelAfterDone = () => true,
  getGuiAvailable = () => true,
  setGuiAvailable = () => {},
  buildCurl,
  getMergedCookies = defaultGetMergedCookies,
  applyMergedCookie = defaultApplyMergedCookie,
  toCurl = defaultToCurl,
  sendToGui,
  // The popup passes a send that runs in the background worker, so the batch
  // finishes even when the popup closes. Tests send through sendToGui directly.
  sendBatch = (payloads) => sendEach(payloads, sendToGui),
  renderStreams = () => {},
  syncGuiBanner = () => {},
  showToast = () => {},
  setBusy = () => {}
}) {
  let busy = false;

  async function downloadSelected() {
    if (busy) return { started: false, sent: 0, total: 0, unsent: 0, sentUrls: [], reason: 'busy' };
    if (getGuiAvailable() !== true) {
      return { started: false, sent: 0, total: 0, unsent: 0, sentUrls: [], reason: 'unavailable' };
    }
    if (!selectedUrls || selectedUrls.size === 0) {
      return { started: false, sent: 0, total: 0, unsent: 0, sentUrls: [], reason: 'empty' };
    }

    busy = true;
    setBusy(true);

    const releaseBusy = () => {
      if (!busy) return;
      busy = false;
      setBusy(false);
    };

    try {
      const loaded = await loadStreams();
      const streams = Array.isArray(loaded)
        ? loaded
        : (loaded && Array.isArray(loaded.streams) ? loaded.streams : []);
      const filterQuery = getFilterQuery() || '';
      const currentView = getCurrentView() || 'current';
      const queue = orderStreamsForBulk(streams, { filterQuery, currentView, selectedUrls });

      if (queue.length === 0) {
        releaseBusy();
        await renderStreams();
        return { started: true, sent: 0, total: 0, unsent: 0, sentUrls: [], reason: 'empty' };
      }

      const activeTab = getActiveTab() || {};
      const rawTitles = queue.map((item) => resolveStreamTabFallback(item, activeTab).pageTitle);
      const saveNames = allocateSaveNames(rawTitles);

      // Every payload is built here, before anything is sent: building reads cookies
      // through the popup, the send itself runs in the worker.
      const built = [];
      for (let i = 0; i < queue.length; i++) {
        try {
          const payload = buildCurl
            ? await buildCurl(queue[i], saveNames[i])
            : await buildStreamCurl(queue[i], {
                activeTabId: activeTab.activeTabId,
                activeTabTitle: activeTab.activeTabTitle,
                activeTabUrl: activeTab.activeTabUrl,
                delAfterDone: getDelAfterDone(),
                saveName: saveNames[i],
                getMergedCookies,
                applyMergedCookie,
                toCurl
              });
          built.push({ item: queue[i], payload });
        } catch (err) {
          built.push({ item: queue[i], error: (err && err.message) || 'error' });
        }
      }

      const toSend = built.filter((b) => b.error === undefined);
      let results;
      try {
        results = await sendBatch(toSend.map((b) => b.payload));
      } catch (err) {
        results = [];
        toSend.forEach((b) => { b.error = (err && err.message) || 'error'; });
      }
      // Anything but a list means the worker sent nothing: it refused the batch
      // ({ ok: false, reason }) or never answered.
      let batchFailure = null;
      if (!Array.isArray(results)) {
        batchFailure = (results && results.reason) || 'no response';
        results = [];
      }

      const sentUrls = [];
      let unavailable = false;
      let lastFailureReason = batchFailure ?? built.find((b) => b.error !== undefined)?.error ?? null;
      toSend.forEach((b, i) => {
        const result = results[i];
        if (result && result.ok) {
          sentUrls.push(b.item.url);
        } else if (result) {
          const reason = result.reason || 'rejected';
          if (reason === 'unavailable') unavailable = true;
          else lastFailureReason = reason;
        }
      });

      const sentSet = new Set(sentUrls);
      for (const url of sentUrls) {
        selectedUrls.delete(url);
      }
      for (const item of queue) {
        if (!sentSet.has(item.url)) {
          selectedUrls.add(item.url);
        }
      }

      const total = queue.length;
      const sent = sentUrls.length;
      const unsent = total - sent;

      if (unavailable) {
        setGuiAvailable(false);
        releaseBusy();
        await renderStreams();
        await syncGuiBanner();
        showToast(formatUnavailableToast(sent, total, unsent), { tone: 'notice' });
        return { started: true, sent, total, unsent, sentUrls, reason: 'unavailable' };
      }

      releaseBusy();
      await renderStreams();

      if (unsent > 0) {
        showToast(formatFailureToast(sent, total, unsent, lastFailureReason), { tone: 'notice' });
        return { started: true, sent, total, unsent, sentUrls, reason: lastFailureReason || 'rejected' };
      }

      showToast(formatSuccessToast(sent));
      return { started: true, sent, total, unsent: 0, sentUrls, reason: null };
    } finally {
      releaseBusy();
    }
  }

  return {
    downloadSelected,
    isBusy: () => busy
  };
}
