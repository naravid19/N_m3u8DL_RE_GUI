/**
 * N-RE Stream Bridge — Popup Logic
 */

import { getTabStreams, getRecentStreams, getCachedProbes, originOf, clearTab, clearAll, clearTabView, dismissMany, snapshotStreams, restoreStreams, touchesStreams, getCachedUpdateResult, setCachedUpdateResult, isGuiHintDismissed, dismissGuiHint, clearGuiHintDismissal, getDelAfterDone, setDelAfterDone } from '../lib/storage.js';
import { formatRelativeTime, elideUrl, splitUrl, countStreams, emptyListText } from '../lib/format.js';
import { KIND_TITLES } from '../lib/classify.js';
import { toBatchList, findRefererMismatch } from '../lib/curl.js';
import { probeVariants, readPagePlayers } from '../lib/probe.js';
import { trackSelector } from '../lib/manifest.js';
import { cardFacts, describeCard, downloadLabel, sizeText, qualityChoices, bestChoice, distinctNames } from '../lib/stream-card.js';
import { isManifest, foldStreams, nextToRead, followPicks, rankStreams, groupByOrigin, reconcileSelection, matchesFilter, splitSmallFiles, toggleAll } from '../lib/list-policy.js';
import { getExtensionVersion, getVersionOnDisk, isSelfManaged } from '../lib/version.js';
import { getSuiteVersion } from '../lib/suite-version.js';
import { fetchLatestRelease, updateNotice } from '../lib/update-check.js';
import { sendToGui, getApp } from '../lib/native.js';
import { icon, hydrateIcons } from '../lib/icons.js';
import { sanitizeSaveName, resolveStreamTabFallback, withTabTitles, buildStreamCurl, orderStreamsForBulk, getBulkButtonState, getBulkWarningParts, createBulkDownloadController } from '../lib/bulk-download.js';

let activeTabId = null;
let activeTabTitle = '';
let activeTabUrl = '';
let currentView = 'current'; // 'current' | 'all'
let toastTimer = null;
let renderTimer = null;
let renderGeneration = 0;
let rebuildWanted = false; // a render that must rebuild every card is on its way
let paintedList = ''; // the addresses on screen, to see whether the list itself changed
let filterQuery = '';
let guiAvailable = null; // null = not probed yet, true | false
let guiAvailablePromise = null;
let linkedApp = null; // what the app told about itself, see getApp()
let guiHintClosedHere = false; // survives a failed storage write, for this popup only
let missingToastShown = false; // one "app not found" toast per popup open
let delAfterDone = true; // mirrors the "Delete temp files" toggle
let lastSelectedStreams = [];
let bulkController = null;

function checkGuiAvailable() {
  if (guiAvailablePromise) return guiAvailablePromise;
  guiAvailablePromise = getApp().then((app) => {
    linkedApp = app;
    const available = app !== null;
    guiAvailable = available;
    if (available) clearGuiHintDismissal();
    syncGuiBanner();
    return available;
  });
  return guiAvailablePromise;
}

// One banner for the whole popup, not one per card: "unavailable" means the
// native host was never registered (the GUI has not been run once), which is
// true of every card at once.
async function syncGuiBanner() {
  const pill = document.getElementById('link-pill');
  if (pill) {
    const closed = guiAvailable === true && linkedApp?.closed;
    pill.className = `link-pill ${closed ? 'is-ready' : guiAvailable === true ? 'is-linked' : guiAvailable === false ? 'is-missing' : ''}`.trim();
    pill.textContent = closed ? 'App ready' : guiAvailable === true ? 'App linked' : guiAvailable === false ? 'App not found' : 'Checking app';
    pill.title = closed ? 'The app is closed. Download opens it.' : '';
  }
  syncBulkActions();
  renderBulkWarning(lastSelectedStreams);
  const banner = document.getElementById('gui-banner');
  if (!banner) return;
  banner.hidden = guiAvailable !== false || guiHintClosedHere || await isGuiHintDismissed();
}

// The user has just run the exe; ask the browser again instead of making them
// close and reopen the popup. A found host re-renders every card so Download
// takes over as the primary action.
async function recheckGui(button) {
  button.disabled = true;
  guiAvailablePromise = null;
  const available = await checkGuiAvailable();
  button.disabled = false;
  if (available) {
    renderStreams();
    syncUpdateNotice();
    showToast('Desktop app found. Download is ready.');
  } else {
    showToast('Still not found. Run N_m3u8DL_RE_GUI.exe once, then check again.', { tone: 'notice' });
  }
}

const selectedUrls = new Set();
const variantsCache = new Map(); // url -> what is known of its manifest, or { loading: true }
const probeOf = (url) => variantsCache.get(url);
const pagePlayers = new Map(); // address of a video file -> { height, duration }, from the page's own players
const MAX_READS = 3; // manifests read at the same time, so the video on the page keeps its line
let reads = 0;
const COPIED_CURL = 'Copied. In N_m3u8DL_RE_GUI, click "Paste from browser".';
const selectedQualityMap = new Map(); // url -> selectVideo directive string
const selectedAudioMap = new Map(); // url -> selectAudio directive string
const selectedSubtitleMap = new Map(); // url -> selectSubtitle directive string
let smallFilesOpen = false;
const openLinks = new Set(); // urls of the cards whose list of links is open
const cardUpdates = new Map(); // url -> shows on the card now on screen what is known of its stream
const sendingUrls = new Set(); // urls of single downloads the app has not answered yet

function setButtonLabel(button, iconName, text) {
  const svg = iconName ? icon(iconName) : null;
  button.replaceChildren(...(svg ? [svg] : []), document.createTextNode(text));
}

function showToast(message, options = {}) {
  const toast = document.getElementById('toast');
  const toastText = document.getElementById('toast-text') || toast;
  const toastAction = document.getElementById('toast-action');
  if (!toast) return;

  if (toastText !== toast) {
    toastText.textContent = message;
  } else {
    toast.textContent = message;
  }

  if (toastAction) {
    if (options.actionLabel && options.onAction) {
      toastAction.textContent = options.actionLabel;
      toastAction.setAttribute('aria-label', options.actionLabel);
      toastAction.hidden = false;
      toastAction.onclick = (e) => {
        e.stopPropagation();
        options.onAction();
        hideToast();
      };
    } else {
      toastAction.hidden = true;
      toastAction.onclick = null;
    }
  }

  // Reset every call: a neutral notice must not leave later "copied" toasts grey.
  toast.classList.toggle('is-notice', options.tone === 'notice');
  toast.style.display = 'flex';
  if (toastTimer) clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    hideToast();
  }, options.onAction ? 8000 : 3500);
}

