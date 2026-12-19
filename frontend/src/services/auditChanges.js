function isPlainObject(value) {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

export function formatChangeValue(val) {
  if (val === undefined) return '—';
  if (val === null) return 'null';
  if (typeof val === 'string') return val;
  if (typeof val === 'number' || typeof val === 'boolean') return String(val);
  return JSON.stringify(val);
}

export function parseChanges(changesJson) {
  if (!changesJson) return null;
  try {
    const parsed = typeof changesJson === 'string' ? JSON.parse(changesJson) : changesJson;
    if (!isPlainObject(parsed)) return null;

    // Cấu trúc diff { before: { ... }, after: { ... } } (dùng bởi ApplyAddendum, UpdateAddendum)
    const keys = Object.keys(parsed);
    if (
      keys.length === 2
      && keys.every((k) => k === 'before' || k === 'after')
      && isPlainObject(parsed.before)
      && isPlainObject(parsed.after)
    ) {
      const fields = Array.from(new Set([...Object.keys(parsed.before), ...Object.keys(parsed.after)]));
      return fields.map((field) => ({
        field,
        oldValue: formatChangeValue(parsed.before[field]),
        newValue: formatChangeValue(parsed.after[field]),
      }));
    }

    // Cấu trúc diff { field: { old: val, new: val } } hoặc { field: { new: val } }
    return Object.entries(parsed).map(([key, val]) => {
      if (isPlainObject(val) && ('old' in val || 'new' in val)) {
        return {
          field: key,
          oldValue: formatChangeValue(val.old),
          newValue: formatChangeValue(val.new),
        };
      }
      return {
        field: key,
        oldValue: '—',
        newValue: formatChangeValue(val),
      };
    });
  } catch {
    return null;
  }
}
