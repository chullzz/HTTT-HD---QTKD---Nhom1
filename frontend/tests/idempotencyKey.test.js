import test from 'node:test';
import assert from 'node:assert/strict';
import { newIdempotencyKey } from '../src/services/idempotencyKey.js';

const UUID_V4 = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;

test('each key is a different UUID', () => {
  const first = newIdempotencyKey();
  assert.match(first, UUID_V4);
  assert.notEqual(first, newIdempotencyKey());
});

test('still generates a UUID when crypto.randomUUID is missing (plain HTTP)', (t) => {
  Object.defineProperty(crypto, 'randomUUID', { value: undefined, configurable: true });
  t.after(() => { delete crypto.randomUUID; });
  const first = newIdempotencyKey();
  assert.match(first, UUID_V4);
  assert.notEqual(first, newIdempotencyKey());
});