function hideToast() {
  const toast = document.getElementById('toast');
  if (toast) toast.style.display = 'none';
  if (toastTimer) {
    clearTimeout(toastTimer);
    toastTimer = null;
  }
}

async function copyWithFeedback(button, text, originalIcon, originalLabel, successMessage) {
  try {
    await navigator.clipboard.writeText(text);
  } catch (err) {
    showToast('Could not write to clipboard. Select the URL and copy it manually.');
    console.debug('[N-RE Stream Bridge] Clipboard write failed:', err);
    return;
  }

  setButtonLabel(button, 'check', 'Copied');
  button.classList.add('is-copied');
  setTimeout(() => {
    setButtonLabel(button, originalIcon, originalLabel);
    button.classList.remove('is-copied');
  }, 1500);

  showToast(successMessage);
}

/** One card per video, with everything already read about the manifests, in this popup or an earlier one. */
async function toCards(streams) {
  const unknown = streams.map((s) => s.url).filter((url) => !variantsCache.has(url));
  for (const [url, result] of await getCachedProbes(unknown)) {
    if (!variantsCache.has(url)) variantsCache.set(url, result);
  }
  return foldStreams(streams, probeOf);
}

/** The cards of the view on screen. */
async function loadStreams() {
  const data = await loadView();
  // Not during a batch: it still removes the addresses that it has sent.
  if (!bulkController?.isBusy()) followPicks(data.streams, selectedUrls, [selectedQualityMap, selectedAudioMap, selectedSubtitleMap]);
  return data;
}

async function loadView() {
  if (currentView === 'current') {
    const streams = activeTabId ? await getTabStreams(activeTabId).then(toCards) : [];
    const otherCount = streams.length === 0 ? splitSmallFiles(await getRecentStreams().then(toCards)).videos.length : 0;
    return { streams, otherCount };
  } else {
    const [recent, tabs] = await Promise.all([getRecentStreams(), chrome.tabs.query({})]);
    return { streams: await toCards(withTabTitles(recent, tabs)), otherCount: 0 };
  }
}

function getKindClass(kind) {
  switch ((kind || '').toLowerCase()) {
    case 'hls': return 'kind-hls';
    case 'dash': return 'kind-dash';
    case 'mss': return 'kind-mss';
    case 'abyss': return 'kind-abyss';
    case 'audio': return 'kind-audio';
    default: return 'kind-media';
  }
}

function syncBulkActions(selectedCount = lastSelectedStreams.length) {
  const btnDownload = document.getElementById('btn-bulk-download');
  const btnCopy = document.getElementById('btn-bulk-copy');
  const { visible, disabled } = getBulkButtonState({
    guiAvailable,
    selectedCount,
    busy: bulkController ? bulkController.isBusy() : false
  });
  if (btnDownload) {
    btnDownload.hidden = !visible;
    btnDownload.disabled = disabled;
  }
  if (btnCopy) {
    btnCopy.classList.toggle('btn-secondary', visible);
  }
}

function renderBulkWarning(selectedStreams = []) {
  const bulkWarning = document.getElementById('bulk-warning');
  if (!bulkWarning) return;

  if (selectedStreams.length === 0) {
    bulkWarning.hidden = true;
    bulkWarning.textContent = '';
    return;
  }

  const mismatch = findRefererMismatch(selectedStreams);
  const parts = getBulkWarningParts(mismatch, selectedStreams.length, guiAvailable);
  if (parts) {
    const strong = document.createElement('strong');
    strong.textContent = parts.strong;
    bulkWarning.replaceChildren(strong, document.createTextNode(parts.rest));
    bulkWarning.hidden = false;
  } else {
    bulkWarning.hidden = true;
    bulkWarning.textContent = '';
  }
}

function updateBulkBar(visibleStreams = []) {
  const bulkBar = document.getElementById('bulk-bar');
  const countLabel = document.getElementById('selected-count');
  const selectAll = document.getElementById('select-all-checkbox');
  const isBusy = Boolean(bulkController && bulkController.isBusy());

  // Non-mutating check against visible streams so unsent off-view/filtered
  // selections stay remembered until the user switches back or clears the filter.
  const visibleSet = reconcileSelection(selectedUrls, visibleStreams);
  const visibleSelected = visibleStreams.filter((s) => visibleSet.has(s.url));
  const visibleCount = visibleSelected.length;
  const total = visibleStreams.length;
  const displayCount = isBusy ? selectedUrls.size : visibleCount;

  if (displayCount > 0) {
    bulkBar.hidden = false;
    countLabel.textContent = `${displayCount} selected`;

    lastSelectedStreams = visibleSelected;
    renderBulkWarning(lastSelectedStreams);
  } else {
    bulkBar.hidden = true;
    countLabel.textContent = '0 selected';
    lastSelectedStreams = [];
    renderBulkWarning([]);
  }

  syncBulkActions(displayCount);

  if (selectAll) {
    selectAll.disabled = isBusy;
    selectAll.checked = total > 0 && visibleCount === total;
    selectAll.indeterminate = visibleCount > 0 && visibleCount < total;
    selectAll.setAttribute(
      'aria-checked',
      visibleCount === total && total > 0 ? 'true' : (visibleCount > 0 ? 'mixed' : 'false')
    );
  }
}

/**
 * A rebuild of the list replaces every card. This remembers the card at the top of the view
 * and the control in use, and returns a function that puts both back on the new cards.
 */
