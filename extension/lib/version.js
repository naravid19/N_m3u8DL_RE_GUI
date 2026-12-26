/**
 * Single source of truth for the extension version.
 * Reads directly from manifest.json via chrome.runtime.getManifest().
 */
export function getExtensionVersion() {
  if (typeof chrome !== "undefined" && chrome?.runtime?.getManifest) {
    const manifest = chrome.runtime.getManifest();
    if (manifest && manifest.version) {
      return manifest.version;
    }
  }
  return "";
}

/**
 * Version of the files this extension was loaded from. The browser serves them
 * from disk, so after an update in place this is newer than the running version
 * until the extension reloads.
 */
export async function getVersionOnDisk() {
  try {
    const response = await fetch(chrome.runtime.getURL("manifest.json"));
    return JSON.parse(await response.text()).version || getExtensionVersion();
  } catch (err) {
    console.debug("[N-RE Stream Bridge] Could not read the version on disk:", err);
    return getExtensionVersion();
  }
}

/**
 * Whether the user updates this copy: an unpacked Chrome, Edge or Brave
 * extension. A store copy updates itself, and Firefox forgets an unpacked one
 * when it closes. getSelf() needs no permission.
 */
export async function isSelfManaged() {
  try {
    if (chrome.runtime.getManifest().browser_specific_settings) return false;
    return (await chrome.management.getSelf()).installType === "development";
  } catch (err) {
    console.debug("[N-RE Stream Bridge] Could not tell who updates this copy:", err);
    return false;
  }
}

