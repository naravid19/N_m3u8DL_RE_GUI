import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { parseHlsMaster, parseDashManifest, parseAttributeList, describeVariant, trackSelector, videoSelector, parseTiming } from '../lib/manifest.js';

const fixture = (name) =>
  readFileSync(join(import.meta.dirname, 'fixtures', name), 'utf8');

const MASTER_URL = 'https://cdn.example.com/hls/master.m3u8';

test('parseAttributeList keeps a quoted value containing a comma intact', () => {
  const attrs = parseAttributeList('BANDWIDTH=5000000,CODECS="avc1.640028,mp4a.40.2",AUDIO="aud"');

  assert.equal(attrs.BANDWIDTH, '5000000');
  assert.equal(attrs.CODECS, 'avc1.640028,mp4a.40.2');
  assert.equal(attrs.AUDIO, 'aud');
});

test('parseAttributeList tolerates an empty list', () => {
  assert.deepEqual(parseAttributeList(''), {});
});

test('parseHlsMaster returns one entry per variant, highest first', () => {
  const variants = parseHlsMaster(fixture('master.m3u8'), MASTER_URL);

  const video = variants.filter((v) => v.kind === 'video');
  assert.equal(video.length, 3);
  assert.deepEqual(video.map((v) => v.height), [1080, 720, 360]);
});

test('parseHlsMaster lists EXT-X-MEDIA audio renditions after the video variants', () => {
  const text = [
    '#EXTM3U',
    '#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aud",NAME="English",LANGUAGE="en",URI="en.m3u8"',
    '#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="sub",NAME="Thai",LANGUAGE="th",URI="th.m3u8"',
    '#EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=1280x720',
    'v.m3u8',
    ''
  ].join('\n');
  const variants = parseHlsMaster(text, MASTER_URL);

  assert.deepEqual(variants.map((v) => v.kind), ['video', 'audio', 'subtitle']);
  assert.equal(variants[1].lang, 'en');
  assert.equal(variants[1].label, 'English');
});

test('trackSelector prefers language, falls back to name, drops quotes', () => {
  assert.equal(trackSelector({ kind: 'audio', lang: 'th', name: 'Thai' }), 'lang="th":for=best');
  assert.equal(trackSelector({ kind: 'audio', lang: null, name: 'Com"mentary' }), 'name="Commentary":for=best');
  assert.equal(trackSelector({ kind: 'audio', lang: null, name: null }), null);
  assert.equal(trackSelector({ kind: 'video', lang: 'en' }), null);
});

test('parseDashManifest carries the AdaptationSet lang on audio variants', () => {
  const mpd = '<MPD><AdaptationSet mimeType="audio/mp4" lang="ja"><Representation bandwidth="128000" codecs="mp4a.40.2"/></AdaptationSet></MPD>';
  const [audio] = parseDashManifest(mpd, MASTER_URL);

  assert.equal(audio.kind, 'audio');
  assert.equal(audio.lang, 'ja');
});

test('parseHlsMaster resolves relative variant URLs against the master', () => {
  const [first] = parseHlsMaster(fixture('master.m3u8'), MASTER_URL);

  assert.equal(first.url, 'https://cdn.example.com/hls/1080p/index.m3u8');
});

test('parseHlsMaster carries bandwidth and codecs', () => {
  const [first] = parseHlsMaster(fixture('master.m3u8'), MASTER_URL);

  assert.equal(first.bandwidth, 5000000);
  assert.equal(first.codecs, 'avc1.640028,mp4a.40.2');
  assert.equal(first.kind, 'video');
});

test('parseHlsMaster returns nothing for a media playlist', () => {
  // A variant playlist has no EXT-X-STREAM-INF. Offering "qualities" for one
  // would be offering a choice that does not exist.
  assert.deepEqual(parseHlsMaster(fixture('media.m3u8'), MASTER_URL), []);
});

test('parseHlsMaster survives a variant with no RESOLUTION', () => {
  const text = '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=800000\naudio-only.m3u8\n';
  const [only] = parseHlsMaster(text, MASTER_URL);

  assert.equal(only.height, null);
  assert.equal(only.bandwidth, 800000);
});

test('parseHlsMaster skips a STREAM-INF with no URI line', () => {
  const text = '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=800000\n';

  assert.deepEqual(parseHlsMaster(text, MASTER_URL), []);
});