function keepPlace(list) {
  const cards = () => [...list.querySelectorAll('.stream-card')];
  const offset = (card) => card.getBoundingClientRect().top - list.getBoundingClientRect().top;

  const active = document.activeElement;
  const focused = cards().find((card) => card.contains(active));
  // By name, not by position: qualities that were just read add controls in front of the buttons.
  const control = active?.dataset.control;
  // At the very top the user is watching for new streams, so nothing is pinned there.
  const pinned = list.scrollTop > 0 ? cards().find((card) => offset(card) + card.offsetHeight > 0) : null;
  const pinnedOffset = pinned ? offset(pinned) : 0;

  return () => {
    // A card that became a link of another one is followed there.
    const successor = (card) => card && (cards().find((c) => c.dataset.url === card.dataset.url)
      ?? cards().find((c) => [...c.querySelectorAll('.link-address')].some((l) => l.dataset.url === card.dataset.url)));
    const nextFocused = successor(focused);
    const sameCard = nextFocused?.dataset.url === focused?.dataset.url;
    const nextControl = sameCard && control && nextFocused.querySelector(`[data-control="${CSS.escape(control)}"]`);
    if (nextFocused) (nextControl || nextFocused).focus({ preventScroll: true });
    else if (active?.id) document.getElementById(active.id)?.focus({ preventScroll: true }); // the small files button
    const nextPinned = successor(pinned);
    if (nextPinned) list.scrollTop += offset(nextPinned) - pinnedOffset;
  };
}

/**
 * The cards that the list shows: what the filter finds, or else everything but the folded small files.
 * A selected one stays in sight, because Download selected sends it.
 */
function shownCards(streams) {
  if (filterQuery) return streams.filter((s) => matchesFilter(s, filterQuery));
  const { small } = splitSmallFiles(streams);
  return smallFilesOpen ? streams : streams.filter((s) => !small.includes(s) || selectedUrls.has(s.url));
}

function createSmallFilesButton(count) {
  const button = document.createElement('button');
  button.id = 'btn-small-files';
  button.className = 'small-files';
  setButtonLabel(button, smallFilesOpen ? 'chevronDown' : 'chevronRight', `Small files (${count})`);
  button.setAttribute('aria-expanded', String(smallFilesOpen));
  const hint = document.createElement('span');
  hint.className = 'small-files-hint';
  hint.textContent = 'under 500 KB, often previews';
  button.appendChild(hint);
  button.addEventListener('click', () => {
    smallFilesOpen = !smallFilesOpen;
    renderStreams();
  });
  return button;
}

function paint({ streams, otherCount }, rebuild) {
  const emptyState = document.getElementById('empty-state');
  const streamList = document.getElementById('stream-list');
  const filterBar = document.getElementById('filter-bar');
  const filterInput = document.getElementById('stream-filter');
  const hintOtherTabs = document.getElementById('hint-other-tabs');
  const otherTabCount = document.getElementById('other-tab-count');
  const noMatches = document.getElementById('no-matches');
  const noMatchesTerm = document.getElementById('no-matches-term');

  // Keep the filter bar visible whenever a filter is active or the list is long
  const showFilter = shownCards(streams).length >= 5 || filterQuery.length > 0;
  filterBar.hidden = !showFilter;
  if (!showFilter) {
    filterQuery = '';
    filterInput.value = '';
  }

  const displayed = shownCards(streams);
  const small = filterQuery ? [] : splitSmallFiles(streams).small;

  updateBulkBar(displayed);

  if (streams.length === 0) {
    emptyState.style.display = 'block';
    streamList.style.display = 'none';
    streamList.textContent = '';
    noMatches.hidden = true;

    const empty = emptyListText(currentView, activeTabUrl);
    document.getElementById('empty-title').textContent = empty.title;
    document.getElementById('empty-lede').textContent = empty.lede;
    document.getElementById('empty-scan').hidden = !empty.listening;
    hintOtherTabs.hidden = otherCount === 0;
    otherTabCount.textContent = countStreams(otherCount);
    return;
  }

  emptyState.style.display = 'none';

  if (displayed.length === 0) {
    streamList.style.display = 'none';
    streamList.textContent = '';
    noMatches.hidden = false;
    noMatchesTerm.textContent = filterQuery;
    return;
  }

  noMatches.hidden = true;
  streamList.style.display = 'flex';

  // Rank: manifests first, high confidence first, then newest first
  const ranked = rankStreams(displayed.filter((card) => !small.includes(card)));
  const openSmall = rankStreams(displayed.filter((card) => small.includes(card)));

  const list = JSON.stringify([small.length, ...[...ranked, ...openSmall].map((card) => [card.url, ...card.links.map((l) => l.url)])]);
  if (!rebuild && list === paintedList) {
    for (const update of cardUpdates.values()) update();
    return;
  }
  paintedList = list;
  cardUpdates.clear();
  const names = distinctNames([...ranked, ...openSmall].map((card) => card.url));

  const restorePlace = keepPlace(streamList);
  streamList.textContent = ''; // clear without innerHTML

  // Group by page domain if viewing All Recent
  if (currentView === 'all' && !filterQuery) {
    const groups = groupByOrigin(ranked);

    for (const group of groups) {
      const groupWrapper = document.createElement('div');
      groupWrapper.className = 'page-group';
      groupWrapper.setAttribute('role', 'group');

      let headerText = 'Other streams';
      if (group.origin) {
        try {
          headerText = new URL(group.origin).hostname || group.origin;
        } catch {
          headerText = group.origin;
        }
      }
      groupWrapper.setAttribute('aria-label', headerText);

      const groupHeading = document.createElement('div');
      groupHeading.className = 'page-group-header';
      groupHeading.textContent = `${headerText} (${group.items.length})`;
      groupWrapper.appendChild(groupHeading);

      group.items.forEach((item, index) => {
        const card = createStreamCard(item, index, names.get(item.url), displayed);
        groupWrapper.appendChild(card);
      });

      streamList.appendChild(groupWrapper);
    }
  } else {
    ranked.forEach((item, index) => {
      const card = createStreamCard(item, index, names.get(item.url), displayed);
      streamList.appendChild(card);
    });
  }
  if (small.length > 0) {
    streamList.append(
      createSmallFilesButton(small.length),
      ...openSmall.map((item, index) => createStreamCard(item, ranked.length + index, names.get(item.url), displayed))
    );
  }
  restorePlace();
}

/** The payload both Copy as cURL and Download send. */
async function buildCurlFor(item, { saveName } = {}) {
  const fallback = resolveStreamTabFallback(item, { activeTabId, activeTabTitle, activeTabUrl });
  const effectiveSaveName = saveName !== undefined
    ? saveName
    : sanitizeSaveName(item.pageTitle || fallback.pageTitle || '');

  return buildStreamCurl(item, {
    activeTabId,
    activeTabTitle,
    activeTabUrl,
    delAfterDone,
    saveName: effectiveSaveName,
    selectVideo: selectedQualityMap.get(item.url) || null,
    selectAudio: selectedAudioMap.get(item.url) || null,
    selectSubtitle: selectedSubtitleMap.get(item.url) || null
  });
}

