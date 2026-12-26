import { test } from 'node:test';
import assert from 'node:assert/strict';
import { compareVersions, fetchLatestRelease, updateNotice } from '../lib/update-check.js';

test('compareVersions handles numeric segment comparisons correctly', () => {
  assert.equal(compareVersions('1.3.0', '1.3.0'), 0);
  assert.equal(compareVersions('v1.3.0', '1.3.0'), 0);
  assert.equal(compareVersions('1.4.0', '1.3.0'), 1);
  assert.equal(compareVersions('2.0.0', '1.3.0'), 1);
  assert.equal(compareVersions('1.3.10', '1.3.9'), 1);
  assert.equal(compareVersions('1.2.9', '1.3.0'), -1);
  assert.equal(compareVersions('1.3.0', '1.3.1'), -1);
});

const RELEASES = 'https://github.com/naravid19/N_m3u8DL_RE_GUI/releases';
const respondingWith = (url) => ({ fetchFn: async () => ({ ok: true, url, headers: { get: () => null } }) });

test('the latest release is read from the final URL, not a Location header', async () => {
  // S2: redirect:"manual" yields an opaque-redirect response whose headers are
  // empty by design, so the header could never be read in a browser.
  assert.deepEqual(await fetchLatestRelease(respondingWith(`${RELEASES}/tag/v2.2.0`)), {
    status: 'ok', latestVersion: 'v2.2.0', releaseUrl: `${RELEASES}/tag/v2.2.0`
  });
});

test('a failed HEAD is tried again as a plain fetch', async () => {
  const methods = [];
  const result = await fetchLatestRelease({
    fetchFn: async (_url, init) => {
      methods.push(init.method);
      if (init.method === 'HEAD') throw new TypeError('HEAD refused');
      return { ok: true, url: `${RELEASES}/tag/v2.2.0` };
    }
  });

  assert.equal(result.latestVersion, 'v2.2.0');
  assert.deepEqual(methods, ['HEAD', undefined]);
});

test('no answer, no tag and a two-part tag are failures, never "up to date"', async () => {
  // S5: the C# checker was corrected for exactly this conflation.
  const offline = { fetchFn: async () => { throw new TypeError('offline'); } };
  for (const options of [offline, respondingWith(''), respondingWith(RELEASES), respondingWith(`${RELEASES}/tag/v2.2`)]) {
    assert.deepEqual(await fetchLatestRelease(options), { status: 'check-failed', latestVersion: '', releaseUrl: '' });
  }
});

/** Everything current: app and extension from the 2.1.9 package, 2.1.9 the latest release. */
const current = {
  app: { version: '2.1.9', extension: '1.4.7' },
  suiteVersion: '2.1.9',
  running: '1.4.7',
  onDisk: '1.4.7',
  selfManaged: true,
  latest: { status: 'ok', latestVersion: 'v2.1.9', releaseUrl: `${RELEASES}/tag/v2.1.9` }
};
const notice = (changes) => updateNotice({ ...current, ...changes });
const released = (version) => ({ status: 'ok', latestVersion: `v${version}`, releaseUrl: `${RELEASES}/tag/v${version}` });

test('nothing to update, nothing shown', () => {
  assert.equal(notice({}), null);
});

test('a newer release is offered for the app, with its page', () => {
  assert.deepEqual(notice({ latest: released('2.1.10') }), {
    kind: 'app', version: 'v2.1.10', url: `${RELEASES}/tag/v2.1.10`
  });
});

test('an older published tag is not offered', () => {
  assert.equal(notice({ latest: released('2.1.8') }), null);
});

test('the installed app decides, not the release the extension came with', () => {
  // Firefox updates the add-on by itself: extension from 2.1.9, app still 2.1.8.
  assert.equal(notice({ app: { version: '2.1.8', extension: '1.4.6' } }).kind, 'app');
  // The app was updated, the extension comes from an older package.
  assert.notEqual(notice({ suiteVersion: '2.1.8' })?.kind, 'app');
});

test('a linked app that does not tell its version is 2.1.8 or older', () => {
  assert.equal(notice({ app: { version: null, extension: null } }).kind, 'app');
});

test('without a linked app the release the extension came with is compared', () => {
  assert.equal(notice({ app: null, suiteVersion: '2.1.8' }).kind, 'app');
  assert.equal(notice({ app: null }), null);
  assert.equal(notice({ app: null, suiteVersion: null, latest: released('9.9.9') }), null, 'unknown is not guessed');
});

test('newer files under a running extension need a reload', () => {
  const updated = { onDisk: '1.4.8', app: { version: '2.1.9', extension: '1.4.8' } };
  assert.deepEqual(notice(updated), { kind: 'reload', version: 'v1.4.8' });
  assert.equal(notice({ ...updated, latest: null }).kind, 'reload', 'needs no answer from GitHub');
  assert.equal(notice({ latest: null }), null);
});

test('an extension loaded from another folder is told to load the one of the app', () => {
  assert.deepEqual(notice({ running: '1.4.6', onDisk: '1.4.6' }), { kind: 'load', version: 'v1.4.7' });
});

test('an old app is updated first: its update brings the newer extension', () => {
  assert.equal(notice({ running: '1.4.6', onDisk: '1.4.6', latest: released('2.1.10') }).kind, 'app');
});

test('an extension the browser updates itself gets no extension notice', () => {
  assert.equal(notice({ running: '1.4.6', onDisk: '1.4.6', selfManaged: false }), null);
});

test('an extension newer than the app is not offered a step back', () => {
  assert.equal(notice({ running: '1.5.0', onDisk: '1.5.0' }), null);
});
