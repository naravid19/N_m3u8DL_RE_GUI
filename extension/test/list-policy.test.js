import { test } from 'node:test';
import assert from 'node:assert/strict';
import { rankStreams, groupByOrigin, reconcileSelection, matchesFilter, splitSmallFiles, toggleAll, foldStreams, nextToRead, followPicks } from '../lib/list-policy.js';

const at = (n) => 1_700_000_000_000 + n * 1000;
const s = (url, kind, extra = {}) => ({ url, kind, confidence: 'high', timestamp: at(0), ...extra });

test('manifests rank above progressive media', () => {
  const ranked = rankStreams([s('u1', 'Media'), s('u2', 'HLS')]);

  assert.deepEqual(ranked.map((x) => x.kind), ['HLS', 'Media']);
});

test('the three manifest kinds rank equally', () => {
  const ranked = rankStreams([s('u1', 'MSS'), s('u2', 'HLS'), s('u3', 'DASH')]);

  assert.ok(ranked.every((x) => ['HLS', 'DASH', 'MSS'].includes(x.kind)));
});

test('Abyss ranks between manifests and media', () => {
  const ranked = rankStreams([s('u1', 'Media'), s('u2', 'Abyss'), s('u3', 'HLS')]);

  assert.deepEqual(ranked.map((x) => x.kind), ['HLS', 'Abyss', 'Media']);
});

test('a confident result outranks a guess of the same kind', () => {
  const ranked = rankStreams([
    s('u1', 'HLS', { confidence: 'low' }),
    s('u2', 'HLS', { confidence: 'high' })
  ]);

  assert.equal(ranked[0].url, 'u2');
});

test('newest wins when kind and confidence tie', () => {
  const ranked = rankStreams([
    s('older', 'HLS', { timestamp: at(0) }),
    s('newer', 'HLS', { timestamp: at(10) })
  ]);

  assert.equal(ranked[0].url, 'newer');
});

test('rankStreams does not mutate its input', () => {
  const input = [s('u1', 'Media'), s('u2', 'HLS')];
  const before = input.map((x) => x.url);

  rankStreams(input);

  assert.deepEqual(input.map((x) => x.url), before);
});

test('rankStreams tolerates an unknown kind and missing timestamps', () => {
  const ranked = rankStreams([s('u1', 'Mystery', { timestamp: undefined }), s('u2', 'HLS')]);

  assert.equal(ranked[0].kind, 'HLS');
  assert.equal(ranked.length, 2);
});

// --- grouping ---

test('groupByOrigin buckets by the referer origin', () => {
  const groups = groupByOrigin([
    s('u1', 'HLS', { referer: 'https://a.example.com/watch/1' }),
    s('u2', 'HLS', { referer: 'https://a.example.com/watch/2' }),
    s('u3', 'HLS', { referer: 'https://b.example.com/x' })
  ]);

  assert.equal(groups.length, 2);
  assert.equal(groups[0].items.length, 2);
});

test('groupByOrigin puts entries with no referer in one trailing bucket', () => {
  const groups = groupByOrigin([
    s('u1', 'HLS', { referer: 'https://a.example.com/x' }),
    s('u2', 'HLS', { referer: null })
  ]);

  assert.equal(groups.at(-1).origin, null);
});

test('groupByOrigin survives an unparseable referer', () => {
  const groups = groupByOrigin([s('u1', 'HLS', { referer: 'not a url' })]);

  assert.equal(groups.length, 1);
});

test('groupByOrigin returns nothing for an empty list', () => {
  assert.deepEqual(groupByOrigin([]), []);
});

// --- selection ---

test('reconcileSelection drops URLs that are no longer present', () => {
  const kept = reconcileSelection(new Set(['gone', 'here']), [s('here', 'HLS')]);

  assert.deepEqual([...kept], ['here']);
});

test('reconcileSelection keeps a selection that is entirely still present', () => {
  const kept = reconcileSelection(new Set(['a', 'b']), [s('a', 'HLS'), s('b', 'HLS')]);

  assert.equal(kept.size, 2);
});

test('reconcileSelection returns empty when nothing survives', () => {
  assert.equal(reconcileSelection(new Set(['x']), []).size, 0);
});

test('reconcileSelection does not mutate the set it was given', () => {
  const original = new Set(['gone', 'here']);

  reconcileSelection(original, [s('here', 'HLS')]);

  assert.equal(original.size, 2);
});

// --- filter ---