function createStreamCard(item, index, name, allDisplayed) {
  const isManifestKind = isManifest(item);
  const pageTitle = item.pageTitle || resolveStreamTabFallback(item, { activeTabId, activeTabTitle, activeTabUrl }).pageTitle;

  const card = document.createElement('div');
  card.className = 'stream-card';
  card.dataset.url = item.url;
  card.tabIndex = 0;
  // Not an option of a listbox: a screen reader hides the buttons inside one.
  card.setAttribute('role', 'group');
  card.setAttribute('aria-label', [pageTitle, name, item.kind].filter(Boolean).join(', '));

  // Position 0 of the *rendered* set. Filtering is when a user most needs the
  // ranking, and a lone stream still benefits from confirmation of its kind.
  if (index === 0) {
    card.classList.add('is-primary');
  }
  if (selectedUrls.has(item.url)) {
    card.classList.add('is-selected');
  }

  // --- Meta Header ---
  const meta = document.createElement('div');
  meta.className = 'stream-meta';

  const metaLeft = document.createElement('div');
  metaLeft.className = 'meta-left';

  // Checkbox for multi-select
  const checkbox = document.createElement('input');
  checkbox.type = 'checkbox';
  checkbox.className = 'stream-checkbox';
  checkbox.dataset.control = 'select';
  checkbox.checked = selectedUrls.has(item.url);
  checkbox.disabled = Boolean(bulkController && bulkController.isBusy());
  checkbox.setAttribute('aria-label', `Select ${name}`);
  checkbox.addEventListener('change', (e) => {
    e.stopPropagation();
    if (bulkController && bulkController.isBusy()) return;
    if (checkbox.checked) {
      selectedUrls.add(item.url);
      card.classList.add('is-selected');
    } else {
      selectedUrls.delete(item.url);
      card.classList.remove('is-selected');
    }
    updateBulkBar(allDisplayed);
  });
  metaLeft.appendChild(checkbox);

  const kindSpan = document.createElement('span');
  kindSpan.className = `stream-kind ${getKindClass(item.kind)}`;
  kindSpan.textContent = item.kind === 'Abyss' ? 'Abyss / Hydrax' : item.kind;
  const expansion = KIND_TITLES[item.kind];
  if (expansion) kindSpan.title = expansion;
  metaLeft.appendChild(kindSpan);

  const descSpan = document.createElement('span');
  descSpan.className = 'stream-desc';
  metaLeft.appendChild(descSpan);

  meta.appendChild(metaLeft);

  if (item.timestamp) {
    const timeSpan = document.createElement('span');
    timeSpan.className = 'stream-time';
    timeSpan.dataset.timestamp = String(item.timestamp);
    timeSpan.textContent = formatRelativeTime(item.timestamp);
    meta.appendChild(timeSpan);
  }

  // --- Name: the page title, then the file and its host. Videos of one page share the title. ---
  const urlBox = document.createElement('div');
  urlBox.className = 'stream-url-box';
  urlBox.title = item.url;

  if (pageTitle) {
    const titleDiv = document.createElement('div');
    titleDiv.className = 'stream-title';
    titleDiv.textContent = pageTitle;
    titleDiv.title = pageTitle;
    urlBox.appendChild(titleDiv);
  }

  const fnDiv = document.createElement('div');
  fnDiv.className = 'url-filename';
  fnDiv.textContent = name;
  const host = originOf(item.url)?.split('//')[1];
  if (host && host !== name) {
    const hostSpan = document.createElement('span');
    hostSpan.className = 'url-host';
    hostSpan.textContent = ` ${elideUrl(host, 40)}`;
    fnDiv.appendChild(hostSpan);
  }
  urlBox.appendChild(fnDiv);

  const choices = document.createElement('div');
  choices.className = 'qualities';

  // --- Action Buttons ---
  const actions = document.createElement('div');
  actions.className = 'actions';

  // The GUI is the whole point of this extension, so handing a stream
  // straight to it leads. It only appears when the GUI is actually
  // installed — Copy as cURL remains the path when it is not.
  const downloadBtn = document.createElement('button');
  downloadBtn.className = 'btn';
  downloadBtn.dataset.control = 'download';
  downloadBtn.hidden = true;
  downloadBtn.title = 'Send this stream to N_m3u8DL-RE GUI and start downloading';
  const showReady = () => {
    const label = downloadLabel(item, factsOf(item), selectedQualityMap.get(item.url), selectedAudioMap.get(item.url));
    setButtonLabel(downloadBtn, 'download', label);
    downloadBtn.setAttribute('aria-label', `${label}, ${name}`);
    downloadBtn.classList.remove('is-copied');
    downloadBtn.disabled = false;
  };
  const showSending = () => {
    downloadBtn.disabled = true;
    setButtonLabel(downloadBtn, null, 'Sending…');
  };
  downloadBtn.addEventListener('click', async () => {
    sendingUrls.add(item.url);
    showSending();

    const result = await buildCurlFor(item)
      .then((payload) => sendToGui(payload))
      .catch((err) => ({ ok: false, reason: err.message }));

    sendingUrls.delete(item.url);
    if (!card.isConnected) renderStreams(); // the card now on screen still says "Sending…"

    if (result.ok) {
      setButtonLabel(downloadBtn, 'check', 'Sent to app');
      downloadBtn.classList.add('is-copied');
      showToast(linkedApp?.closed ? 'Opening the app. The download starts there.' : 'Sent to the app. The download is starting.');
      if (linkedApp) linkedApp.closed = false;
      syncGuiBanner();
      setTimeout(showReady, 2500);
    } else {
      showReady();

      if (result.reason === 'unavailable') {
        // Re-render rather than patch this one card's buttons: every visible
        // card shares the same guiAvailable flag, and createStreamCard is
        // already the one place that decides each card's button state from it.
        guiAvailable = false;
        renderStreams();
        await syncGuiBanner(); // the toast below reads whether the banner is showing
        // The banner holds the steps; the toast only points at them, and only
        // once per popup, so repeated clicks do not nag a user who closed it.
        if (!missingToastShown) {
          missingToastShown = true;
          const bannerShown = !document.getElementById('gui-banner').hidden;
          showToast(
            bannerShown
              ? 'Desktop app not found. See the steps at the top.'
              : 'Desktop app not found. Use Copy as cURL.',
            { tone: 'notice' }
          );
        }
      } else {
        showToast(`The app refused the stream: ${result.reason}`, { tone: 'notice' });
      }
    }
  });

  const copyCurlBtn = document.createElement('button');
  copyCurlBtn.className = 'btn';
  copyCurlBtn.dataset.control = 'copy';
  setButtonLabel(copyCurlBtn, 'clipboard', 'Copy as cURL');
  copyCurlBtn.setAttribute('aria-label', `Copy as cURL, ${name}`);
  copyCurlBtn.addEventListener('click', async () => {
    const curlCmd = await buildCurlFor(item);
    await copyWithFeedback(copyCurlBtn, curlCmd, 'clipboard', 'Copy as cURL', COPIED_CURL);
  });

  const copyUrlBtn = document.createElement('button');
  copyUrlBtn.className = 'btn btn-text';
  copyUrlBtn.dataset.control = 'url';
  setButtonLabel(copyUrlBtn, 'link', 'URL only');
  copyUrlBtn.title = 'Copies the address without the Referer, Cookie or User-Agent headers. Most sites reject it.';
  copyUrlBtn.setAttribute('aria-label', `URL only, copy the address of ${name} without headers`);
  copyUrlBtn.addEventListener('click', async () => {
    await copyWithFeedback(copyUrlBtn, item.url, 'link', 'URL only', 'Copied the URL only, without headers.');
  });

  const links = item.links.length > 0 ? createLinkList(item) : null;
  let linksBtn = null;
  if (links) {
    const showLinks = () => {
      const open = openLinks.has(item.url);
      links.hidden = !open;
      setButtonLabel(linksBtn, open ? 'chevronDown' : 'chevronRight', `Links in this video (${item.links.length + 1})`);
      linksBtn.setAttribute('aria-expanded', String(open));
    };
    linksBtn = document.createElement('button');
    linksBtn.className = 'btn btn-text btn-links';
    linksBtn.dataset.control = 'links';
    linksBtn.addEventListener('click', () => {
      if (!openLinks.delete(item.url)) openLinks.add(item.url);
      showLinks();
    });
    showLinks();
  }

  const primaryRow = document.createElement('div');
  primaryRow.className = 'actions-primary';

  const secondaryRow = document.createElement('div');
  secondaryRow.className = 'actions-secondary';

  actions.append(primaryRow, secondaryRow);

  // Exactly one accent button per card. When the GUI is reachable, Download
  // takes the accent as the full-width primary CTA, and Copy as cURL steps back
  // to the outline treatment in the secondary toolbar; when it is not,
  // Copy as cURL is promoted to the primary CTA in Row 1.
  function applyGuiAvailability(available) {
    downloadBtn.hidden = !available;
    primaryRow.textContent = '';
    secondaryRow.textContent = '';
    if (linksBtn) secondaryRow.appendChild(linksBtn);

    if (available) {
      downloadBtn.className = 'btn';
      copyCurlBtn.className = 'btn btn-secondary';
      copyCurlBtn.title = 'Copy cURL command with headers';
      primaryRow.appendChild(downloadBtn);
      secondaryRow.appendChild(copyCurlBtn);
    } else {
      copyCurlBtn.className = 'btn';
      copyCurlBtn.title = 'Copy cURL command with headers, then click "Paste from browser" in N_m3u8DL_RE_GUI';
      primaryRow.appendChild(copyCurlBtn);
    }
    secondaryRow.appendChild(copyUrlBtn);
  }

  // Render immediately with synchronous baseline (offline layout) to eliminate blank flash and CLS.
  // Promote to primary Download if native host is detected online.
  if (guiAvailable === true) {
    applyGuiAvailability(true);
  } else if (guiAvailable === false) {
    applyGuiAvailability(false);
  } else {
    applyGuiAvailability(false);
    checkGuiAvailable().then((available) => {
      // card, not downloadBtn: the offline baseline above appends only copyCurlBtn,
      // so downloadBtn is not in the DOM yet and its .isConnected is false by
      // construction -- the promotion could never fire on a fresh popup open. The
      // guard is here to skip a card that was re-rendered away while the native
      // host was being probed, and card is the node that answers that.
      if (available && card.isConnected) {
        applyGuiAvailability(true);
      }
    });
  }

  // Card keyboard shortcuts
  card.addEventListener('keydown', async (e) => {
    // These shortcuts belong to the card itself. Without this the events bubble
    // from whichever button holds focus, so Enter on "URL only" copies the cURL
    // command and Space on any button toggles selection instead of activating it.
    if (e.target !== card) return;

    if (e.key === ' ') {
      e.preventDefault();
      if (checkbox.disabled || (bulkController && bulkController.isBusy())) return;
      checkbox.checked = !checkbox.checked;
      checkbox.dispatchEvent(new Event('change'));
    } else if (e.key === 'Enter') {
      e.preventDefault();
      if (guiAvailable && !downloadBtn.hidden) {
        downloadBtn.click();
      } else {
        copyCurlBtn.click();
      }
    }
  });

  // Everything that a manifest can still change. It runs again when one was read, on the same
  // card, so an answer that arrives under the mouse or the focus takes neither away.
  let shownChoices = null;
  const showFacts = () => {
    const facts = factsOf(item);
    // Download names the size. Without the app there is no such button, so the line does.
    const size = guiAvailable === false && sizeText(item, facts, selectedQualityMap.get(item.url), selectedAudioMap.get(item.url));
    descSpan.textContent = [describeCard(item, facts), size].filter(Boolean).join(' · ');
    // A stream detected meanwhile rebuilds the card; a fresh button would send this one twice.
    if (sendingUrls.has(item.url)) showSending();
    else if (!downloadBtn.classList.contains('is-copied')) showReady();

    const state = JSON.stringify([facts.state, facts.error, facts.drm, facts.variants]);
    if (isManifestKind && state !== shownChoices) {
      shownChoices = state;
      renderQualities(choices, item, facts, showFacts);
    }
  };
  showFacts();
  cardUpdates.set(item.url, showFacts);

  card.append(meta, urlBox, choices, actions);
  if (links) card.appendChild(links);

  return card;
}

