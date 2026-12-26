import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { cardFacts, qualityChoices, estimateSize, describeCard, downloadLabel, distinctNames } from '../lib/stream-card.js';
import { parseHlsMaster, parseDashManifest, parseTiming } from '../lib/manifest.js';
import { foldStreams } from '../lib/list-policy.js';

const BASE = 'https://cdn.example.com/v/';
const fixture = (name) => readFileSync(new URL(`./fixtures/${name}`, import.meta.url), 'utf8');
const hls = (path, extra) => ({ url: BASE + path, kind: 'HLS', sizeBytes: 32150, timestamp: 1, ...extra });
const readHls = (url, text) => ({ variants: parseHlsMaster(text, url), error: null, drm: false, ...parseTiming(text) });

const MASTER = `#EXTM3U
#EXT-X-STREAM-INF:BANDWIDTH=800000,RESOLUTION=640x360
360p/video.m3u8
#EXT-X-STREAM-INF:BANDWIDTH=5000000,RESOLUTION=1920x1080
1080p/video.m3u8
`;
const PLAYLIST = `#EXTM3U\n${'#EXTINF:4.0,\nseg.ts\n'.repeat(900)}#EXT-X-ENDLIST\n`;

/** The two streams that one player leaves behind, with both manifests read. */
function oneVideo() {
  const streams = [hls('360p/video.m3u8', { timestamp: 2 }), hls('playlist.m3u8')];
  const probes = new Map([
    [streams[0].url, readHls(streams[0].url, PLAYLIST)],
    [streams[1].url, readHls(streams[1].url, MASTER)]
  ]);
  const probeOf = (url) => probes.get(url);
  return { streams, probes, probeOf, cards: foldStreams(streams, probeOf) };
}

const describe = (card, probeOf) => describeCard(card, cardFacts(card, probeOf));

test('a video with a choice says how many qualities and how long, never the size of its manifest', () => {
  const { cards, probeOf } = oneVideo();
  assert.equal(describe(cards[0], probeOf), '2 qualities · 1:00:00');
});

test('a playlist of one quality never claims every quality', () => {
  const only = hls('360p/video.m3u8');
  assert.equal(describe(only, () => readHls(only.url, PLAYLIST)), 'One quality · 1:00:00');
});

test('a manifest with one sized quality names it', () => {
  const dash = { url: `${BASE}a.mpd`, kind: 'DASH' };
  const text = '<MPD type="static" mediaPresentationDuration="PT1M5S"><AdaptationSet mimeType="video/mp4"><Representation width="1280" height="720" bandwidth="1"/></AdaptationSet></MPD>';
  const probe = { variants: parseDashManifest(text), error: null, ...parseTiming(text) };
  assert.equal(describe(dash, () => probe), 'One quality, 720p · 1:05');
});

test('before, while and after a failed read the card says so instead of guessing', () => {
  const card = hls('playlist.m3u8');
  assert.equal(describe(card, () => undefined), 'Qualities not read');
  assert.equal(describe(card, () => ({ loading: true })), 'Reading qualities…');
  assert.equal(describe(card, () => ({ variants: [], error: 'HTTP 403' })), 'Quality unknown');
});

test('a broadcast says Live and gives no size', () => {
  const live = hls('live.m3u8');
  const facts = cardFacts(live, () => readHls(live.url, '#EXTM3U\n#EXTINF:4,\na.ts\n'));
  assert.equal(describeCard(live, facts), 'One quality · Live');
  assert.equal(downloadLabel(live, facts, 'best'), 'Download');
});

test('a manifest with sound only says so', () => {
  const card = hls('radio.m3u8');
  const text = '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=64000,CODECS="mp4a.40.2"\na.m3u8\n';
  assert.match(describe(card, () => readHls(card.url, text)), /^Audio only/);
});

test('files keep their real size, and say what their player knows', () => {
  const file = { url: `${BASE}clip.mp4`, kind: 'Media', sizeBytes: 6501171 };
  assert.equal(describeCard(file, { height: 720, duration: 30 }), 'Video file · 720p · 0:30 · 6.2 MB');
  assert.equal(describeCard({ ...file, isPartial: true }, {}), 'Video file · ~6.2 MB');
  assert.equal(describeCard({ ...file, confidence: 'low' }, {}), 'Might not be a video · 6.2 MB');
  assert.equal(describeCard({ ...file, kind: 'Audio' }, {}), 'Audio only · 6.2 MB');
  assert.equal(downloadLabel(file, { variants: [], height: 720 }, 'best'), 'Download 720p');
});

test('an address that only looks like a stream is called unsure until it was read', () => {
  const unsure = { url: 'https://cdn.example.com/get?type=m3u8', kind: 'HLS', confidence: 'low' };
  const says = (state, variants = []) => describeCard(unsure, { state, variants });
  assert.equal(says('unread'), 'Might not be a video');
  assert.equal(says('reading'), 'Reading qualities…');
  assert.equal(says('failed'), 'Might not be a video');
  assert.equal(says('read'), 'One quality');
  assert.equal(describeCard({ ...unsure, confidence: 'high' }, { state: 'failed', variants: [] }), 'Quality unknown');
});

