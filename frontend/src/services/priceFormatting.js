// Money is an invariant decimal string from the API; converting it to Number loses cents.
export function formatPrice(value) {
  const raw = String(value ?? '');
  if (!/^\d+(\.\d{1,2})?$/.test(raw)) return '—';
  const [integer, fraction = ''] = raw.split('.');
  return `${integer.replace(/\B(?=(\d{3})+(?!\d))/g, '.')},${fraction.padEnd(2, '0')}`;
}
