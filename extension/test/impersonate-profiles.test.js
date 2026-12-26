import { test } from 'node:test';
import assert from 'node:assert/strict';
import { PROFILES } from '../lib/impersonate-profiles.js';

test('PROFILES patterns are all valid regular expressions', () => {
  for (const entry of PROFILES) {
    assert.ok(entry.pattern, 'profile entry must have a pattern');
    assert.doesNotThrow(() => new RegExp(entry.pattern), `Pattern ${entry.pattern} must be valid RegExp`);
    assert.ok(Array.isArray(entry.profiles) && entry.profiles.length > 0, 'profiles must be a non-empty array');
  }
});

test('PROFILES have minVersion sorted in descending order within each entry', () => {
  for (const entry of PROFILES) {
    const versions = entry.profiles.map((p) => p.minVersion);
    for (let i = 1; i < versions.length; i++) {
      assert.ok(
        versions[i - 1] > versions[i],
        `minVersion in ${entry.pattern} must be strictly descending: ${versions[i - 1]} vs ${versions[i]}`
      );
    }
    assert.equal(versions[versions.length - 1], 0, `last profile in ${entry.pattern} should be fallback (minVersion 0)`);
  }
});