test('an orphaned STREAM-INF does not steal the next variant URL', () => {
  // Picking 1080p must not silently download 720p.
  const text = [
    '#EXTM3U',
    '#EXT-X-STREAM-INF:BANDWIDTH=5000000,RESOLUTION=1920x1080',
    '#EXT-X-STREAM-INF:BANDWIDTH=2500000,RESOLUTION=1280x720',
    '720p/index.m3u8'
  ].join('\n');

  const variants = parseHlsMaster(text, MASTER_URL);

  assert.equal(variants.length, 1);
  assert.equal(variants[0].height, 720);
  assert.equal(variants[0].url, 'https://cdn.example.com/hls/720p/index.m3u8');
});

test('a comment between a STREAM-INF and its URI is skipped', () => {
  const text = [
    '#EXTM3U',
    '#EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=640x360',
    '# a note from the packager',
    '360p/index.m3u8'
  ].join('\n');

  assert.equal(parseHlsMaster(text, MASTER_URL)[0].url, 'https://cdn.example.com/hls/360p/index.m3u8');
});

test('parseHlsMaster handles CRLF line endings', () => {
  const text = '#EXTM3U\r\n#EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=640x360\r\na.m3u8\r\n';
  const [only] = parseHlsMaster(text, MASTER_URL);

  assert.equal(only.height, 360);
});

test('parseDashManifest separates video from audio adaptation sets', () => {
  const variants = parseDashManifest(fixture('manifest.mpd'), 'https://cdn.example.com/d/manifest.mpd');

  assert.equal(variants.filter((v) => v.kind === 'video').length, 2);
  assert.equal(variants.filter((v) => v.kind === 'audio').length, 1);
});

test('parseDashManifest reads dimensions and bandwidth', () => {
  const [top] = parseDashManifest(fixture('manifest.mpd'), 'https://cdn.example.com/d/manifest.mpd');

  assert.equal(top.width, 1920);
  assert.equal(top.height, 1080);
  assert.equal(top.bandwidth, 5000000);
});

test('parseDashManifest returns nothing for content that is not an MPD', () => {
  assert.deepEqual(parseDashManifest('<html><body>404</body></html>', 'https://x/y.mpd'), []);
});

test('a Representation is named by the height of its AdaptationSet', () => {
  const mpd = `<MPD><Period>
    <AdaptationSet mimeType="video/mp4" width="1920" height="1080">
      <Representation id="v0" bandwidth="5000000"/>
    </AdaptationSet></Period></MPD>`;

  const [only] = parseDashManifest(mpd, 'https://cdn.example.com/d/m.mpd');

  assert.equal(only.height, 1080);
  assert.equal(only.label, '1080p · 5.0 Mbps');
});

test('a Representation overrides an inherited dimension', () => {
  const mpd = `<MPD><Period>
    <AdaptationSet mimeType="video/mp4" width="1920" height="1080">
      <Representation id="v0" bandwidth="5000000"/>
      <Representation id="v1" width="1280" height="720" bandwidth="2500000"/>
    </AdaptationSet></Period></MPD>`;

  assert.deepEqual(parseDashManifest(mpd, 'https://x/m.mpd').map((v) => v.height), [1080, 720]);
});

test('maxWidth and maxHeight are used when width and height are absent', () => {
  const mpd = `<MPD><Period>
    <AdaptationSet mimeType="video/mp4" maxWidth="1920" maxHeight="1080">
      <Representation id="v0" bandwidth="5000000"/>
    </AdaptationSet></Period></MPD>`;

  assert.equal(parseDashManifest(mpd, 'https://x/m.mpd')[0].height, 1080);
});

test('a DASH variant carries no per-variant URL', () => {
  // Unlike HLS there is no separate playlist per quality; the download target
  // is the manifest plus a selector. Duplicating the manifest URL on every row
  // would read as though each had its own.
  const variants = parseDashManifest(fixture('manifest.mpd'), 'https://x/m.mpd');

  assert.ok(variants.every((v) => v.url === null));
});

test('describeVariant leads with the height when there is one', () => {
  assert.equal(
    describeVariant({ kind: 'video', width: 1920, height: 1080, bandwidth: 5000000 }),
    '1080p · 5.0 Mbps'
  );
});

