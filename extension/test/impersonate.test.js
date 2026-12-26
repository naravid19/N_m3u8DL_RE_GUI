import { test } from 'node:test';
import assert from 'node:assert/strict';
import { resolveImpersonate } from '../lib/impersonate.js';

const win = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)';
const chromium = `${win} AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Safari/537.36`;

test('Chrome, Edge and Opera use the newest Chrome fingerprint', () => {
  // A numbered profile is a browser of years ago; `chrome` follows the installed curl_cffi.
  assert.equal(resolveImpersonate(chromium), 'chrome');
  assert.equal(resolveImpersonate(`${chromium} Edg/159.0.0.0`), 'chrome');
  assert.equal(resolveImpersonate(`${chromium} OPR/124.0.0.0`), 'chrome');
});

test('Firefox uses a Firefox fingerprint', () => {
  assert.equal(resolveImpersonate('Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:160.0) Gecko/20100101 Firefox/160.0'), 'firefox');
});

test('Safari uses a Safari fingerprint', () => {
  assert.equal(resolveImpersonate('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.2 Safari/605.1.15'), 'safari17_0');
});

test('an unknown or empty User-Agent falls back to chrome', () => {
  assert.equal(resolveImpersonate(''), 'chrome');
  assert.equal(resolveImpersonate(null), 'chrome');
  assert.equal(resolveImpersonate('CustomBot/1.0'), 'chrome');
});
