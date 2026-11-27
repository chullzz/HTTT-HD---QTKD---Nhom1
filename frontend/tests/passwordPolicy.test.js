import test from 'node:test';
import assert from 'node:assert/strict';
import { isStrongPassword } from '../src/services/passwordPolicy.js';
import { isAuthSessionEndpoint } from '../src/services/api.js';

test('isStrongPassword matches backend Unicode password policy', () => {
  assert.equal(isStrongPassword('Admin@123'), true);
  assert.equal(isStrongPassword('MậtKhẩu@1'), true);
  assert.equal(isStrongPassword('ábcdefg@1'), false);
  assert.equal(isStrongPassword('ÁBCDEFG@1'), false);
  assert.equal(isStrongPassword('Ábcdefg1'), false);
  assert.equal(isStrongPassword('Ab1@'), false);
});

test('isAuthSessionEndpoint only excludes login, refresh-token and logout from auto-refresh', () => {
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/login'), true);
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/refresh-token'), true);
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/logout'), true);
  assert.equal(isAuthSessionEndpoint('/api/v1/auth/change-password'), false);
  assert.equal(isAuthSessionEndpoint('/api/v1/users'), false);
});
