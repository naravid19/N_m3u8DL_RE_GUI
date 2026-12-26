/**
 * What to update: the latest release on GitHub, and which part is behind it.
 */

export function compareVersions(a, b) {
  const partsA = (a || "").replace(/^v/i, "").split(".").map(Number);
  const partsB = (b || "").replace(/^v/i, "").split(".").map(Number);
  for (let i = 0; i < Math.max(partsA.length, partsB.length); i++) {
    const numA = Number.isFinite(partsA[i]) ? partsA[i] : 0;
    const numB = Number.isFinite(partsB[i]) ? partsB[i] : 0;
    if (numA > numB) return 1;
    if (numA < numB) return -1;
  }
  return 0;
}

const RELEASES_URL = "https://github.com/naravid19/N_m3u8DL_RE_GUI/releases/latest";
const CHECK_FAILED = { status: "check-failed", latestVersion: "", releaseUrl: "" };

/** Apps up to this release answer the ping without telling their version. */
const LAST_SILENT_APP = "2.1.8";

/**
 * Reads the latest release from where releases/latest redirects to: no API, no rate limit.
 * @returns {Promise<{ status: 'ok' | 'check-failed', latestVersion: string, releaseUrl: string }>}
 */
export async function fetchLatestRelease({ fetchFn = fetch } = {}) {
  try {
    let response;
    try {
      response = await fetchFn(RELEASES_URL, { method: "HEAD", redirect: "follow", signal: AbortSignal.timeout(5000) });
    } catch (headErr) {
      console.debug("HEAD request failed, trying default fetch", headErr);
      response = await fetchFn(RELEASES_URL, { redirect: "follow", signal: AbortSignal.timeout(5000) });
    }

    // Strict 3-component semantic version tag match
    const releaseUrl = response?.url || "";
    const match = releaseUrl.match(/\/tag\/v?([0-9]+\.[0-9]+\.[0-9]+)(?:[/?#]|$)/);
    return match ? { status: "ok", latestVersion: `v${match[1]}`, releaseUrl } : { ...CHECK_FAILED };
  } catch (err) {
    console.debug("Update check failed:", err);
    return { ...CHECK_FAILED };
  }
}

/**
 * The one update worth telling about, or null.
 *
 * The app and the extension update separately: Firefox updates the add-on by
 * itself, an unpacked extension follows the app folder. So each is compared
 * with its own running version, never with the release the other came with.
 *
 * @param {object} state
 * @param {{ version: string|null, extension: string|null }|null} state.app what the linked app reports; null when not linked
 * @param {string|null} state.suiteVersion the app release this extension was packaged with
 * @param {string} state.running version of the running extension
 * @param {string} state.onDisk version of the files it was loaded from
 * @param {boolean} state.selfManaged loaded unpacked, so no store updates it
 * @param {{ latestVersion: string, releaseUrl: string }|null} state.latest null while GitHub has not answered
 * @returns {{ kind: 'reload' | 'load', version: string } | { kind: 'app', version: string, url: string } | null}
 */
export function updateNotice({ app, suiteVersion, running, onDisk, selfManaged, latest }) {
  if (selfManaged && compareVersions(onDisk, running) > 0) {
    return { kind: "reload", version: `v${onDisk}` };
  }

  const installed = app ? app.version || LAST_SILENT_APP : suiteVersion;
  if (installed && latest?.latestVersion && compareVersions(latest.latestVersion, installed) > 0) {
    return { kind: "app", version: latest.latestVersion, url: latest.releaseUrl };
  }

  if (selfManaged && app?.extension && compareVersions(app.extension, running) > 0) {
    return { kind: "load", version: `v${app.extension}` };
  }
  return null;
}
