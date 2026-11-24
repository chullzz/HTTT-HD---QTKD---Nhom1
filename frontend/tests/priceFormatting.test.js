import test from 'node:test';
import assert from 'node:assert/strict';
import { formatPrice } from '../src/services/priceFormatting.js';

test('largest supported price retains every digit and cent', () => {
  assert.equal(formatPrice('9999999999999999.99'), '9.999.999.999.999.999,99');
});

test('normal, whole and zero prices use consistent Vietnamese money formatting', () => {
  assert.equal(formatPrice('125000.50'), '125.000,50');
  assert.equal(formatPrice('25000'), '25.000,00');
  assert.equal(formatPrice('0.00'), '0,00');
  assert.equal(formatPrice(null), '—');
});
