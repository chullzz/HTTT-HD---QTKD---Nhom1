// Business dates are calendar days, not moments in the viewer's time zone.
export function formatDate(value, fallback = '—') {
  const match = /^(\d{4})-(\d{2})-(\d{2})(?:T|$)/.exec(value ?? '');
  if (!match) return fallback;
  const [, year, month, day] = match;
  const date = new Date(match[0].slice(0, 10));
  if (Number.isNaN(date.getTime()) || date.getUTCDate() !== Number(day)) return fallback;
  return `${day}/${month}/${year}`;
}