/** Every address of one video. Each can be copied, for the user who wants exactly that playlist. */
function createLinkList(item) {
  const list = document.createElement('ul');
  list.className = 'link-list';
  const choices = qualityChoices(factsOf(item).variants);
  for (const link of [item, ...item.links]) {
    const row = document.createElement('li');
    const role = choices.find((c) => c.variant.url === link.url)?.name ?? (link === item ? 'All qualities' : link.kind);

    const text = document.createElement('span');
    text.className = 'link-address';
    text.dataset.url = link.url;
    text.title = link.url;
    const roleText = document.createElement('strong');
    roleText.textContent = role;
    text.append(roleText, ` ${elideUrl(splitUrl(link.url).hostAndPath.split('//')[1] ?? link.url, 64)}`);

    const copy = document.createElement('button');
    copy.className = 'btn btn-secondary btn-sm';
    copy.dataset.control = link.url;
    setButtonLabel(copy, 'clipboard', 'cURL');
    copy.setAttribute('aria-label', `cURL, copy the ${role} link`);
    copy.addEventListener('click', async () => {
      await copyWithFeedback(copy, await buildCurlFor(link), 'clipboard', 'cURL', COPIED_CURL);
    });
    row.append(text, copy);
    list.appendChild(row);
  }
  return list;
}

