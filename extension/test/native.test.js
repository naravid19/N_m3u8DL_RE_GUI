import { test } from 'node:test';
import assert from 'node:assert/strict';
import { sendToGui, getApp, NATIVE_HOST } from '../lib/native.js';

function fakeRuntime({ response, lastError, throws } = {}) {
  return {
    lastError,
    sendNativeMessage(host, message, callback) {
      if (throws) throw new Error('no such host');
      this.lastHost = host;
      this.lastMessage = message;
      callback(response);
    }
  };
}

test('sends the payload to the pinned host name', async () => {
  const runtime = fakeRuntime({ response: { ok: true } });
  await sendToGui('curl https://x/y.m3u8', runtime);

  assert.equal(runtime.lastHost, NATIVE_HOST);
  assert.equal(runtime.lastMessage.type, 'capture');
  assert.equal(runtime.lastMessage.payload, 'curl https://x/y.m3u8');
});

test('reports success when the host acknowledges', async () => {
  const result = await sendToGui('payload', fakeRuntime({ response: { ok: true } }));
  assert.deepEqual(result, { ok: true });
});

test('a missing host is unavailable, not an error', async () => {
  // The GUI has never been run, so nothing registered the host. The popup
  // must fall back to Copy as cURL rather than showing a failure.
  const result = await sendToGui('payload', fakeRuntime({ lastError: { message: 'not found' } }));
  assert.equal(result.ok, false);
  assert.equal(result.reason, 'unavailable');
});

test('a throwing sendNativeMessage is unavailable too', async () => {
  const result = await sendToGui('payload', fakeRuntime({ throws: true }));
  assert.equal(result.ok, false);
  assert.equal(result.reason, 'unavailable');
});

test('surfaces an error the host reports', async () => {
  const result = await sendToGui('payload', fakeRuntime({ response: { ok: false, error: 'empty payload' } }));
  assert.equal(result.ok, false);
  assert.equal(result.reason, 'empty payload');
});

test('a response-less host is rejected rather than treated as success', async () => {
  const result = await sendToGui('payload', fakeRuntime({ response: undefined }));
  assert.equal(result.ok, false);
});

test('getApp tells the versions the app reports and whether it is closed, and null when nothing answers', async () => {
  const answer = (response) => getApp(fakeRuntime({ response }));

  assert.deepEqual(await answer({ ok: true, version: '2.1.9', extension: '1.4.7' }), { version: '2.1.9', extension: '1.4.7', closed: false });
  assert.equal((await answer({ ok: true, running: true })).closed, false);
  assert.equal((await answer({ ok: true, running: false })).closed, true);
  assert.deepEqual(await answer({ ok: true }), { version: null, extension: null, closed: false }, '2.1.8 tells none of it');
  assert.deepEqual(await answer({ ok: true, version: 'nightly', extension: 7 }), { version: null, extension: null, closed: false });
  assert.equal(await getApp(fakeRuntime({ lastError: { message: 'x' } })), null);
});

test('the availability probe carries no payload to apply', async () => {
  // Probing must not queue a download as a side effect.
  const runtime = fakeRuntime({ response: { ok: true } });
  await getApp(runtime);

  assert.equal(runtime.lastMessage.type, 'ping');
  assert.equal(runtime.lastMessage.payload, undefined);
});

test('sendAllToGui sends in order and stops at the first unavailable', async () => {
  const { sendAllToGui } = await import('../lib/native.js');
  const sent = [];
  const runtime = {
    lastError: undefined,
    sendNativeMessage(_host, message, callback) {
      sent.push(message.payload);
      this.lastError = message.payload === 'b' ? { message: 'host gone' } : undefined;
      callback(message.payload === 'b' ? undefined : { ok: true });
    }
  };

  const results = await sendAllToGui(['a', 'b', 'c'], runtime);

  assert.deepEqual(sent, ['a', 'b']);
  assert.deepEqual(results, [{ ok: true }, { ok: false, reason: 'unavailable' }]);
});