test('a sound-only HLS variant is not called a video', () => {
  const master = [
    '#EXTM3U',
    '#EXT-X-STREAM-INF:BANDWIDTH=658000,CODECS="mp4a.40.2,avc1.42C01F",RESOLUTION=1280x720', 'v.m3u8',
    '#EXT-X-STREAM-INF:BANDWIDTH=300000', 'unknown.m3u8',
    '#EXT-X-STREAM-INF:BANDWIDTH=136000,CODECS="mp4a.40.2"', 'a.m3u8'
  ].join('\n');
  assert.deepEqual(parseHlsMaster(master, MASTER_URL).map((v) => v.label), ['720p · 658 kbps', 'video · 300 kbps', 'audio only · 136 kbps']);
});

test('describeVariant falls back to bandwidth alone', () => {
  assert.equal(
    describeVariant({ kind: 'audio', width: null, height: null, bandwidth: 128000 }),
    'audio · 128 kbps'
  );
});

test('describeVariant tolerates a variant with neither', () => {
  assert.equal(describeVariant({ kind: 'video', width: null, height: null, bandwidth: null }), 'video');
});

test('parseHlsMaster returns SUBTITLES renditions as subtitle tracks', () => {
  const text = [
    '#EXTM3U',
    '#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="sub",NAME="Thai",LANGUAGE="th",URI="th.m3u8"',
    '#EXT-X-MEDIA:TYPE=CLOSED-CAPTIONS,GROUP-ID="cc",NAME="CC",LANGUAGE="en",INSTREAM-ID="CC1"',
    '#EXT-X-STREAM-INF:BANDWIDTH=1,RESOLUTION=1280x720',
    'v.m3u8',
    ''
  ].join('\n');
  const tracks = parseHlsMaster(text, MASTER_URL).filter((v) => v.kind === 'subtitle');

  assert.equal(tracks.length, 1);
  assert.equal(trackSelector(tracks[0]), 'lang="th":for=best');
});

test('parseDashManifest classes text AdaptationSets as subtitles, after audio', () => {
  const mpd = '<MPD>'
    + '<AdaptationSet contentType="text" mimeType="application/ttml+xml" lang="th"><Representation bandwidth="1000"/></AdaptationSet>'
    + '<AdaptationSet mimeType="audio/mp4" lang="en"><Representation bandwidth="128000"/></AdaptationSet>'
    + '<AdaptationSet mimeType="video/mp4"><Representation bandwidth="500000" height="720"/></AdaptationSet>'
    + '</MPD>';

  assert.deepEqual(parseDashManifest(mpd, MASTER_URL).map((v) => v.kind), ['video', 'audio', 'subtitle']);
});

// --- The --select-video expression of one rendition, checked against engine 0.6.0 ---

/** What the engine does with a filter: res is a regular expression, bwMin/bwMax are Kbps. */
function engineKeeps(selector, { resolution, bandwidth }) {
  const res = /res="([^"]*)"/.exec(selector);
  const min = /bwMin=(\d+)/.exec(selector);
  const max = /bwMax=(\d+)/.exec(selector);
  return (!res || (resolution !== null && new RegExp(res[1]).test(resolution))) &&
    (!min || bandwidth >= Number(min[1]) * 1000) &&
    (!max || bandwidth <= Number(max[1]) * 1000);
}

test('picking a rendition selects that rendition and no other', () => {
  // `res="144*"` also matched 2560x1440, so a 144p pick downloaded 1440p; a 240p pick
  // took 1024x576, and the smaller of two 1080p renditions could not be picked at all.
  const ladder = [
    '#EXTM3U',
    ...[[8000000, '2560x1440'], [5000000, '1920x1080'], [2500500, '1920x1080'], [1200000, '1024x576'], [400000, '426x240'], [150000, '256x144']]
      .flatMap(([bw, res]) => [`#EXT-X-STREAM-INF:BANDWIDTH=${bw},RESOLUTION=${res}`, `${bw}.m3u8`])
  ].join('\n');
  const variants = parseHlsMaster(ladder, MASTER_URL);

  for (const picked of variants) {
    const kept = variants.filter((v) => engineKeeps(videoSelector(picked), { resolution: `${v.width}x${v.height}`, bandwidth: v.bandwidth }));
    assert.deepEqual(kept.map((v) => v.url), [picked.url], `picked ${picked.label}`);
  }
});