test('matchesFilter is case insensitive on the URL', () => {
  assert.ok(matchesFilter(s('https://cdn/MASTER.m3u8', 'HLS'), 'master'));
});

test('matchesFilter also matches the kind', () => {
  assert.ok(matchesFilter(s('https://cdn/a', 'DASH'), 'dash'));
});

test('an empty query matches everything', () => {
  assert.ok(matchesFilter(s('https://cdn/a', 'HLS'), ''));
});

test('a query matching neither field does not match', () => {
  assert.ok(!matchesFilter(s('https://cdn/a.m3u8', 'HLS'), 'zzz'));
});

test('ranking a filtered subset still puts a manifest first', () => {
  // The rendered set after filtering must be ranked, not merely sliced from
  // the ranked full set — the top-ranked stream may not survive the filter.
  const all = [
    s('https://cdn/master.m3u8', 'HLS'),
    s('https://cdn/chunk-720.m3u8', 'HLS'),
    s('https://cdn/chunk-720.mp4', 'Media')
  ];

  const filtered = all.filter((x) => matchesFilter(x, 'chunk'));
  const ranked = rankStreams(filtered);

  assert.equal(ranked.length, 2);
  assert.equal(ranked[0].kind, 'HLS');
});

test('matchesFilter is the single predicate — trimming behaves the same everywhere', () => {
  // Guards B3: popup.js filtered in two places, one inline. A query with
  // surrounding whitespace must not select a different set than it shows.
  const item = s('https://cdn/master.m3u8', 'HLS');

  assert.equal(matchesFilter(item, '  master  '), matchesFilter(item, 'master'));
});

test('matchesFilter treats an all-whitespace query as no filter', () => {
  assert.ok(matchesFilter(s('https://cdn/a.m3u8', 'HLS'), '   '));
});

test('select all fills up a partial selection, then clears it', () => {
  // The box shows only once a stream is selected. It used to clear on any selection, so it could
  // never select everything.
  const visible = [s('u1', 'HLS'), s('u2', 'DASH')];
  const selected = new Set(['u1', 'hidden-by-filter']);

  toggleAll(selected, visible);
  assert.deepEqual([...selected].sort(), ['hidden-by-filter', 'u1', 'u2']);

  toggleAll(selected, visible);
  assert.deepEqual([...selected], ['hidden-by-filter']);
});

test('the filter finds a stream by the page title shown on its card', () => {
  const stream = { url: 'https://cdn.example.com/x/master.m3u8', kind: 'HLS', pageTitle: 'Show B, episode 2' };

  assert.equal(matchesFilter(stream, 'episode 2'), true);
  assert.equal(matchesFilter(stream, 'episode 3'), false);
});

// --- one card per video ---

const manifestStream = (name, timestamp) => ({ url: `https://cdn.example.com/${name}`, kind: 'HLS', requested: true, timestamp });
const naming = (...names) => ({ variants: names.map((n) => ({ kind: 'video', url: `https://cdn.example.com/${n}` })) });
const known = (entries) => (url) => entries[url.replace('https://cdn.example.com/', '')];
const shape = (cards) => cards.map((c) => [c.url, ...c.links.map((l) => l.url)].map((u) => u.split('/').pop()));

test('a playlist goes under the manifest that names its address', () => {
  const streams = [manifestStream('720.m3u8', 3), manifestStream('360.m3u8', 2), manifestStream('master.m3u8', 1)];
  const cards = foldStreams(streams, known({ 'master.m3u8': naming('360.m3u8', '720.m3u8'), '360.m3u8': { variants: [] } }));
  assert.deepEqual(shape(cards), [['master.m3u8', '720.m3u8', '360.m3u8']]);
  assert.equal('links' in streams[2], false, 'the captured streams are not changed');
});

test('nothing folds on looks alone, or before the manifest is read', () => {
  const streams = [manifestStream('360p.m3u8', 2), manifestStream('master.m3u8', 1)];
  assert.equal(foldStreams(streams, () => undefined).length, 2);
  assert.equal(foldStreams(streams, known({ 'master.m3u8': naming('other.m3u8') })).length, 2);
});

test('an address and where it redirects to are one video', () => {
  const both = naming('a.m3u8', 'b.m3u8');
  const cards = foldStreams([manifestStream('final.m3u8', 2), manifestStream('entry.m3u8', 1)], known({ 'final.m3u8': both, 'entry.m3u8': both }));
  assert.deepEqual(shape(cards), [['final.m3u8', 'entry.m3u8']]);
});

