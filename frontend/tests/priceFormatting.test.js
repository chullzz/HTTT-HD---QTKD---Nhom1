import test from 'node:test';
import assert from 'node:assert/strict';
import { formatPrice, formatMoney, parseMoney } from '../src/services/priceFormatting.js';

test('largest supported price retains every digit and cent', () => {
  assert.equal(formatPrice('9999999999999999.99'), '9.999.999.999.999.999,99');
});

test('normal, whole and zero prices use consistent Vietnamese money formatting', () => {
  assert.equal(formatPrice('125000.50'), '125.000,50');
  assert.equal(formatPrice('25000'), '25.000,00');
  assert.equal(formatPrice('0.00'), '0,00');
  assert.equal(formatPrice(null), '—');
});

test('Vietnamese amounts preserve precision and distinguish grouping from decimals', () => {
  assert.equal(parseMoney('1.000'), '1000');
  assert.equal(parseMoney(' 1.234.567,89 '), '1234567.89');
  assert.equal(parseMoney('1250.50'), '1250.50');
  assert.equal(parseMoney('0,25'), '0.25');
  for (const invalid of ['12.34.000', '1,234', '-1', '1e3', '']) assert.equal(parseMoney(invalid), null);
  assert.equal(formatMoney('9999999999999999.99'), '9.999.999.999.999.999,99 ₫');
  assert.equal(formatMoney('1000', 'USD'), '1.000,00 USD');
  assert.equal(formatMoney(null), '—');
});

test('business dates keep the calendar day and pad day and month', async () => {
  const { formatDate } = await import('../src/services/dateFormatting.js');
  assert.equal(formatDate('2026-03-01T00:00:00Z'), '01/03/2026');
  assert.equal(formatDate(null), '—');
  assert.equal(formatDate('invalid'), '—');
});
