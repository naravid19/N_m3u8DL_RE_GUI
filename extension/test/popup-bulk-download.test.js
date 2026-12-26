import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import {
  allocateSaveNames,
  sanitizeSaveName,
  resolveStreamTabFallback,
  withTabTitles,
  orderStreamsForBulk,
  buildStreamCurl,
  getBulkButtonState,
  getBulkWarningParts,
  createBulkDownloadController
} from '../lib/bulk-download.js';

const popupHtml = readFileSync(new URL('../popup/popup.html', import.meta.url), 'utf8');

function stream(overrides = {}) {
  return {
    url: 'https://cdn.example.com/live/master.m3u8',
    kind: 'HLS',
    confidence: 'high',
    timestamp: 1000,
    referer: 'https://site.example.com/watch/1',
    origin: 'https://site.example.com',
    userAgent: 'TestAgent/1.0',
    cookie: 'sid=captured',
    pageUrl: 'https://site.example.com/watch/1',
    pageTitle: 'Episode',
    tabId: 10,
    ...overrides
  };
}

// --- 1. Unique save names ---

test('allocateSaveNames deduplicates shared titles case-insensitively and preserves unique or untitled entries', () => {
  assert.deepEqual(
    allocateSaveNames(['Movie', 'movie', 'MOVIE', 'Unique', '', '   ', '###']),
    ['Movie', 'movie (2)', 'MOVIE (3)', 'Unique', '', '', '']
  );
});

test('allocateSaveNames pre-reserves existing numbered titles so suffixes never collide', () => {
  assert.deepEqual(
    allocateSaveNames(['Movie', 'Movie', 'Movie (2)']),
    ['Movie', 'Movie (3)', 'Movie (2)']
  );
  assert.deepEqual(
    allocateSaveNames(['Movie', 'Movie (2)', 'Movie (2)', 'Movie']),
    ['Movie', 'Movie (2)', 'Movie (2) (2)', 'Movie (3)']
  );
  assert.deepEqual(
    allocateSaveNames(['Show: Ep/1', 'Show Ep 1', 'Show Ep 1 (2)']),
    ['Show Ep 1', 'Show Ep 1 (3)', 'Show Ep 1 (2)']
  );
});

// --- 2. Tab-scoped title/URL fallback (All Recent safety) ---