/** Everything known about a card: its manifests, and for a plain file what the page's player says. */
const factsOf = (item) => ({ ...cardFacts(item, probeOf), ...pagePlayers.get(item.url.split('#')[0]) });

async function loadQualities(item, { fresh = false } = {}) {
  variantsCache.set(item.url, { variants: [], error: null, loading: true });
  cardUpdates.get(item.url)?.();
  reads++;
  try {
    const tabId = item.tabId || activeTabId || null;
    variantsCache.set(item.url, await probeVariants(item, tabId, { fresh }));
  } catch (err) {
    variantsCache.set(item.url, { variants: [], error: err.message });
  } finally {
    reads--;
  }
  // By way of the list: the answer can turn two cards into one, and the card may have been rebuilt.
  renderStreams({ rebuild: false });
}

/** Reads what the cards of this tab still miss. It runs after the paint, so the popup never waits for it. */
function readUnknown(cards) {
  while (reads < MAX_READS) {
    const item = nextToRead(cards, probeOf);
    if (!item) return;
    loadQualities(item);
  }
}

/** Length and height of plain video files, asked from the page's players. No request is sent. */
async function askPlayers(cards) {
  if (cards.every(isManifest)) return;
  for (const [url, player] of await readPagePlayers(activeTabId)) pagePlayers.set(url, player);
  for (const update of cardUpdates.values()) update();
}

function statusLine(text, className = '') {
  const status = document.createElement('div');
  status.className = `qualities-status ${className}`.trim();
  const words = document.createElement('span');
  words.textContent = text;
  status.appendChild(words);
  return status;
}

/** The choices of a card: one chip per quality, then audio and subtitles when there is something to pick. */
function renderQualities(area, item, facts, onPick) {
  area.textContent = '';

  if (facts.state === 'reading') {
    const skeleton = document.createElement('div');
    skeleton.className = 'qualities-skeleton';
    skeleton.setAttribute('aria-hidden', 'true'); // the line above says "Reading qualities…"
    for (let i = 0; i < 3; i++) {
      const chip = document.createElement('div');
      chip.className = 'skeleton-chip';
      skeleton.appendChild(chip);
    }
    area.appendChild(skeleton);
    return;
  }

  if (facts.state === 'unread') {
    // Another tab, or an address that the page only mentioned: a request there is the user's choice.
    if (currentView === 'current' && item.requested) return;
    const readBtn = document.createElement('button');
    readBtn.className = 'btn btn-secondary btn-sm';
    readBtn.textContent = 'Read qualities';
    readBtn.addEventListener('click', async () => {
      await loadQualities(item);
      // The answer can bring a playlist into this card, and that one knows the length.
      if (currentView === 'all') readUnknown((await loadStreams()).streams.filter((card) => card.url === item.url));
    });
    area.appendChild(readBtn);
    return;
  }

  if (facts.state === 'failed') {
    const status = statusLine(facts.error);
    const retryBtn = document.createElement('button');
    retryBtn.className = 'btn-retry';
    retryBtn.textContent = 'Retry';
    retryBtn.addEventListener('click', () => loadQualities(item, { fresh: true }));
    status.appendChild(retryBtn);
    area.appendChild(status);
    return;
  }

  if (facts.drm) {
    const warn = statusLine('DRM protected. Needs a decryption key (--key).', 'warn');
    warn.setAttribute('role', 'alert');
    area.appendChild(warn);
  }

  const choices = qualityChoices(facts.variants);
  if (choices.length > 1) {
    const best = bestChoice(choices);
    const picked = selectedQualityMap.get(item.url) || 'best';
    const list = document.createElement('div');
    list.className = 'qualities-list';
    list.setAttribute('role', 'radiogroup');
    list.setAttribute('aria-label', 'Quality');
    for (const choice of [best, ...choices.filter((c) => c !== best)]) {
      // The best one stays "best" and names no quality, so the app goes by its own setting.
      const value = choice === best ? 'best' : choice.selector;
      list.appendChild(createQualityOption(item.url, {
        value,
        selector: choice.selector,
        text: choice === best ? `Best (${choice.name})` : choice.name,
        title: choice.variant.label,
        checked: picked === value,
        onPick: () => {
          selectedQualityMap.set(item.url, value);
          onPick();
        }
      }));
    }
    area.appendChild(list);
  }

  // Audio needs two tracks for a real choice; subtitles are off by default, so one is enough.
  appendTrackPicker(area, item, facts.variants, 'audio', selectedAudioMap, 'Audio', 'Default', 2, onPick);
  appendTrackPicker(area, item, facts.variants, 'subtitle', selectedSubtitleMap, 'Subtitles', 'None', 1, onPick);
}

