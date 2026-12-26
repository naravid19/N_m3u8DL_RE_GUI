import { test, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { installFakeChrome } from './helpers/fake-chrome.js';

const fake = installFakeChrome();
const { probeVariants } = await import('../lib/probe.js');

const MASTER = '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=1920x1080\na.m3u8\n';
const stream = { url: 'https://cdn.example.com/master.m3u8', kind: 'HLS', tabId: 7 };

const ok = (text) => async () => ({ ok: true, status: 200, text });
const fail = (status) => async () => ({ ok: false, status });
const never = () => async () => { throw new Error('should not have been called'); };

beforeEach(() => fake.reset());

test('parses variants from a successful page fetch', async () => {
  const result = await probeVariants(stream, 7, { fetchFromPage: ok(MASTER), fetchDirect: never() });

  assert.equal(result.error, null);
  assert.equal(result.variants.length, 1);
  assert.equal(result.variants[0].height, 1080);
});

test('the page fetch is preferred and the fallback is not attempted', async () => {
  await probeVariants(stream, 7, { fetchFromPage: ok(MASTER), fetchDirect: never() });
});

test('falls back to a direct fetch when the page fetch fails', async () => {
  const result = await probeVariants(stream, 7, { fetchFromPage: fail(403), fetchDirect: ok(MASTER) });

  assert.equal(result.error, null);
  assert.equal(result.variants.length, 1);
});

test('goes straight to the direct fetch when there is no tab', async () => {
  const result = await probeVariants(
    { ...stream, tabId: null }, null,
    { fetchFromPage: never(), fetchDirect: ok(MASTER) }
  );

  assert.equal(result.variants.length, 1);
});

test('reports an error when both paths fail', async () => {
  const result = await probeVariants(stream, 7, { fetchFromPage: fail(403), fetchDirect: fail(403) });

  assert.equal(result.variants.length, 0);
  assert.ok(result.error);
});

test('a success is served from cache on the second call', async () => {
  await probeVariants(stream, 7, { fetchFromPage: ok(MASTER), fetchDirect: never() });
  const second = await probeVariants(stream, 7, { fetchFromPage: never(), fetchDirect: never() });

  assert.equal(second.variants.length, 1);
});

test('a retry probes again instead of replaying a cached failure', async () => {
  await probeVariants(stream, 7, { fetchFromPage: fail(500), fetchDirect: fail(500) });
  const retried = await probeVariants(stream, 7, { fetchFromPage: ok(MASTER), fetchDirect: never(), fresh: true });

  assert.equal(retried.error, null);
  assert.equal(retried.variants.length, 1);
});

test('a failure is cached too, so a dead host is not retried on every expand', async () => {
  await probeVariants(stream, 7, { fetchFromPage: fail(500), fetchDirect: fail(500) });
  const second = await probeVariants(stream, 7, { fetchFromPage: never(), fetchDirect: never() });

  assert.ok(second.error);
});

test('an oversize body is refused', async () => {
  const huge = 'x'.repeat(3 * 1024 * 1024);
  const result = await probeVariants(stream, 7, { fetchFromPage: ok(huge), fetchDirect: never() });

  assert.match(result.error, /size/i);
});

test('an empty body is reported rather than parsed', async () => {
  const result = await probeVariants(stream, 7, { fetchFromPage: ok(''), fetchDirect: never() });

  assert.equal(result.variants.length, 0);
  assert.ok(result.error);
});

test('a stream with no URL is rejected before any fetch', async () => {
  const result = await probeVariants({ kind: 'HLS' }, 7, { fetchFromPage: never(), fetchDirect: never() });

  assert.ok(result.error);
});

test('content is sniffed when the kind was a low-confidence guess', async () => {
  const result = await probeVariants(
    { url: 'https://cdn.example.com/get?id=1', kind: 'Media', tabId: 7 }, 7,
    { fetchFromPage: ok(MASTER), fetchDirect: never() }
  );

  assert.equal(result.variants.length, 1);
});

test('two different URLs do not share a cache entry', async () => {
  await probeVariants(stream, 7, { fetchFromPage: ok(MASTER), fetchDirect: never() });
  const other = await probeVariants(
    { ...stream, url: 'https://cdn.example.com/other.m3u8' }, 7,
    { fetchFromPage: ok(MASTER), fetchDirect: never() }
  );

  assert.equal(other.variants.length, 1);
});

test('handles TooLarge fetch error by reporting error', async () => {
  const result = await probeVariants(stream, 7, {
    fetchFromPage: async () => ({ ok: false, status: 200, error: 'TooLarge' }),
    fetchDirect: async () => ({ ok: false, status: 200, error: 'TooLarge' })
  });
  assert.equal(result.variants.length, 0);
  assert.ok(result.error);
});

test('a DRM manifest is reported on the probe result', async () => {
  const drm = MASTER + '#EXT-X-SESSION-KEY:METHOD=SAMPLE-AES,URI="skd://k",KEYFORMAT="com.apple.streamingkeydelivery"\n';
  const result = await probeVariants(
    { ...stream, url: 'https://cdn.example.com/drm.m3u8' }, 7,
    { fetchFromPage: ok(drm), fetchDirect: never() }
  );
  assert.equal(result.drm, true);
});

/** Runs the injected function against a page whose fetch behaves like a browser with this CORS answer. */
async function probeInPage(allows, { pageStatus = 200, cookie = null } = {}) {
  const realFetch = globalThis.fetch, tried = [];
  chrome.scripting = { executeScript: async ({ func, args }) => [{ result: await func(...args) }] };
  globalThis.fetch = async (url, { credentials = 'same-origin' } = {}) => {
    tried.push(credentials);
    if (!allows.includes(credentials)) throw new TypeError('Failed to fetch');
    return new Response(MASTER, { status: pageStatus });
  };
  try {
    return { tried, result: await probeVariants({ ...stream, cookie }, 7, { fetchDirect: fail(403) }) };
  } finally {
    globalThis.fetch = realFetch;
    delete chrome.scripting;
  }
}

test('a host that allows every origin, and so no cookies, is read from the page', async () => {
  // Access-Control-Allow-Origin: * makes the browser drop the answer of a request with cookies.
  const { result, tried } = await probeInPage(['same-origin']);

  assert.equal(result.error, null);
  assert.equal(result.variants.length, 1);
  assert.deepEqual(tried, ['same-origin'], 'one request, not two');
});

test('a host that refuses the cookies of the page is asked again without them', async () => {
  const { result, tried } = await probeInPage(['same-origin'], { cookie: 'a=1' });

  assert.equal(result.error, null);
  assert.deepEqual(tried, ['include', 'same-origin']);
});

test('a host that needs cookies still gets them, in one request', async () => {
  const { result, tried } = await probeInPage(['include'], { cookie: 'pass=1' });

  assert.equal(result.error, null);
  assert.deepEqual(tried, ['include']);
});

test('a page that is no manifest is a failure, not a video with one quality', async () => {
  const result = await probeVariants({ url: 'https://cdn.example.com/login.m3u8', kind: 'HLS' }, null, {
    fetchDirect: async () => ({ ok: true, status: 200, text: '<html>Sign in</html>' })
  });
  assert.equal(result.error, 'The server did not send a manifest');
});

test('addresses in a redirected manifest are relative to where it ended, and the length is kept', async () => {
  const probe = (text) => probeVariants({ url: `https://site.example.com/${text.length}.m3u8`, kind: 'HLS' }, null, {
    fetchDirect: async () => ({ ok: true, status: 200, text, url: 'https://cdn.example.com/v/master.m3u8' })
  });
  const master = await probe('#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=640x360\n360.m3u8\n');
  assert.equal(master.variants[0].url, 'https://cdn.example.com/v/360.m3u8');
  assert.equal((await probe('#EXTM3U\n#EXTINF:9,\na.ts\n#EXT-X-ENDLIST\n')).duration, 9);
});

test('a page that never runs the script cannot hold the card for ever', async (t) => {
  t.mock.timers.enable({ apis: ['setTimeout'] });
  chrome.scripting = { executeScript: () => new Promise(() => {}) };
  try {
    const answer = probeVariants({ url: 'https://cdn.example.com/stuck.m3u8', kind: 'HLS' }, 7, { fetchDirect: fail(403) });
    for (let i = 0; i < 20; i++) { await new Promise(setImmediate); t.mock.timers.tick(1000); }
    const result = await Promise.race([answer, new Promise(setImmediate).then(() => 'still waiting')]);
    assert.ok(result.error, String(result));
  } finally {
    delete chrome.scripting;
  }
});

test('the manifest is read at once, also while the page still loads', async () => {
  let injection;
  chrome.scripting = { executeScript: async (given) => { injection = given; return [{ result: { ok: true, status: 200, text: MASTER } }]; } };
  try {
    await probeVariants({ url: 'https://cdn.example.com/loading.m3u8', kind: 'HLS' }, 7, {});
  } finally {
    delete chrome.scripting;
  }
  assert.equal(injection.injectImmediately, true);
});
