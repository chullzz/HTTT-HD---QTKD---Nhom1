import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  DRAFT_TTL_MS,
  draftStorageKey,
  formatDraftTime,
  purgeExpiredDrafts,
  readDraft,
  sanitizeDraftValues,
  serializeFormValues,
  writeDraft,
} from '../../src/services/formDraftStorage';

beforeEach(() => localStorage.clear());

describe('draftStorageKey', () => {
  it('separates users, forms, records and new records', () => {
    const keys = [
      draftStorageKey('u1', 'contract', 'c1'),
      draftStorageKey('u2', 'contract', 'c1'),
      draftStorageKey('u1', 'addendum', 'c1'),
      draftStorageKey('u1', 'contract', 'c2'),
      draftStorageKey('u1', 'contract', null),
      draftStorageKey('u1:contract', 'x', 'c1'),
    ];
    expect(new Set(keys).size).toBe(keys.length);
    expect(draftStorageKey('u1', 'contract', undefined)).toBe(draftStorageKey('u1', 'contract', ''));
  });
});

describe('sanitizeDraftValues', () => {
  it('drops password fields and excluded fields at any depth', () => {
    const { values } = sanitizeDraftValues(
      { name: 'A', password: '1', account: { newPassword: '2', mat_khau: '3', email: 'a@b.c' }, taxCode: '9' },
      ['taxCode'],
    );
    expect(values).toEqual({ name: 'A', account: { email: 'a@b.c' } });
  });

  it('keeps only the names of files', () => {
    const { values, fileNames } = sanitizeDraftValues({
      name: 'A',
      files: [new File(['x'], 'hop-dong.pdf'), new File(['y'], 'phu-luc.pdf')],
      logo: new File(['z'], 'logo.png'),
    });
    expect(values).toEqual({ name: 'A', files: [] });
    expect(fileNames).toEqual(['hop-dong.pdf', 'phu-luc.pdf', 'logo.png']);
  });
});

describe('read and write', () => {
  it('round-trips a draft and expires it after 7 days', () => {
    writeDraft('k', { name: 'A' }, { now: 1000 });
    expect(readDraft('k', 1000 + DRAFT_TTL_MS - 1)).toEqual({ savedAt: 1000, values: { name: 'A' }, fileNames: [] });
    expect(readDraft('k', 1000 + DRAFT_TTL_MS)).toBeNull();
    expect(localStorage.getItem('k')).toBeNull();
  });

  it('ignores and removes corrupted drafts', () => {
    localStorage.setItem('k', '{broken');
    expect(readDraft('k')).toBeNull();
    expect(localStorage.getItem('k')).toBeNull();
  });

  it('purges only expired drafts and never touches other keys', () => {
    const now = Date.now();
    writeDraft(draftStorageKey('u1', 'a', null), { x: 1 }, { now: now - DRAFT_TTL_MS });
    writeDraft(draftStorageKey('u2', 'a', null), { x: 2 }, { now });
    localStorage.setItem('qtkd.accessToken', 'token');
    purgeExpiredDrafts(now);
    expect(Object.keys(localStorage).sort()).toEqual([draftStorageKey('u2', 'a', null), 'qtkd.accessToken'].sort());
  });

  it('reports a failed write instead of throwing', () => {
    const spy = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => { throw new Error('QuotaExceededError'); });
    expect(writeDraft('k', { name: 'A' })).toBeNull();
    spy.mockRestore();
  });
});

it('compares files by identity, not as empty objects', () => {
  const one = serializeFormValues({ files: [new File(['x'], 'a.pdf', { lastModified: 1 })] });
  const two = serializeFormValues({ files: [new File(['x'], 'b.pdf', { lastModified: 1 })] });
  expect(one).not.toBe(two);
});

it('shows the time, and the date when the draft is not from today', () => {
  const now = new Date(2026, 11, 26, 16, 0).getTime();
  expect(formatDraftTime(new Date(2026, 11, 26, 9, 5).getTime(), now)).toBe('09:05');
  expect(formatDraftTime(new Date(2026, 11, 24, 14, 5).getTime(), now)).toBe('14:05 ngày 24/12/2026');
});