test('an HLS rendition carries its average bandwidth, the one the engine filters on', () => {
  const master = '#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=5123456,AVERAGE-BANDWIDTH=3900777,RESOLUTION=1920x1080\na.m3u8\n';
  const [variant] = parseHlsMaster(master, MASTER_URL);

  assert.equal(videoSelector(variant), 'res="1920x1080$":bwMin=3900:bwMax=3901');
});

test('a DASH size the engine does not read stays out of the filter', () => {
  // The engine takes width and height from the Representation only. A res filter on an
  // inherited size ended in "No stream found to download".
  const mpd = `<MPD><Period>
    <AdaptationSet mimeType="video/mp4" maxWidth="1920" maxHeight="1080">
      <Representation id="v0" bandwidth="5000000"/>
      <Representation id="v1" width="640" height="360" bandwidth="800000"/>
    </AdaptationSet></Period></MPD>`;

  assert.deepEqual(parseDashManifest(mpd, 'https://x/m.mpd').map(videoSelector), [
    'bwMin=5000:bwMax=5000',
    'res="640x360$":bwMin=800:bwMax=800'
  ]);
});

test('a rendition with nothing to tell it apart falls back to best', () => {
  assert.equal(videoSelector({ kind: 'video', width: null, height: null, bandwidth: null }), 'best');
});

test('separate audio and subtitle playlists carry their address', () => {
  const [audio] = parseHlsMaster(fixture('master.m3u8'), MASTER_URL).filter((v) => v.kind === 'audio');
  assert.equal(audio.url, 'https://cdn.example.com/hls/audio/en.m3u8');
});

test('the length of a video is read from each kind of manifest', () => {
  assert.deepEqual(parseTiming(fixture('media.m3u8')), { duration: 12, live: false });
  assert.deepEqual(parseTiming(fixture('manifest.ism')), { duration: 60, live: false });
  assert.deepEqual(parseTiming('<MPD type="static" mediaPresentationDuration="PT1H2M3.5S">'), { duration: 3723.5, live: false });
  assert.deepEqual(parseTiming("<MPD mediaPresentationDuration='P1DT1S'>"), { duration: 86401, live: false });
  assert.deepEqual(parseTiming('<SmoothStreamingMedia Duration="90" TimeScale="3">'), { duration: 30, live: false });
});

test('a list of qualities and a manifest without a length give none', () => {
  for (const text of [fixture('master.m3u8'), fixture('manifest.mpd'), '<SmoothStreamingMedia Duration="0">']) {
    assert.deepEqual(parseTiming(text), { duration: null, live: false });
  }
});

test('a broadcast has no length', () => {
  const window = '#EXTM3U\n#EXTINF:6,\na.ts\n';
  for (const text of [window, '<MPD type="dynamic" mediaPresentationDuration="PT5S">', '<SmoothStreamingMedia IsLive="TRUE" Duration="50">']) {
    assert.deepEqual(parseTiming(text), { duration: null, live: true });
  }
  assert.deepEqual(parseTiming(window.replace('#EXTINF', '#EXT-X-PLAYLIST-TYPE:VOD\n#EXTINF')), { duration: 6, live: false });
});

test('thumbnails and subtitles in MP4 are not qualities of the video', () => {
  const variants = parseDashManifest(`<MPD>
    <AdaptationSet mimeType="video/mp4"><Representation width="1920" height="1080" bandwidth="5000000"/></AdaptationSet>
    <AdaptationSet mimeType="image/jpeg"><Representation width="3200" height="1800" bandwidth="12000"/></AdaptationSet>
    <AdaptationSet mimeType="application/mp4" lang="en"><Representation codecs="stpp" bandwidth="1000"/></AdaptationSet>
  </MPD>`, 'https://cdn.example.com/a.mpd');
  assert.deepEqual(variants.map((v) => [v.kind, v.height]), [['video', 1080], ['subtitle', null]]);
});

test('a DASH length written with empty years and months is read', () => {
  const lengthOf = (d) => parseTiming(`<MPD type="static" mediaPresentationDuration="${d}">`).duration;
  assert.equal(lengthOf('P0Y0M0DT0H3M30.000S'), 210);
  assert.equal(lengthOf('PT3M'), 180);
  assert.equal(lengthOf('P1DT1S'), 86401);
});
