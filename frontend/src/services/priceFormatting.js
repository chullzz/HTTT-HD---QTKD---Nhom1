// Money is an invariant decimal string from the API; converting it to Number loses cents.
export function formatPrice(value) {
  const raw = String(value ?? '');
  if (!/^\d+(\.\d{1,2})?$/.test(raw)) return '—';
  const [integer, fraction = ''] = raw.split('.');
  return `${integer.replace(/\B(?=(\d{3})+(?!\d))/g, '.')},${fraction.padEnd(2, '0')}`;
}

export function formatMoney(value, currency = 'VND') {
  const amount = formatPrice(value);
  if (amount === '—') return amount;
  return `${amount} ${currency === 'VND' ? '₫' : currency}`;
}

// Vietnamese grouping, or an ungrouped decimal from the API. Never round via Number.
export function parseMoney(input) {
  const text = String(input ?? '').trim();
  if (/^\d{1,3}(?:\.\d{3})+(?:,\d{1,2})?$/.test(text)) {
    return text.replaceAll('.', '').replace(',', '.');
  }
  return /^\d+(?:[.,]\d{1,2})?$/.test(text) ? text.replace(',', '.') : null;
}