/** A drop-down with one entry per distinct language/name of `kind`, plus a "none picked" entry. */
function appendTrackPicker(area, item, variants, kind, pickMap, labelText, noneText, minTracks, onPick) {
  const tracks = new Map();
  for (const v of variants) {
    const selector = v.kind === kind ? trackSelector(v) : null;
    if (selector && !tracks.has(selector)) tracks.set(selector, v.label);
  }
  if (tracks.size < minTracks) return;

  const label = document.createElement('label');
  label.className = 'track-picker';
  const select = document.createElement('select');
  select.dataset.control = kind;
  select.add(new Option(noneText, ''));
  for (const [selector, text] of tracks) select.add(new Option(text, selector));
  select.value = pickMap.get(item.url) || '';
  select.addEventListener('change', () => {
    if (select.value) pickMap.set(item.url, select.value);
    else pickMap.delete(item.url);
    onPick();
  });
  label.append(labelText, select);
  area.appendChild(label);
}

function createQualityOption(streamUrl, { value, selector, text, title, checked, onPick }) {
  const label = document.createElement('label');
  label.className = 'quality-option';
  label.title = title;

  const radio = document.createElement('input');
  radio.type = 'radio';
  radio.name = `quality-${streamUrl}`;
  radio.value = value;
  radio.dataset.selector = selector;
  radio.dataset.control = value;
  radio.checked = checked;
  radio.addEventListener('change', onPick);

  label.append(radio, text);
  return label;
}

/**
 * Loads and paints the list. With { rebuild: false } the cards on screen only take in what is new
 * about them, unless the list itself changed.
 */
async function renderStreams({ rebuild = true } = {}) {
  const generation = ++renderGeneration;
  rebuildWanted ||= rebuild; // a later call replaces this one, and must not forget its rebuild
  const data = await loadStreams();
  if (generation !== renderGeneration) return;
  const full = rebuildWanted;
  rebuildWanted = false;
  paint(data, full);
  if (currentView === 'current') {
    readUnknown(data.streams);
    if (full) askPlayers(data.streams);
  }
  updateTabCounts().catch((err) => console.debug('Tab counts unavailable', err));
}

// Both counts at once, so a user on one tab sees whether the other holds anything.
async function updateTabCounts() {
  const [current, recent] = await Promise.all([
    activeTabId ? getTabStreams(activeTabId).then(toCards) : [],
    getRecentStreams().then(toCards)
  ]);
  document.getElementById('count-current').textContent = String(splitSmallFiles(current).videos.length);
  document.getElementById('count-all').textContent = String(splitSmallFiles(recent).videos.length);
}

function refreshTimestamps() {
  document.querySelectorAll('.stream-time[data-timestamp]').forEach((el) => {
    const ts = Number.parseInt(el.dataset.timestamp, 10);
    if (Number.isFinite(ts)) el.textContent = formatRelativeTime(ts);
  });
}

