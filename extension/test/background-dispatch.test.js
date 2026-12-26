import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { installFakeChrome } from './helpers/fake-chrome.js';

const background = readFileSync(new URL('../background.js', import.meta.url), 'utf8');

// background.js runs as a service worker and touches chrome.* at module scope,
// so it cannot be imported here. This is the same source-read guard style the
// repo already uses for files it cannot load (platform-compat, design-system).
test('the content-script detection dispatch cannot be reached by a prototype key', () => {
  // Any page can reach this dispatch: it posts
  //   { source: 'NRE_DEEP_DETECTOR', payload: { type: <anything>, url } }
  // to its own window, content.js accepts it (event.source === window is true
  // for a page posting to itself) and forwards payload verbatim via
  // chrome.runtime.sendMessage.
  //
  // With a plain object, DETECTION_SOURCES['constructor'] -- and __proto__,
  // toString, valueOf, hasOwnProperty -- all resolve to Object.prototype
  // members and are TRUTHY, so the page enters a branch meant only for the two
  // real detection messages. A Map has no prototype chain to walk into.
  assert.match(
    background,
    /const DETECTION_SOURCES = new Map\(/,
    'DETECTION_SOURCES must be a Map: a plain object lets a page reach this branch with a key like "constructor"'
  );
  assert.doesNotMatch(
    background,
    /DETECTION_SOURCES\s*\[/,
    'DETECTION_SOURCES must not be indexed with brackets -- that is the prototype-reachable lookup this guard exists to prevent'
  );
});

test('queued detections are flushed when the worker is about to be suspended', () => {
  // Media and Audio detections wait in memory for up to 1.5 s before reaching storage,
  // and nothing in flight keeps an MV3 worker alive, so a suspend in that gap dropped
  // them. onSuspend is the last point they can still be written.
  assert.match(background, /chrome\.runtime\.onSuspend\??\.addListener\(flushPending\)/);
});

async function loadBackgroundListener(sent) {
  const previousChrome = globalThis.chrome;
  let listener = null;
  globalThis.chrome = {
    webRequest: { onSendHeaders: { addListener() {} }, onHeadersReceived: { addListener() {} } },
    runtime: {
      id: 'ext-id',
      getURL: (p) => `chrome-extension://ext-id/${p}`,
      lastError: undefined,
      sendNativeMessage(_host, message, callback) { sent.push(message.payload); callback({ ok: true }); },
      onMessage: { addListener(fn) { listener = fn; } },
      onInstalled: { addListener() {} },
      onSuspend: { addListener() {} }
    },
    tabs: { onRemoved: { addListener() {} }, onUpdated: { addListener() {} } },
    storage: { onChanged: { addListener() {} }, local: { remove() {}, get(_k, cb) { cb({}); } } },
    action: { setBadgeBackgroundColor() {}, setBadgeText() {} }
  };
  await import(`../background.js?send-batch=${Math.random()}`);
  return { listener, restore: () => { globalThis.chrome = previousChrome; } };
}

test('the popup batch send runs in the worker, so closing the popup does not stop it', async () => {
  const sent = [];
  const { listener, restore } = await loadBackgroundListener(sent);
  try {
    const response = await new Promise((resolve) => {
      const keepOpen = listener(
        { type: 'NRE_SEND_BATCH', payloads: ['curl a', 'curl b'] },
        { id: 'ext-id', url: 'chrome-extension://ext-id/popup/popup.html' },
        resolve
      );
      assert.equal(keepOpen, true);
    });
    assert.deepEqual(sent, ['curl a', 'curl b']);
    assert.deepEqual(response, [{ ok: true }, { ok: true }]);
  } finally {
    restore();
  }
});

test('a web page cannot queue GUI downloads through the batch send', async () => {
  // content.js relays page messages with chrome.runtime.sendMessage, so they arrive
  // with this extension's id. Only the tab on the sender tells them apart.
  const sent = [];
  const { listener, restore } = await loadBackgroundListener(sent);
  try {
    let response;
    listener(
      { type: 'NRE_SEND_BATCH', payloads: ['curl evil'] },
      { id: 'ext-id', url: 'https://site.example.com/', tab: { id: 7, url: 'https://site.example.com/' } },
      (r) => { response = r; }
    );
    await new Promise((r) => setTimeout(r, 10));
    assert.deepEqual(sent, []);
    assert.equal(response?.ok, false);
  } finally {
    restore();
  }
});

/** A worker over storage that outlives it, the way Chrome stops and starts one. */
function browserWithTab() {
  const previousChrome = globalThis.chrome;
  const fake = installFakeChrome();
  const on = {};
  const openTabs = [];
  const event = (name) => ({ addListener(fn) { on[name] = fn; } });
  globalThis.chrome = {
    ...globalThis.chrome,
    storage: { ...globalThis.chrome.storage, onChanged: event('changed') },
    webRequest: { onSendHeaders: event('send'), onHeadersReceived: event('received') },
    runtime: { ...globalThis.chrome.runtime, id: 'ext-id', onMessage: event('message'), onInstalled: event('installed'), onSuspend: event('suspend') },
    tabs: { onRemoved: event('removed'), onUpdated: event('updated'), query: async () => openTabs },
    action: { setBadgeBackgroundColor() {}, setBadgeText() {} }
  };
  return {
    openTabs,
    receiveFromWorker: (url, initiator, referer, incognito) => {
      on.send({ url, requestId: url, tabId: -1, timeStamp: 1, requestHeaders: referer ? [{ name: 'Referer', value: referer }] : [] });
      on.received({ url, type: 'xmlhttprequest', tabId: -1, initiator, incognito, requestId: url, statusCode: 200, responseHeaders: [{ name: 'content-type', value: 'application/vnd.apple.mpegurl' }] });
    },
    startWorker: () => import(`../background.js?worker=${Math.random()}`),
    navigate: (url) => on.updated(7, { status: 'loading', url }),
    title: (title) => on.updated(7, { title }),
    close: () => on.removed(7),
    install: () => on.installed({ reason: 'update' }),
    receive: (url, mime, type = 'xmlhttprequest') => on.received({ url, type, tabId: 7, requestId: url, statusCode: 200, responseHeaders: [{ name: 'content-type', value: mime }] }),
    send: (url, timeStamp) => on.send({ url, requestId: url, tabId: 7, timeStamp, requestHeaders: [] }),
    answerPage: (url, timeStamp) => on.received({ url, type: 'main_frame', tabId: 7, requestId: url, statusCode: 200, timeStamp, responseHeaders: [{ name: 'content-type', value: 'text/html' }] }),
    report: (message) => on.message(message, { id: 'ext-id', tab: { id: 7, url: 'https://a.example.com/watch' } }, () => {}),
    list: async () => { await new Promise((r) => setTimeout(r, 1700)); return (fake.snapshot().tab_7 || []).map((s) => s.url); }, // Media waits up to 1.5 s
    stored: () => fake.snapshot(),
    restore: () => { globalThis.chrome = previousChrome; }
  };
}

test('leaving a site empties its list, also when the worker was stopped in between', async () => {
  const browser = browserWithTab();
  try {
    await browser.startWorker();
    browser.navigate('https://a.example.com/watch');
    browser.receive('https://cdn.example.com/a.m3u8', 'application/vnd.apple.mpegurl');
    assert.deepEqual(await browser.list(), ['https://cdn.example.com/a.m3u8']);

    await browser.startWorker();
    browser.receive('https://cdn.example.com/b.m3u8', 'application/vnd.apple.mpegurl');
    await browser.list();
    // The page address also tells the app where to look for the Cloudflare cookie.
    assert.equal(browser.stored().tab_7[0].pageUrl, 'https://a.example.com/watch');

    browser.navigate('https://b.example.com/');
    assert.deepEqual(await browser.list(), []);
  } finally {
    browser.restore();
  }
});

test('segments still waiting when the tab leaves do not turn up on the next site', async () => {
  const browser = browserWithTab();
  try {
    await browser.startWorker();
    browser.navigate('https://a.example.com/watch');
    browser.receive('https://cdn.example.com/a.mpd', 'application/dash+xml');
    browser.receive('https://cdn.example.com/a_1.m4v', 'video/mp4');
    browser.receive('https://cdn.example.com/a_2.m4v', 'video/mp4');
    browser.navigate('https://b.example.com/');
    assert.deepEqual(await browser.list(), []);
  } finally {
    browser.restore();
  }
});

test('an answer to the last site that comes after the tab left is not a stream of the next one', async () => {
  // The browser keeps the page that was left for a while, and its requests with it.
  const browser = browserWithTab();
  try {
    await browser.startWorker();
    browser.answerPage('https://a.example.com/watch', 1000);
    browser.navigate('https://a.example.com/watch');
    browser.send('https://cdn.example.com/a_1.m4a', 2000);
    browser.answerPage('https://b.example.com/', 3000);
    browser.navigate('https://b.example.com/');
    browser.send('https://cdn.example.com/b.mp3', 3100);
    browser.receive('https://cdn.example.com/a_1.m4a', 'audio/mp4');
    browser.receive('https://cdn.example.com/b.mp3', 'audio/mpeg');
    assert.deepEqual(await browser.list(), ['https://cdn.example.com/b.mp3']);
    assert.equal(browser.stored().recent_streams.length, 1);

    // Another page of the same site keeps the list, and what is still on the way to it.
    browser.send('https://cdn.example.com/b_2.mp3', 4000);
    browser.answerPage('https://b.example.com/next', 5000);
    browser.navigate('https://b.example.com/next');
    browser.receive('https://cdn.example.com/b_2.mp3', 'audio/mpeg');
    assert.equal((await browser.list()).length, 2);
  } finally {
    browser.restore();
  }
});

test('the stream of an ad does not hide the video file of the page', async () => {
  // Seen on a real page: the ad played HLS in a frame, and the .mp4 of the page left the list.
  const browser = browserWithTab();
  try {
    await browser.startWorker();
    browser.navigate('https://a.example.com/watch');
    browser.receive('https://a.example.com/movie.mp4', 'video/mp4', 'media');
    await browser.list();
    browser.receive('https://ads.example.com/ad.m3u8', 'application/vnd.apple.mpegurl');
    browser.receive('https://ads.example.com/ad_1.mp4', 'video/mp4');
    browser.receive('https://a.example.com/second.mp4', 'video/mp4', 'media');
    assert.deepEqual((await browser.list()).sort(), ['https://a.example.com/movie.mp4', 'https://a.example.com/second.mp4', 'https://ads.example.com/ad.m3u8']);
    assert.equal(browser.stored().recent_streams.length, 3);
  } finally {
    browser.restore();
  }
});

test('segments that a media element loads for its own HLS playlist are not videos', async () => {
  const browser = browserWithTab();
  try {
    await browser.startWorker();
    browser.navigate('https://a.example.com/watch');
    // The content script reports the address too, and may be first.
    browser.report({ type: 'MEDIA_ELEMENT_DETECTED', url: 'https://cdn.example.com/a.m3u8' });
    browser.receive('https://cdn.example.com/a.m3u8', 'application/vnd.apple.mpegurl', 'media');
    browser.receive('https://cdn.example.com/a_1.mp4', 'video/mp4', 'media');
    assert.deepEqual(await browser.list(), ['https://cdn.example.com/a.m3u8']);
  } finally {
    browser.restore();
  }
});

test('a cleared list stays empty while the page plays on, until the page loads again', async () => {
  const browser = browserWithTab();
  const { dismissMany } = await import('../lib/storage.js');
  try {
    await browser.startWorker();
    browser.navigate('https://a.example.com/watch');
    browser.receive('https://cdn.example.com/a.mpd', 'application/dash+xml');
    await browser.list();
    await dismissMany([{ url: 'https://cdn.example.com/a.mpd', tabId: 7 }]);
    browser.receive('https://cdn.example.com/a_3.m4v', 'video/mp4');
    assert.deepEqual(await browser.list(), []);

    browser.receive('https://a.example.com/watch', 'text/html', 'main_frame');
    browser.receive('https://cdn.example.com/movie.mp4', 'video/mp4');
    assert.deepEqual(await browser.list(), ['https://cdn.example.com/movie.mp4']);
  } finally {
    browser.restore();
  }
});

test('a stream loaded through the service worker of a page belongs to the tab of that page', async () => {
  // Such a request has tabId -1, and the stream was listed only under All.
  const browser = browserWithTab();
  const page = 'https://a.example.com';
  try {
    await browser.startWorker();
    browser.openTabs.push(
      { id: 5, url: 'https://b.example.com/', active: true, lastAccessed: 9 },
      { id: 6, url: `${page}/other`, active: false, lastAccessed: 3 },
      { id: 7, url: `${page}/watch#t=5`, active: false, lastAccessed: 2 },
      { id: 8, url: `${page}/home`, active: true, lastAccessed: 1 }
    );
    browser.receiveFromWorker(`${page}/named.m3u8`, page, `${page}/watch`);
    browser.receiveFromWorker('https://cdn.example.com/in-use.m3u8', page, `${page}/`);
    browser.receiveFromWorker('https://cdn.example.com/no-tab.m3u8', 'https://c.example.com');
    await browser.list();

    const urls = (key) => (browser.stored()[key] || []).map((s) => s.url);
    assert.deepEqual(urls('tab_7'), [`${page}/named.m3u8`]);
    assert.deepEqual(urls('tab_8'), ['https://cdn.example.com/in-use.m3u8']);
    assert.deepEqual([urls('tab_5'), urls('tab_6')], [[], []]);
    assert.equal(urls('recent_streams').length, 3);
  } finally {
    browser.restore();
  }
});

test('a Referer cut down to the site does not pick the home page over the tab in use', async () => {
  // Browsers send only the origin to another host, so this Referer names no page.
  const browser = browserWithTab();
  const page = 'https://a.example.com';
  try {
    await browser.startWorker();
    browser.openTabs.push(
      { id: 6, url: `${page}/`, active: false, lastAccessed: 1 },
      { id: 7, url: `${page}/watch/5`, active: true, lastAccessed: 9 }
    );
    browser.receiveFromWorker('https://cdn.example.com/a.m3u8', page, `${page}/`);

    assert.deepEqual(await browser.list(), ['https://cdn.example.com/a.m3u8']);
    assert.equal(browser.stored().tab_6, undefined);
  } finally {
    browser.restore();
  }
});

test('a stream of a private window never shows on a normal tab', async () => {
  // Firefox runs one copy of the extension for both kinds of window and marks each request.
  const browser = browserWithTab();
  const page = 'https://a.example.com';
  try {
    await browser.startWorker();
    browser.openTabs.push(
      { id: 7, url: `${page}/watch`, active: true, lastAccessed: 9, incognito: false },
      { id: 8, url: `${page}/watch`, active: false, lastAccessed: 1, incognito: true }
    );
    browser.receiveFromWorker('https://cdn.example.com/private.m3u8', page, null, true);
    browser.receiveFromWorker('https://cdn.example.com/normal.m3u8', page, null, false);

    assert.deepEqual(await browser.list(), ['https://cdn.example.com/normal.m3u8']);
    assert.deepEqual(browser.stored().tab_8.map((s) => s.url), ['https://cdn.example.com/private.m3u8']);
  } finally {
    browser.restore();
  }
});

test('a stream keeps the title of its own page when the tab goes on to the next video', async () => {
  // Seen on a real site: the video of the last page took the title of the new one, so its file got the wrong name.
  const browser = browserWithTab();
  const hls = 'application/vnd.apple.mpegurl';
  const titles = async (list) => { await browser.list(); return browser.stored()[list].map((s) => s.pageTitle ?? null); };
  try {
    await browser.startWorker();
    browser.answerPage('https://a.example.com/1', 1000);
    browser.navigate('https://a.example.com/1');
    browser.receive('https://cdn.example.com/1.m3u8', hls);
    browser.title('Video one');
    assert.deepEqual(await titles('tab_7'), [null], 'the popup asks the tab while it still shows the page');

    browser.answerPage('https://a.example.com/2', 2000);
    browser.navigate('https://a.example.com/2');
    browser.receive('https://cdn.example.com/2.m3u8', hls);
    assert.deepEqual(await titles('tab_7'), [null, 'Video one']);

    browser.answerPage('https://a.example.com/3', 3000);
    browser.navigate('https://a.example.com/3');
    assert.deepEqual(await titles('tab_7'), ['', 'Video one'], 'a page that never had a title gets no name, not that of another page');

    browser.title('Video three');
    browser.receive('https://cdn.example.com/3.m3u8', hls);
    await browser.list();
    browser.close();
    assert.deepEqual(await titles('recent_streams'), ['Video three', '', 'Video one']);
  } finally {
    browser.restore();
  }
});

test('a page that changes its own address keeps its title', async () => {
  const browser = browserWithTab();
  try {
    await browser.startWorker();
    browser.answerPage('https://a.example.com/watch', 1000);
    browser.navigate('https://a.example.com/watch');
    browser.receive('https://cdn.example.com/1.m3u8', 'application/vnd.apple.mpegurl');
    browser.navigate('https://a.example.com/watch?t=0'); // before the title was there
    browser.title('Video one');
    browser.navigate('https://a.example.com/watch?t=10');
    browser.receive('https://cdn.example.com/2.m3u8', 'application/vnd.apple.mpegurl');
    browser.navigate('https://a.example.com/watch?t=20');
    await browser.list();
    assert.deepEqual(browser.stored().tab_7.map((s) => s.pageTitle), ['Video one', 'Video one']);
  } finally {
    browser.restore();
  }
});

test('the page cannot name a stream: its title is the one of the tab', async () => {
  const browser = browserWithTab();
  try {
    await browser.startWorker();
    browser.navigate('https://a.example.com/watch');
    browser.report({ type: 'DEEP_MANIFEST_DETECTED', url: 'https://cdn.example.com/a.m3u8', pageTitle: 'Player frame' });
    await browser.list();
    assert.equal(browser.stored().tab_7[0].pageTitle ?? null, null);
  } finally {
    browser.restore();
  }
});

test('a page that was open before the extension started keeps its title too', async () => {
  const browser = browserWithTab();
  chrome.storage.local = { remove() {}, get() {} };
  try {
    await browser.startWorker();
    browser.openTabs.push({ id: 7, url: 'https://a.example.com/1', title: 'Video one' });
    await browser.install();
    browser.receive('https://cdn.example.com/1.m3u8', 'application/vnd.apple.mpegurl');
    browser.answerPage('https://a.example.com/2', 2000);
    browser.navigate('https://a.example.com/2');
    await browser.list();
    const [stream] = browser.stored().tab_7;
    assert.deepEqual([stream.pageUrl, stream.pageTitle], ['https://a.example.com/1', 'Video one']);
  } finally {
    browser.restore();
  }
});
