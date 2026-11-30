import test from 'node:test';
import assert from 'node:assert/strict';
import { PASSWORD_HINT, isStrongPassword } from '../src/services/passwordPolicy.js';
import { isAuthSessionEndpoint } from '../src/services/api.js';

test('isStrongPassword matches backend Unicode password policy', () => {
  assert.equal(isStrongPassword('Admin@123'), true);
  assert.equal(isStrongPassword('MậtKhẩu@1'), true);
  assert.equal(isStrongPassword('ábcdefg@1'), false);
  assert.equal(isStrongPassword('ÁBCDEFG@1'), false);
  assert.equal(isStrongPassword('Ábcdefg1'), false);
  assert.equal(isStrongPassword('Ab1@'), false);
});

test('isStrongPassword treats letter-numbers like the backend, not as a special character', () => {
  // Ⅷ (U+2167) là LetterNumber (Nl) và ½ (U+00BD) là Number, Other (No).
  // char.IsLetterOrDigit của .NET không tính hai nhóm này là chữ số, nên backend coi chúng
  // là ký tự đặc biệt; frontend phải khớp bằng [^\p{L}\p{Nd}] thay vì [^\p{L}\p{N}].
  assert.equal(isStrongPassword('Abcdefg1Ⅷ'), true);
  assert.equal(isStrongPassword('Abcdefg1½'), true);
});

test('isStrongPassword enforces the 100 character limit and the hint states it', () => {
  const base = 'Aa1@';
  assert.equal(isStrongPassword(base + 'x'.repeat(96)), true);   // 100 ký tự
  assert.equal(isStrongPassword(base + 'x'.repeat(97)), false);  // 101 ký tự
  assert.match(PASSWORD_HINT, /100/);
});

test('isAuthSessionEndpoint only excludes login, refresh-token and logout from auto-refresh', () => {
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/login'), true);
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/refresh-token'), true);
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/logout'), true);
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/change-password'), false);
  assert.equal(isAuthSessionEndpoint('/api/v1/users'), false);
});