async function init() {
  hydrateIcons();
  try {
    let [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    if (!tab) {
      const tabs = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
      tab = tabs && tabs.length > 0 ? tabs[0] : null;
    }
    if (!tab) {
      const tabs = await chrome.tabs.query({ active: true });
      tab = tabs && tabs.length > 0 ? tabs[0] : null;
    }
    if (tab) {
      if (tab.id) activeTabId = tab.id;
      if (tab.title) activeTabTitle = tab.title;
      if (tab.url) activeTabUrl = tab.url;
    }
  } catch (err) {
    console.error('Could not get active tab', err);
  }

  const delToggle = document.getElementById('opt-del-after-done');
  delAfterDone = await getDelAfterDone();
  delToggle.checked = delAfterDone;
  delToggle.addEventListener('change', () => {
    delAfterDone = delToggle.checked;
    setDelAfterDone(delAfterDone);
  });

  const optionsBtn = document.getElementById('btn-options');
  optionsBtn.addEventListener('click', () => {
    const panel = document.getElementById('options');
    panel.hidden = !panel.hidden;
    optionsBtn.setAttribute('aria-expanded', String(!panel.hidden));
  });

  const recheckBtn = document.getElementById('gui-banner-recheck');
  recheckBtn.addEventListener('click', () => recheckGui(recheckBtn));
  document.getElementById('gui-banner-close').addEventListener('click', async () => {
    guiHintClosedHere = true;
    document.getElementById('gui-banner').hidden = true;
    await dismissGuiHint();
  });

  // Tab switcher
  const tabCurrent = document.getElementById('tab-current');
  const tabAll = document.getElementById('tab-all');
  const streamList = document.getElementById('stream-list');

  const showView = (view) => {
    currentView = view;
    for (const [tab, active] of [[tabCurrent, view === 'current'], [tabAll, view === 'all']]) {
      tab.classList.toggle('active', active);
      tab.setAttribute('aria-pressed', String(active));
    }
    streamList.scrollTop = 0;
    renderStreams();
  };
  tabCurrent.addEventListener('click', () => showView('current'));
  tabAll.addEventListener('click', () => showView('all'));

  // Switch to all recent button inside empty state
  const btnSwitchAll = document.getElementById('btn-switch-all');
  if (btnSwitchAll) {
    btnSwitchAll.addEventListener('click', () => {
      tabAll.click();
    });
  }

  // Action buttons
  document.getElementById('btn-refresh').addEventListener('click', () => {
    renderStreams();
    showToast('Refreshed stream list');
  });

  document.getElementById('btn-clear').addEventListener('click', async () => {
    const { streams } = await loadStreams();
    const before = await snapshotStreams();

    selectedUrls.clear();
    variantsCache.clear();
    openLinks.clear();

    // clearAll wipes the lists and the variant cache but deliberately leaves
    // dismissals alone — they are what stops a still-playing page refilling
    // the list a few milliseconds later.
    const clearedItems = streams.flatMap((s) => [s, ...s.links]).map((s) => ({
      url: s.url,
      tabId: s.tabId || (currentView === 'current' ? activeTabId : null)
    }));

    if (clearedItems.length > 0) {
      await dismissMany(clearedItems);
    }

    if (currentView === 'current' && activeTabId) {
      await clearTabView(activeTabId);
    } else {
      await clearAll();
    }

    renderStreams();
    if (clearedItems.length === 0) {
      showToast('Nothing to clear');
      return;
    }
    showToast(`Cleared ${countStreams(streams.length)}`, {
      actionLabel: 'Undo',
      onAction: async () => {
        await restoreStreams(before, clearedItems);
        renderStreams();
        showToast(`Restored ${countStreams(streams.length)}`);
      }
    });
  });

  // Bulk bar actions
  const selectAll = document.getElementById('select-all-checkbox');
  selectAll.addEventListener('change', async () => {
    if (bulkController && bulkController.isBusy()) return;
    const data = await loadStreams();
    toggleAll(selectedUrls, shownCards(data.streams));
    renderStreams();
  });

  bulkController = createBulkDownloadController({
    loadStreams,
    selectedUrls,
    getFilterQuery: () => filterQuery,
    getCurrentView: () => currentView,
    getActiveTab: () => ({ activeTabId, activeTabTitle, activeTabUrl }),
    getDelAfterDone: () => delAfterDone,
    getGuiAvailable: () => guiAvailable,
    setGuiAvailable: (available) => {
      guiAvailable = available;
    },
    buildCurl: (item, saveName) => buildCurlFor(item, { saveName }),
    sendToGui,
    // The worker runs the sends, so closing the popup does not stop a batch.
    sendBatch: (payloads) => chrome.runtime.sendMessage({ type: 'NRE_SEND_BATCH', payloads }),
    renderStreams,
    syncGuiBanner,
    showToast,
    setBusy: (isBusy) => {
      const btn = document.getElementById('btn-bulk-download');
      if (btn) {
        if (isBusy) {
          btn.disabled = true;
          setButtonLabel(btn, null, 'Sending…');
        } else {
          setButtonLabel(btn, 'download', 'Download selected');
          syncBulkActions();
        }
      }
      selectAll.disabled = isBusy;
      if (typeof document.querySelectorAll === 'function') {
        for (const cb of document.querySelectorAll('.stream-checkbox')) {
          cb.disabled = isBusy;
        }
      }
    }
  });

  const btnBulkDownload = document.getElementById('btn-bulk-download');
  if (btnBulkDownload) {
    btnBulkDownload.addEventListener('click', () => bulkController.downloadSelected());
  }

  const btnBulkCopy = document.getElementById('btn-bulk-copy');
  btnBulkCopy.addEventListener('click', async () => {
    const data = await loadStreams();
    // Same pick as Download selected: selectedUrls also remembers streams the filter hides.
    const selectedStreams = orderStreamsForBulk(data.streams, { filterQuery, currentView, selectedUrls });
    if (selectedStreams.length === 0) return;

    const listPayload = toBatchList(selectedStreams);
    await copyWithFeedback(
      btnBulkCopy,
      listPayload,
      'clipboard',
      'Copy as list',
      `Copied a list of ${countStreams(selectedStreams.length)}. Paste it in the app.`
    );
  });

  // Filter input handler with debouncing
  const filterInput = document.getElementById('stream-filter');
  let filterTimer = null;
  filterInput.addEventListener('input', (e) => {
    filterQuery = e.target.value.trim();
    streamList.scrollTop = 0;
    if (filterTimer) clearTimeout(filterTimer);
    filterTimer = setTimeout(renderStreams, 150);
  });

  // Live storage change listener with debouncing (C3)
  chrome.storage.onChanged.addListener((changes, areaName) => {
    if (areaName !== 'session' || !touchesStreams(changes, activeTabId)) return;
    if (renderTimer) clearTimeout(renderTimer);
    renderTimer = setTimeout(renderStreams, 150);
  });

  // Live relative timestamp refresher
  const ticker = setInterval(refreshTimestamps, 30000);
  window.addEventListener('pagehide', () => clearInterval(ticker));

  // Probe on open, not only when a card renders: with no streams the header
  // pill would otherwise stay on "Checking app" for the life of the popup.
  checkGuiAvailable();

  // Render immediately for fast UI
  renderStreams();

  const versionSpan = document.getElementById('ext-version');
  if (versionSpan) versionSpan.textContent = `v${getExtensionVersion()}`;
  syncUpdateNotice();
}

/** Only the answer from GitHub is cached: what is installed can change at any time. */
async function latestRelease() {
  const cached = await getCachedUpdateResult();
  if (cached) return cached;
  const latest = await fetchLatestRelease();
  await setCachedUpdateResult(latest);
  return latest;
}

/** Shows the one update that matters, if any. Runs again when the app is found later. */
async function syncUpdateNotice() {
  const [, suiteVersion, onDisk, selfManaged] = await Promise.all([
    checkGuiAvailable(), getSuiteVersion(), getVersionOnDisk(), isSelfManaged()
  ]);
  const known = { app: linkedApp, suiteVersion, running: getExtensionVersion(), onDisk, selfManaged };
  let notice = updateNotice({ ...known, latest: null });
  // Files that are already here need no answer from GitHub, which can take seconds.
  if (notice?.kind !== 'reload') notice = updateNotice({ ...known, latest: await latestRelease() });
  const link = document.getElementById('ext-update-badge');
  const button = document.getElementById('ext-update-action');
  link.hidden = notice?.kind !== 'app';
  button.hidden = !notice || notice.kind === 'app';
  document.getElementById('update-bar').hidden = !notice;
  if (!notice) return;

  if (notice.kind === 'app') {
    link.textContent = `N_m3u8DL-RE GUI ${notice.version} available`;
    link.append(icon('external', 11));
    link.href = notice.url;
    if (linkedApp?.version) link.title = 'To install it, open the app and choose Settings, then Updates.';
  } else if (notice.kind === 'reload') {
    button.textContent = `Finish update to ${notice.version}`;
    button.prepend(icon('refresh', 11));
    button.onclick = reloadExtension;
  } else {
    button.textContent = `Extension ${notice.version} is in the app folder`;
    button.onclick = () => showToast('On the extensions page choose Load unpacked, then the extension-chrome folder next to N_m3u8DL_RE_GUI.exe.', {
      actionLabel: 'Open page',
      onAction: () => chrome.tabs.create({ url: 'chrome://extensions' })
    });
  }
}

/** The files are updated already; a reload makes the browser run them. It also empties the stream list. */
async function reloadExtension() {
  if ((await getRecentStreams()).length === 0) return chrome.runtime.reload();
  showToast('Reloading the extension clears the stream list.', {
    actionLabel: 'Reload',
    onAction: () => chrome.runtime.reload()
  });
}

document.addEventListener('DOMContentLoaded', init);