test('cross-tab or tabless streams never inherit activeTabTitle or activeTabUrl', async () => {
  const activeTab = {
    activeTabId: 10,
    activeTabTitle: 'Active Tab Title',
    activeTabUrl: 'https://active.example.com/watch'
  };

  // Different tab with missing pageTitle and pageUrl -> no leak
  const otherTabItem = stream({
    url: 'https://cdn.example.com/other/master.m3u8',
    tabId: 22,
    pageTitle: null,
    pageUrl: null
  });
  assert.deepEqual(resolveStreamTabFallback(otherTabItem, activeTab), {
    pageTitle: '',
    pageUrl: null
  });

  // Nullish tabId -> no leak even if activeTabId is set or null
  assert.deepEqual(
    resolveStreamTabFallback(stream({ tabId: null, pageTitle: '', pageUrl: null }), activeTab),
    { pageTitle: '', pageUrl: null }
  );
  assert.deepEqual(
    resolveStreamTabFallback(stream({ tabId: undefined, pageTitle: '', pageUrl: null }), {
      activeTabId: null,
      activeTabTitle: 'Leaky',
      activeTabUrl: 'https://leaky.example.com'
    }),
    { pageTitle: '', pageUrl: null }
  );

  // Same tab inherits fallback title and URL
  const sameTabItem = stream({ tabId: 10, pageTitle: null, pageUrl: null });
  assert.deepEqual(resolveStreamTabFallback(sameTabItem, activeTab), {
    pageTitle: 'Active Tab Title',
    pageUrl: 'https://active.example.com/watch'
  });

  // An untitled stream of an earlier page of this tab -> the title now on the tab is not its own
  assert.equal(resolveStreamTabFallback({ ...sameTabItem, pageTitle: '' }, activeTab).pageTitle, '');

  // Verify buildStreamCurl never passes activeTabUrl to getMergedCookies or # nre-page-url for another tab
  const cookieCalls = [];
  const curlOther = await buildStreamCurl(otherTabItem, {
    ...activeTab,
    delAfterDone: true,
    getMergedCookies: async (u, pageUrl, c) => {
      cookieCalls.push({ u, pageUrl, c });
      return c || '';
    }
  });
  assert.deepEqual(cookieCalls, [{ u: otherTabItem.url, pageUrl: null, c: 'sid=captured' }]);
  assert.doesNotMatch(curlOther, /Active Tab Title/);
  assert.doesNotMatch(curlOther, /active\.example\.com/);
  assert.doesNotMatch(curlOther, /# nre-save-name:/);
  assert.doesNotMatch(curlOther, /# nre-page-url:/);
});

// --- 3. #btn-bulk-download markup, visibility & #bulk-warning copy ---

test('popup.html places #btn-bulk-download inside #bulk-actions hidden by default with accessible markup', () => {
  const actionsMatch = popupHtml.match(/<div[^>]*\bid="bulk-actions"[^>]*>([\s\S]*?)<\/div>/);
  assert.ok(actionsMatch, '#bulk-actions container missing in popup.html');
  const btnMatch = actionsMatch[1].match(/<button[^>]*\bid="btn-bulk-download"[^>]*>[\s\S]*?<\/button>/);
  assert.ok(btnMatch, '#btn-bulk-download missing inside #bulk-actions');
  const btn = btnMatch[0];
  assert.match(btn, /\btype="button"/);
  assert.match(btn, /\baria-label="[^"]+"/);
  assert.match(btn, /\bhidden\b/);
  assert.match(btn, /\bclass="[^"]*\bbtn\b[^"]*\bbtn-sm\b[^"]*"/);
  assert.match(btn, /data-icon="download"/);
  assert.doesNotMatch(btn, /\bstyle="/);
});

test('#btn-bulk-download stays hidden whenever guiAvailable !== true and disables when empty or busy', () => {
  assert.deepEqual(getBulkButtonState({ guiAvailable: null, selectedCount: 2, busy: false }), {
    visible: false,
    disabled: true
  });
  assert.deepEqual(getBulkButtonState({ guiAvailable: false, selectedCount: 2, busy: false }), {
    visible: false,
    disabled: true
  });
  assert.deepEqual(getBulkButtonState({ guiAvailable: true, selectedCount: 0, busy: false }), {
    visible: true,
    disabled: true
  });
  assert.deepEqual(getBulkButtonState({ guiAvailable: true, selectedCount: 2, busy: true }), {
    visible: true,
    disabled: true
  });
  assert.deepEqual(getBulkButtonState({ guiAvailable: true, selectedCount: 2, busy: false }), {
    visible: true,
    disabled: false
  });
});

test('#bulk-warning blames the list only, and never points at a hidden Download selected', () => {
  const mismatch = { mismatched: true, primaryOrigin: 'https://a.example.com', offCount: 1 };

  for (const state of [null, false]) {
    const parts = getBulkWarningParts(mismatch, 2, state);
    assert.ok(parts);
    const fullText = `${parts.strong}${parts.rest}`;
    assert.match(fullText, /Copy one site at a time\./);
    assert.doesNotMatch(fullText, /Download selected/);
  }

  const onlineParts = getBulkWarningParts(mismatch, 2, true);
  assert.ok(onlineParts);
  // Each stream goes to the app with its own headers, so a mixed selection downloads fine.
  assert.match(onlineParts.strong, /^1 of 2 selected is from another site\.$/);
  assert.match(onlineParts.rest, /Copy as list .*Use Download selected instead\./);
  assert.equal(getBulkWarningParts({ mismatched: false, offCount: 0 }, 2, false), null);
});

// --- 4. Unavailable host handling & non-unavailable failures ---

test('unavailable on 1st item stops immediately, flips guiAvailable, runs renderStreams and syncGuiBanner at sent=0, preserves selection, and uses banner-aligned toast', async () => {
  const items = [
    stream({ url: 'https://cdn.example.com/1.m3u8', pageTitle: 'Ep 1', timestamp: 300 }),
    stream({ url: 'https://cdn.example.com/2.m3u8', pageTitle: 'Ep 2', timestamp: 200 }),
    stream({ url: 'https://cdn.example.com/3.m3u8', pageTitle: 'Ep 3', timestamp: 100 })
  ];
  const selectedUrls = new Set(items.map((s) => s.url));
  let guiAvailable = true;
  let renderCalls = 0;
  let bannerCalls = 0;
  const sentPayloads = [];
  const toasts = [];

  const controller = createBulkDownloadController({
    loadStreams: async () => ({ streams: items }),
    selectedUrls,
    getGuiAvailable: () => guiAvailable,
    setGuiAvailable: (v) => { guiAvailable = v; },
    getMergedCookies: async (_u, _p, c) => c || '',
    sendToGui: async (payload) => {
      sentPayloads.push(payload);
      return { ok: false, reason: 'unavailable' };
    },
    renderStreams: async () => { renderCalls++; },
    syncGuiBanner: async () => { bannerCalls++; },
    showToast: (msg, opts) => { toasts.push({ msg, opts }); }
  });

  const outcome = await controller.downloadSelected();

  assert.equal(outcome.sent, 0);
  assert.equal(outcome.unsent, 3);
  assert.equal(sentPayloads.length, 1, 'must stop immediately on first unavailable response');
  assert.equal(guiAvailable, false);
  assert.equal(renderCalls, 1);
  assert.equal(bannerCalls, 1);
  assert.deepEqual([...selectedUrls], items.map((s) => s.url));

  assert.equal(toasts.length, 1);
  assert.equal(toasts[0].opts?.tone, 'notice');
  assert.match(toasts[0].msg, /\b3\b/);
  assert.match(toasts[0].msg, /app not found/i);
  assert.doesNotMatch(toasts[0].msg, /not running/i);
  assert.doesNotMatch(toasts[0].msg, /start .* try again/i);
});

test('unavailable on Nth item stops immediately, clears only sentUrls, preserves unsent selection, and reports full unsent count', async () => {
  const items = [
    stream({ url: 'https://cdn.example.com/1.m3u8', pageTitle: 'Show', timestamp: 300 }),
    stream({ url: 'https://cdn.example.com/2.m3u8', pageTitle: 'Show', timestamp: 200 }),
    stream({ url: 'https://cdn.example.com/3.m3u8', pageTitle: 'Show', timestamp: 100 })
  ];
  const selectedUrls = new Set(items.map((s) => s.url));
  let guiAvailable = true;
  let renderCalls = 0;
  let bannerCalls = 0;
  const sentPayloads = [];
  const toasts = [];

  const controller = createBulkDownloadController({
    loadStreams: async () => ({ streams: items }),
    selectedUrls,
    getGuiAvailable: () => guiAvailable,
    setGuiAvailable: (v) => { guiAvailable = v; },
    getMergedCookies: async (_u, _p, c) => c || '',
    sendToGui: async (payload) => {
      sentPayloads.push(payload);
      return sentPayloads.length === 1 ? { ok: true } : { ok: false, reason: 'unavailable' };
    },
    renderStreams: async () => { renderCalls++; },
    syncGuiBanner: async () => { bannerCalls++; },
    showToast: (msg, opts) => { toasts.push({ msg, opts }); }
  });

  const outcome = await controller.downloadSelected();

  assert.equal(outcome.sent, 1);
  assert.equal(outcome.unsent, 2);
  assert.equal(sentPayloads.length, 2, 'must stop immediately when item 2 returns unavailable');
  assert.equal(guiAvailable, false);
  assert.equal(renderCalls, 1);
  assert.equal(bannerCalls, 1);
  assert.deepEqual([...selectedUrls], ['https://cdn.example.com/2.m3u8', 'https://cdn.example.com/3.m3u8']);

  assert.equal(toasts.length, 1);
  assert.equal(toasts[0].opts?.tone, 'notice');
  assert.match(toasts[0].msg, /\b2 not sent\b/);
  assert.match(toasts[0].msg, /app not found/i);
  assert.doesNotMatch(toasts[0].msg, /not running/i);
  assert.doesNotMatch(toasts[0].msg, /start .* try again/i);
});

test('non-unavailable send failures clear only sentUrls, keep guiAvailable true, and report accurate unsent count', async () => {
  const items = [
    stream({ url: 'https://cdn.example.com/1.m3u8', pageTitle: 'A', timestamp: 300 }),
    stream({ url: 'https://cdn.example.com/2.m3u8', pageTitle: 'B', timestamp: 200 }),
    stream({ url: 'https://cdn.example.com/3.m3u8', pageTitle: 'C', timestamp: 100 })
  ];
  const selectedUrls = new Set(items.map((s) => s.url));
  let guiAvailable = true;
  let renderCalls = 0;
  let bannerCalls = 0;
  const toasts = [];
  let idx = 0;

  const controller = createBulkDownloadController({
    loadStreams: async () => ({ streams: items }),
    selectedUrls,
    getGuiAvailable: () => guiAvailable,
    setGuiAvailable: (v) => { guiAvailable = v; },
    getMergedCookies: async (_u, _p, c) => c || '',
    sendToGui: async () => {
      idx++;
      return idx === 2 ? { ok: false, reason: 'rejected' } : { ok: true };
    },
    renderStreams: async () => { renderCalls++; },
    syncGuiBanner: async () => { bannerCalls++; },
    showToast: (msg, opts) => { toasts.push({ msg, opts }); }
  });

  const outcome = await controller.downloadSelected();

  assert.equal(outcome.sent, 2);
  assert.equal(outcome.unsent, 1);
  assert.equal(guiAvailable, true);
  assert.equal(renderCalls, 1);
  assert.equal(bannerCalls, 0);
  assert.deepEqual([...selectedUrls], ['https://cdn.example.com/2.m3u8']);
  assert.equal(toasts.length, 1);
  assert.equal(toasts[0].opts?.tone, 'notice');
  assert.match(toasts[0].msg, /Sent 2 of 3/);
  assert.match(toasts[0].msg, /1 not sent/);
  assert.match(toasts[0].msg, /rejected/);
});

// --- 5. Filtering, headers, ordering & single-flight concurrency ---

test('bulk download sends only filtered selected streams in rank order with per-stream headers and unique save names', async () => {
  const sMediaHigh = stream({
    url: 'https://cdn.example.com/video.mp4',
    kind: 'Media',
    confidence: 'high',
    timestamp: 5000,
    pageTitle: 'Movie'
  });
  const sHlsOlder = stream({
    url: 'https://cdn.example.com/alpha/master.m3u8',
    kind: 'HLS',
    confidence: 'high',
    timestamp: 1000,
    referer: 'https://a.example.com/p1',
    origin: 'https://a.example.com',
    userAgent: 'AgentA',
    cookie: 'ck=a',
    pageUrl: 'https://a.example.com/p1',
    pageTitle: 'Movie'
  });
  const sHlsNewer = stream({
    url: 'https://cdn.example.com/beta/master.m3u8',
    kind: 'HLS',
    confidence: 'high',
    timestamp: 2000,
    referer: 'https://b.example.com/p2',
    origin: 'https://b.example.com',
    userAgent: 'AgentB',
    cookie: 'ck=b',
    pageUrl: 'https://b.example.com/p2',
    pageTitle: 'Movie'
  });
  const sUnselected = stream({
    url: 'https://cdn.example.com/gamma/master.m3u8',
    kind: 'HLS',
    confidence: 'high',
    timestamp: 9000,
    pageTitle: 'Movie'
  });

  const selectedUrls = new Set([sMediaHigh.url, sHlsOlder.url, sHlsNewer.url]);
  const sentPayloads = [];
  const toasts = [];

  const controller = createBulkDownloadController({
    loadStreams: async () => ({ streams: [sMediaHigh, sHlsOlder, sHlsNewer, sUnselected] }),
    selectedUrls,
    getFilterQuery: () => 'hls',
    getDelAfterDone: () => false,
    getGuiAvailable: () => true,
    getMergedCookies: async (_u, pageUrl, captured) => `${captured}; store=${new URL(pageUrl).hostname}`,
    sendToGui: async (payload) => {
      sentPayloads.push(payload);
      return { ok: true };
    },
    showToast: (msg, opts) => { toasts.push({ msg, opts }); }
  });

  const outcome = await controller.downloadSelected();

  assert.equal(outcome.sent, 2);
  assert.equal(sentPayloads.length, 2);

  // Ranked order: newer HLS first, then older HLS; Media filtered out; unselected skipped
  assert.ok(sentPayloads[0].startsWith("curl 'https://cdn.example.com/beta/master.m3u8'"));
  assert.match(sentPayloads[0], /-H 'Referer: https:\/\/b\.example\.com\/p2'/);
  assert.match(sentPayloads[0], /-H 'Origin: https:\/\/b\.example\.com'/);
  assert.match(sentPayloads[0], /-H 'User-Agent: AgentB'/);
  assert.match(sentPayloads[0], /-H 'Cookie: ck=b; store=b\.example\.com'/);
  assert.match(sentPayloads[0], /# nre-page-url: https:\/\/b\.example\.com\/p2/);
  assert.match(sentPayloads[0], /# nre-save-name: Movie\b/);
  assert.match(sentPayloads[0], /# nre-del-after-done: 0/);

  assert.ok(sentPayloads[1].startsWith("curl 'https://cdn.example.com/alpha/master.m3u8'"));
  assert.match(sentPayloads[1], /-H 'Referer: https:\/\/a\.example\.com\/p1'/);
  assert.match(sentPayloads[1], /-H 'Origin: https:\/\/a\.example\.com'/);
  assert.match(sentPayloads[1], /-H 'User-Agent: AgentA'/);
  assert.match(sentPayloads[1], /-H 'Cookie: ck=a; store=a\.example\.com'/);
  assert.match(sentPayloads[1], /# nre-save-name: Movie \(2\)/);

  // Filtered-out selected item stays in selectedUrls; sent items are removed
  assert.deepEqual([...selectedUrls], [sMediaHigh.url]);
  assert.equal(toasts.length, 1);
  assert.equal(toasts[0].opts, undefined);
});

test('overlapping clicks are ignored from tick 0 before loadStreams resolves', async () => {
  let releaseLoad;
  let loadCalls = 0;
  const busyStates = [];
  const sentUrls = [];
  const item = stream({ url: 'https://cdn.example.com/one.m3u8', pageTitle: 'One' });
  const selectedUrls = new Set([item.url]);

  const controller = createBulkDownloadController({
    loadStreams: () => {
      loadCalls++;
      return new Promise((resolve) => {
        releaseLoad = () => resolve({ streams: [item] });
      });
    },
    selectedUrls,
    getGuiAvailable: () => true,
    getMergedCookies: async () => '',
    sendToGui: async (payload) => {
      sentUrls.push(payload);
      return { ok: true };
    },
    setBusy: (b) => { busyStates.push(b); }
  });

  const firstRun = controller.downloadSelected();
  // Synchronous tick 0: busy must already be locked before loadStreams resolves
  assert.equal(controller.isBusy(), true);
  assert.deepEqual(busyStates, [true]);

  const secondOutcome = await controller.downloadSelected();
  assert.equal(secondOutcome.started, false);
  assert.equal(secondOutcome.reason, 'busy');
  assert.equal(loadCalls, 1);

  releaseLoad();
  const firstOutcome = await firstRun;
  assert.equal(firstOutcome.started, true);
  assert.equal(firstOutcome.sent, 1);
  assert.equal(sentUrls.length, 1);
  assert.equal(controller.isBusy(), false);
  assert.deepEqual(busyStates, [true, false]);
});

// --- 6. Interrogate regression guards ---

test('orderStreamsForBulk preserves All Recent origin group order even when a group leader is unselected', async () => {
  const aTop = stream({
    url: 'https://cdn.example.com/a-top.m3u8',
    timestamp: 9000,
    referer: 'https://a.example.com/1',
    pageUrl: 'https://a.example.com/1',
    pageTitle: 'Unselected Leader'
  });
  const aBot = stream({
    url: 'https://cdn.example.com/a-bot.m3u8',
    timestamp: 1000,
    referer: 'https://a.example.com/2',
    pageUrl: 'https://a.example.com/2',
    pageTitle: 'Movie'
  });
  const bMid = stream({
    url: 'https://cdn.example.com/b-mid.m3u8',
    timestamp: 5000,
    referer: 'https://b.example.com/1',
    pageUrl: 'https://b.example.com/1',
    pageTitle: 'Movie'
  });

  const selectedUrls = new Set([aBot.url, bMid.url]);
  const ordered = orderStreamsForBulk([aTop, aBot, bMid], {
    filterQuery: '',
    currentView: 'all',
    selectedUrls
  });
  assert.deepEqual(ordered.map((s) => s.url), [aBot.url, bMid.url]);

  const sentPayloads = [];
  const controller = createBulkDownloadController({
    loadStreams: async () => ({ streams: [aTop, aBot, bMid] }),
    selectedUrls,
    getCurrentView: () => 'all',
    getGuiAvailable: () => true,
    getMergedCookies: async (_u, _p, c) => c || '',
    sendToGui: async (payload) => {
      sentPayloads.push(payload);
      return { ok: true };
    }
  });

  const outcome = await controller.downloadSelected();
  assert.equal(outcome.sent, 2);
  assert.ok(sentPayloads[0].startsWith(`curl '${aBot.url}'`));
  assert.match(sentPayloads[0], /# nre-save-name: Movie\r?\n|# nre-save-name: Movie$/);
  assert.ok(sentPayloads[1].startsWith(`curl '${bMid.url}'`));
  assert.match(sentPayloads[1], /# nre-save-name: Movie \(2\)/);
});

test('orderStreamsForBulk treats whitespace-only filterQuery as empty when grouping All Recent', () => {
  const a1 = stream({
    url: 'https://cdn.example.com/a1.m3u8',
    timestamp: 9000,
    referer: 'https://a.example.com/1'
  });
  const b1 = stream({
    url: 'https://cdn.example.com/b1.m3u8',
    timestamp: 5000,
    referer: 'https://b.example.com/1'
  });
  const a2 = stream({
    url: 'https://cdn.example.com/a2.m3u8',
    timestamp: 1000,
    referer: 'https://a.example.com/2'
  });

  const ordered = orderStreamsForBulk([a1, b1, a2], {
    filterQuery: '   ',
    currentView: 'all',
    selectedUrls: new Set([a1.url, b1.url, a2.url])
  });
  assert.deepEqual(ordered.map((s) => s.url), [a1.url, a2.url, b1.url]);
});

test('createBulkDownloadController restores unsent queued items if selectedUrls is mutated mid-flight before unavailable', async () => {
  const s1 = stream({ url: 'https://cdn.example.com/1.m3u8', pageTitle: 'Ep 1', timestamp: 200 });
  const s2 = stream({ url: 'https://cdn.example.com/2.m3u8', pageTitle: 'Ep 2', timestamp: 100 });
  const selectedUrls = new Set([s1.url, s2.url]);
  let sendCount = 0;

  const controller = createBulkDownloadController({
    loadStreams: async () => ({ streams: [s1, s2] }),
    selectedUrls,
    getGuiAvailable: () => true,
    getMergedCookies: async (_u, _p, c) => c || '',
    sendToGui: async () => {
      sendCount++;
      if (sendCount === 1) {
        // Simulate external reconciliation clearing selectedUrls while item 1 was in flight
        selectedUrls.clear();
        return { ok: true };
      }
      return { ok: false, reason: 'unavailable' };
    }
  });

  const outcome = await controller.downloadSelected();
  assert.equal(outcome.sent, 1);
  assert.equal(outcome.unsent, 1);
  assert.deepEqual([...selectedUrls], [s2.url]);
});

test('createBulkDownloadController releases busy and invokes setBusy(false) before post-flight renderStreams across all outcomes', async () => {
  for (const mode of ['success', 'partial', 'unavailable', 'empty']) {
    const events = [];
    const s1 = stream({ url: 'https://cdn.example.com/1.m3u8', timestamp: 200 });
    const s2 = stream({ url: 'https://cdn.example.com/2.m3u8', timestamp: 100 });
    const selectedUrls = new Set(mode === 'empty' ? ['https://cdn.example.com/off-tab.m3u8'] : [s1.url, s2.url]);
    let sendCount = 0;
    let controller;

    controller = createBulkDownloadController({
      loadStreams: async () => ({ streams: [s1, s2] }),
      selectedUrls,
      getGuiAvailable: () => true,
      getMergedCookies: async (_u, _p, c) => c || '',
      sendToGui: async () => {
        sendCount++;
        if (mode === 'partial' && sendCount === 2) return { ok: false, reason: 'rejected' };
        if (mode === 'unavailable' && sendCount === 2) return { ok: false, reason: 'unavailable' };
        return { ok: true };
      },
      setBusy: (b) => {
        events.push(`setBusy:${b}:isBusy=${controller.isBusy()}`);
      },
      renderStreams: async () => {
        events.push(`render:isBusy=${controller.isBusy()}`);
      }
    });

    await controller.downloadSelected();
    assert.deepEqual(
      events,
      ['setBusy:true:isBusy=true', 'setBusy:false:isBusy=false', 'render:isBusy=false'],
      `Expected busy=false and setBusy(false) before post-flight renderStreams for mode=${mode}`
    );
  }
});

// --- Copy as list follows the same selection as the bulk bar and Download selected ---

test('Copy as list copies only the selected streams the filter shows, the same set Download selected sends', () => {
  // updateBulkBar() keeps off-view and filtered selections remembered, so selectedUrls
  // can hold streams the filter hides. The bar counts only visible selections, so
  // Copy must not copy the hidden ones.
  const shown = stream({ url: 'https://cdn.example.com/foo/master.m3u8' });
  const hidden = stream({ url: 'https://cdn.example.com/bar/master.m3u8' });
  const selectedUrls = new Set([shown.url, hidden.url]);
  const picked = orderStreamsForBulk([shown, hidden], { filterQuery: 'foo', currentView: 'current', selectedUrls });
  assert.deepEqual(picked.map((s) => s.url), [shown.url]);

  // popup.js needs a live DOM, so check its wiring by reading the source (see popup-cta.test.js).
  const popupJs = readFileSync(new URL('../popup/popup.js', import.meta.url), 'utf8');
  const start = popupJs.indexOf("btnBulkCopy.addEventListener('click'");
  assert.notEqual(start, -1, 'Copy as list click handler is gone from popup.js');
  const handler = popupJs.slice(start, popupJs.indexOf('\n  });', start));
  assert.match(
    handler,
    /orderStreamsForBulk\(data\.streams, \{ filterQuery, currentView, selectedUrls \}\)/,
    'Copy as list must pick streams with orderStreamsForBulk, as Download selected does'
  );
});

test('sanitizeSaveName drops trailing dots and spaces, so a dot-only title gives no save name', () => {
  // Windows ignores trailing dots and spaces: "tmp\..." is the Temp Dir itself.
  assert.equal(sanitizeSaveName('...'), '');
  assert.equal(sanitizeSaveName(' . . '), '');
  assert.equal(sanitizeSaveName('Movie. . '), 'Movie');
  assert.equal(sanitizeSaveName('.hidden name'), '.hidden name');
});

test('Download selected builds every payload first and hands them over as one batch', async () => {
  // The popup closes as soon as the user clicks away. A send loop that lived in the popup
  // died with it, so the whole selection now goes to the background worker in one message.
  const items = [
    { url: 'https://cdn.example.com/a.m3u8', pageTitle: 'A', capturedAt: 3 },
    { url: 'https://cdn.example.com/b.m3u8', pageTitle: 'B', capturedAt: 2 },
    { url: 'https://cdn.example.com/c.m3u8', pageTitle: 'C', capturedAt: 1 }
  ];
  const selectedUrls = new Set(items.map((s) => s.url));
  const batches = [];
  const controller = createBulkDownloadController({
    loadStreams: async () => ({ streams: items }),
    selectedUrls,
    buildCurl: async (item) => {
      if (item.url.endsWith('b.m3u8')) throw new Error('cookie lookup failed');
      return `curl ${item.url}`;
    },
    sendToGui: async () => { throw new Error('the popup must not send one by one'); },
    sendBatch: async (payloads) => {
      batches.push(payloads);
      return payloads.map(() => ({ ok: true }));
    }
  });

  const outcome = await controller.downloadSelected();

  assert.equal(batches.length, 1);
  assert.equal(batches[0].length, 2);
  assert.equal(outcome.sent, 2);
  assert.equal(outcome.unsent, 1);
  assert.deepEqual([...selectedUrls], ['https://cdn.example.com/b.m3u8']);
});

test('the popup sends its batch through the background worker', () => {
  const popup = readFileSync(new URL('../popup/popup.js', import.meta.url), 'utf8');
  assert.match(popup, /sendBatch: \(payloads\) => chrome\.runtime\.sendMessage\(\{ type: 'NRE_SEND_BATCH', payloads \}\)/);
});

test('a batch the worker refuses reports the worker reason, not a generic rejection', async () => {
  const items = [{ url: 'https://cdn.example.com/a.m3u8', pageTitle: 'A', capturedAt: 1 }];
  const selectedUrls = new Set(items.map((s) => s.url));
  const toasts = [];
  for (const [reply, expected] of [[{ ok: false, reason: 'forbidden' }, 'forbidden'], [undefined, 'no response']]) {
    selectedUrls.add(items[0].url);
    const controller = createBulkDownloadController({
      loadStreams: async () => ({ streams: items }),
      selectedUrls,
      buildCurl: async (item) => `curl ${item.url}`,
      sendBatch: async () => reply,
      showToast: (msg) => toasts.push(msg)
    });
    const outcome = await controller.downloadSelected();
    assert.equal(outcome.unsent, 1);
    assert.equal(outcome.reason, expected);
  }
});

test('a stream of another tab takes the title of the tab while it shows the same page', () => {
  // The network listener stores such a stream without a title, so the app named the file by time.
  const page = 'https://example.com/watch/1';
  const item = { url: 'https://cdn.example.com/a.m3u8', tabId: 7, pageUrl: page, pageTitle: null };
  const title = (tab, extra = {}) => withTabTitles([{ ...item, ...extra }], [tab])[0].pageTitle;

  assert.equal(title({ id: 7, url: page, title: 'Movie A' }), 'Movie A');
  assert.equal(title({ id: 7, url: 'https://example.com/watch/2', title: 'Movie B' }), null);
  assert.equal(title({ id: 8, url: page, title: 'Movie C' }), null);
  assert.equal(title({ id: 7, url: page, title: 'Movie A' }, { pageTitle: 'From the page' }), 'From the page');
});
