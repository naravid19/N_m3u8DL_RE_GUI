import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { getExtensionVersion, getVersionOnDisk, isSelfManaged } from '../lib/version.js';
import { installFakeChrome } from './helpers/fake-chrome.js';

test('getExtensionVersion reads from chrome.runtime.getManifest() when available', () => {
  const origChrome = globalThis.chrome;
  try {
    globalThis.chrome = {
      runtime: {
        getManifest: () => ({ version: '1.3.0' })
      }
    };
    assert.equal(getExtensionVersion(), '1.3.0');
  } finally {
    globalThis.chrome = origChrome;
  }
});

test('getExtensionVersion returns empty string when chrome runtime is unavailable', () => {
  const origChrome = globalThis.chrome;
  try {
    globalThis.chrome = undefined;
    assert.equal(getExtensionVersion(), '');
  } finally {
    globalThis.chrome = origChrome;
  }
});

test('manifest.json and package.json version stay synchronized', () => {
  const manifest = JSON.parse(readFileSync(new URL('../manifest.json', import.meta.url), 'utf8'));
  const pkg = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'));

  assert.equal(manifest.version, '1.4.7');
  assert.equal(pkg.version, '1.4.7');
  assert.equal(manifest.version, pkg.version);
});


test('getVersionOnDisk reads the files, not the running manifest, and falls back to it', async () => {
  const fake = installFakeChrome(); // runs as 1.3.0
  fake.setResourceText('manifest.json', '{ "version": "1.4.8" }');
  assert.equal(await getVersionOnDisk(), '1.4.8');

  fake.setResourceMissing('manifest.json');
  assert.equal(await getVersionOnDisk(), '1.3.0');
});

test('only an unpacked Chromium extension is for the user to update', async () => {
  installFakeChrome();
  const installed = (installType, manifest = {}) => {
    chrome.runtime.getManifest = () => ({ version: '1.3.0', ...manifest });
    chrome.management = { getSelf: async () => ({ installType }) };
    return isSelfManaged();
  };

  assert.equal(await installed('development'), true);
  assert.equal(await installed('normal'), false, 'a store updates it');
  assert.equal(await installed('development', { browser_specific_settings: {} }), false, 'Firefox forgets it on close');
  delete chrome.management;
  assert.equal(await isSelfManaged(), false);
});
