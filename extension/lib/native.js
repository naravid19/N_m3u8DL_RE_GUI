/**
 * The only module that talks to the desktop GUI.
 *
 * The payload is exactly the text `📋 Copy as cURL` puts on the clipboard, so
 * the GUI parses it with the same code either way and there is no second wire
 * format to keep in sync.
 */

export const NATIVE_HOST = 'com.nm3u8dlre.gui';

function send(message, runtime) {
  return new Promise((resolve) => {
    try {
      runtime.sendNativeMessage(NATIVE_HOST, message, (response) => {
        // A host that was never registered — the usual case before the GUI
        // has been run once — surfaces here, not as a thrown error.
        if (runtime.lastError) {
          resolve({ ok: false, reason: 'unavailable' });
          return;
        }
        if (response && response.ok) {
          resolve({ ...response, ok: true });
          return;
        }
        resolve({ ok: false, reason: (response && response.error) || 'rejected' });
      });
    } catch {
      resolve({ ok: false, reason: 'unavailable' });
    }
  });
}

/** Hands one captured stream to the GUI, which queues and downloads it. */
export function sendToGui(payload, runtime = chrome.runtime) {
  return send({ type: 'capture', payload }, runtime);
}

const asVersion = (value) => (/^\d+(\.\d+){1,3}$/.test(value) ? String(value) : null);

/**
 * The linked GUI: its version and the version of the extension in its folder,
 * each null when it does not tell (2.1.8 and older), and whether its window is
 * closed. Null when the GUI is not installed and registered. Sends no payload, so probing can never queue a
 * download by accident.
 */
export async function getApp(runtime = chrome.runtime) {
  const reply = await send({ type: 'ping' }, runtime);
  return reply.ok ? { version: asVersion(reply.version), extension: asVersion(reply.extension), closed: reply.running === false } : null;
}

/**
 * Sends payloads one at a time, in order, and returns one result per payload it
 * tried. Stops at the first 'unavailable': the host is gone and every later send
 * would fail the same way.
 */
export async function sendEach(payloads, send) {
  const results = [];
  for (const payload of payloads) {
    let result;
    try {
      result = await send(payload);
    } catch (err) {
      result = { ok: false, reason: (err && err.message) || 'error' };
    }
    results.push(result);
    if (!result || (!result.ok && result.reason === 'unavailable')) break;
  }
  return results;
}

/** Hands a whole selection to the GUI; see sendEach. */
export function sendAllToGui(payloads, runtime = chrome.runtime) {
  return sendEach(payloads, (payload) => sendToGui(payload, runtime));
}