test('the button names the quality it takes and its rough size', () => {
  const { cards: [card], probeOf } = oneVideo();
  const facts = cardFacts(card, probeOf);
  const low = qualityChoices(facts.variants).find((c) => c.name === '360p');
  assert.equal(downloadLabel(card, facts, 'best'), 'Download 1080p · about 2.1 GB'); // 5 Mbps for 3600 s
  assert.equal(downloadLabel(card, facts, low.selector), 'Download 360p · about 343.3 MB');
});

test('best is the highest bitrate, as the engine picks, even when another quality is taller', () => {
  const card = hls('playlist.m3u8');
  const text = '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=2000000,RESOLUTION=1920x1080\na\n#EXT-X-STREAM-INF:BANDWIDTH=4000000,RESOLUTION=1280x720\nb\n';
  assert.equal(downloadLabel(card, cardFacts(card, () => readHls(card.url, text)), 'best'), 'Download 720p');
});

test('two qualities of one height are told apart by bitrate, others stay short', () => {
  const text = '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=8000000,RESOLUTION=1920x1080\na\n#EXT-X-STREAM-INF:BANDWIDTH=5000000,RESOLUTION=1920x1080\nb\n#EXT-X-STREAM-INF:BANDWIDTH=5000000,RESOLUTION=1920x1080\nbackup\n#EXT-X-STREAM-INF:BANDWIDTH=1000000,RESOLUTION=640x360\nc\n';
  assert.deepEqual(qualityChoices(parseHlsMaster(text, BASE)).map((c) => c.name), ['1080p · 8.0 Mbps', '1080p · 5.0 Mbps', '360p']);
});

test('the size of a DASH quality includes its separate sound', () => {
  const variants = parseDashManifest(fixture('manifest.mpd'));
  const [best] = qualityChoices(variants);
  assert.equal(estimateSize(best.variant, { variants, duration: 80 }), (5000000 + 128000) * 10);
  assert.equal(estimateSize(best.variant, { variants, duration: null }), null);
});

test('DRM in the playlist of one quality marks the whole card', () => {
  const { cards: [card], probes, probeOf } = oneVideo();
  probes.get(card.links[0].url).drm = true;
  assert.equal(cardFacts(card, probeOf).drm, true);
});

test('videos with the same file name get the part of the path that differs', () => {
  const names = distinctNames([`${BASE}ep1/hls/master.m3u8`, `${BASE}ep2/hls/master.m3u8`, `${BASE}clip.mp4`]);
  assert.deepEqual([...names.values()], ['ep1/hls/master.m3u8', 'ep2/hls/master.m3u8', 'clip.mp4']);
});

test('addresses that differ only in the query show the parameter that differs', () => {
  const names = distinctNames([`${BASE}get?t=1&id=7`, `${BASE}get?t=1&id=8`]);
  assert.deepEqual([...names.values()], ['get?id=7', 'get?id=8']);
});

test('every name stays short and an address that is not a URL does not throw', () => {
  const long = 'x'.repeat(300);
  for (const name of distinctNames([`${BASE}${long}.mp4`, `${BASE}a?k=${long}1`, `${BASE}a?k=${long}2`, 'nonsense']).values()) {
    assert.ok(name.length <= 54, name);
  }
});

test('long names keep the part that tells them apart', () => {
  const episode = (n) => `${BASE}The.Very.Long.Series.Title.S01E${n}.1080p.WEB-DL.x264.mp4`;
  const names = [...distinctNames(['01', '02', '03'].map(episode)).values()];
  assert.equal(new Set(names).size, 3, names.join(' | '));
  names.forEach((name, i) => assert.match(name, new RegExp(`E0${i + 1}`)));

  const token = (n) => `${BASE}get?id=${'a'.repeat(20)}${n}${'b'.repeat(20)}`;
  assert.equal(new Set(distinctNames([token(1), token(2)]).values()).size, 2);
});

test('the size counts the sound that was picked, not the biggest one', () => {
  const text = '<MPD type="static" mediaPresentationDuration="PT80S"><AdaptationSet mimeType="video/mp4"><Representation width="640" height="360" bandwidth="800000"/></AdaptationSet><AdaptationSet mimeType="audio/mp4" lang="en"><Representation bandwidth="640000"/></AdaptationSet><AdaptationSet mimeType="audio/mp4" lang="th"><Representation bandwidth="64000"/></AdaptationSet></MPD>';
  const card = { url: `${BASE}a.mpd`, kind: 'DASH' };
  const facts = cardFacts(card, () => ({ variants: parseDashManifest(text), error: null, ...parseTiming(text) }));
  assert.equal(downloadLabel(card, facts, 'best'), 'Download 360p · about 13.7 MB');
  assert.equal(downloadLabel(card, facts, 'best', 'lang="th":for=best'), 'Download 360p · about 8.2 MB');
});
