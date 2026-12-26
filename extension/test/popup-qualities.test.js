import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { functionBody } from './helpers/source.js';

// popup.js needs a live DOM, so these read the source; see popup-cta.test.js.
const popup = readFileSync(new URL('../popup/popup.js', import.meta.url), 'utf8');
const bodyOf = (name) => functionBody(popup, name);

test('Retry probes again instead of replaying the cached failure', () => {
  // probeVariants caches a failure for 30 s, so a plain re-probe answered Retry
  // with the very error it was retrying.
  assert.match(
    bodyOf('renderQualities'),
    /retryBtn\.addEventListener\('click', \(\) => loadQualities\([^;]*\{ fresh: true \}\)\)/
  );
  assert.match(bodyOf('loadQualities'), /probeVariants\(item, tabId, \{ fresh \}\)/);
});

test('a probe that finishes after a re-render paints the card now on screen', () => {
  // A detection can re-render the list while a probe (up to 8 s) is in flight. The
  // card the probe started with is then detached, so loadQualities paints none it
  // captured: it goes by way of the list, which knows the card on screen now.
  assert.doesNotMatch(bodyOf('loadQualities'), /renderQualities\(/);
  assert.match(bodyOf('loadQualities'), /renderStreams\(\{ rebuild: false \}\)/);
  assert.match(popup, /cardUpdates\.set\(item\.url, showFacts\)/);
});

test('manifests are read after the paint, and only for the tab in use', () => {
  const body = bodyOf('renderStreams');
  assert.ok(body.indexOf('paint(data') > 0 && body.indexOf('paint(data') < body.indexOf('readUnknown('));
  assert.match(body, /if \(currentView === 'current'\) \{\s*readUnknown\(/);
});