test('no stream is lost when two manifests name each other', () => {
  const cards = foldStreams([manifestStream('a.m3u8', 1), manifestStream('b.m3u8', 2)], known({ 'a.m3u8': naming('b.m3u8'), 'b.m3u8': naming('a.m3u8') }));
  assert.equal(cards.length, 2);
});

test('the oldest manifest is read first, and one playlist gives the length of the video', () => {
  const streams = [manifestStream('720.m3u8', 3), manifestStream('360.m3u8', 2), manifestStream('master.m3u8', 1)];
  const entries = {};
  const next = () => nextToRead(foldStreams(streams, known(entries)), known(entries))?.url.split('/').pop();

  assert.equal(next(), 'master.m3u8');
  entries['master.m3u8'] = naming('360.m3u8', '720.m3u8');
  assert.equal(next(), '720.m3u8');
  entries['720.m3u8'] = { loading: true };
  assert.equal(next(), undefined, 'the other playlist waits for this answer');
  entries['720.m3u8'] = { variants: [], error: 'HTTP 403' };
  assert.equal(next(), '360.m3u8');
  entries['360.m3u8'] = { variants: [], duration: 60 };
  assert.equal(next(), undefined);
});

test('files and player pages are never read', () => {
  assert.equal(nextToRead(foldStreams([{ url: 'https://cdn.example.com/a.mp4', kind: 'Media' }], () => undefined), () => undefined), undefined);
});

test('the filter finds a card by the address of a playlist inside it', () => {
  assert.equal(matchesFilter({ url: 'https://cdn.example.com/master.m3u8', links: [{ url: 'https://cdn.example.com/360p.m3u8' }] }, '360p'), true);
});

test('a list of one playlist is not the same video as a longer list that names it', () => {
  const of = (name) => `https://cdn.example.com/${name}`;
  const probes = { [of('a.m3u8')]: { variants: [{ url: of('v1') }] }, [of('b.m3u8')]: { variants: [{ url: of('v1') }, { url: of('v2') }] } };
  const cards = (...names) => foldStreams(names.map((n) => ({ url: of(n), kind: 'HLS' })), (url) => probes[url]).length;
  assert.equal(cards('a.m3u8', 'b.m3u8'), 2);
  assert.equal(cards('b.m3u8', 'a.m3u8'), 2);
});

test('an address that the page only mentioned is not requested by itself', () => {
  const planted = { url: 'http://192.0.2.1/reboot.m3u8', kind: 'HLS' };
  const none = () => undefined;
  assert.equal(nextToRead(foldStreams([planted], none), none), undefined);
  assert.equal(nextToRead(foldStreams([{ ...planted, requested: true }], none), none).url, planted.url);
});

test('what was picked on a card that became a link moves to the card that holds it', () => {
  const selected = new Set(['v', 'other']), quality = new Map([['v', 'best']]);
  followPicks([{ url: 'm', links: [{ url: 'v' }] }, { url: 'other', links: [] }], selected, [quality]);
  assert.deepEqual([...selected].sort(), ['m', 'other']);
  assert.equal(quality.get('m'), 'best');
});

test('small files step back behind a video of the same tab, and never leave the list', () => {
  // Seen on a real page: every hover preview (100 KB) got a card as large as the video.
  const file = (url, sizeBytes, extra) => ({ url, kind: 'Media', sizeBytes, tabId: 7, links: [], ...extra });
  const names = (cards) => { const { videos, small } = splitSmallFiles(cards); return [videos, small].map((l) => l.map((c) => c.url)); };
  const hls = { url: 'v', kind: 'HLS', sizeBytes: 700, tabId: 7, links: [] };

  assert.deepEqual(names([file('p1', 102_000), hls, file('p2', 153_000)]), [['v'], ['p1', 'p2']]);
  assert.deepEqual(names([file('p1', 102_000), file('movie', 900_000_000)]), [['movie'], ['p1']]);
  assert.deepEqual(names([file('p1', 102_000), file('p2', 153_000)]), [['p1', 'p2'], []], 'with nothing larger, they are what the page has');
  assert.deepEqual(names([file('p1', 102_000), { ...hls, tabId: 8 }]), [['p1', 'v'], []], 'the video of another tab says nothing about this one');
  assert.deepEqual(names([hls, file('a', null), file('b', 60_000, { isPartial: true })]), [['v', 'a', 'b'], []], 'a size that is not known is not small');
  assert.deepEqual(names([file('p1', 102_000), { ...hls, confidence: 'low' }]), [['p1', 'v'], []], 'a guess is not a video to step back for');
});
