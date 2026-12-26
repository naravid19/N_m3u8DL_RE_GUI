/**
 * User-Agent patterns mapped to the curl_cffi fingerprints the GUI offers.
 *
 * An ES module rather than a JSON import: `with { type: 'json' }` is Chrome
 * 123+, and needing it for one static table pushed the whole extension's
 * browser floor up by twelve versions for no functional gain.
 *
 * `chrome` and `firefox` follow the installed curl_cffi; a numbered profile stays
 * the browser of its year. Chrome, Edge, Brave and Opera are not listed: they
 * share one TLS stack, and `chrome`, the fallback, is the closest to all of them.
 * The profiles within each entry run highest-version-first, and the first whose
 * minVersion is met wins.
 */
export const PROFILES = [
  {
    pattern: 'Firefox/(\\d+)',
    profiles: [{ minVersion: 0, impersonate: 'firefox' }]
  },
  {
    pattern: 'Version/(\\d+).*Safari',
    profiles: [
      { minVersion: 17, impersonate: 'safari17_0' },
      { minVersion: 0, impersonate: 'chrome' }
    ]
  }
];
