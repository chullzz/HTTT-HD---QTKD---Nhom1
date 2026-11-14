import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import React from 'react';
import { act, create } from 'react-test-renderer';
import { MemoryRouter } from 'react-router';
import ApprovalInstanceReview from './ApprovalInstanceReview.jsx';

let renderer;
let requests;
const originalFetch = globalThis.fetch;

beforeEach(() => {
  requests = [];
  const storage = new Map([['qtkd.devUserId', 'director']]);
  globalThis.localStorage = { getItem: (key) => storage.get(key), setItem: (key, value) => storage.set(key, value) };
  globalThis.window = new EventTarget();
  globalThis.document = { body: { style: {} } };
  globalThis.fetch = (url, options = {}) => new Promise((resolve) => requests.push({ url, options, resolve }));
});

afterEach(() => {
  act(() => renderer?.unmount());
  renderer = null;
  globalThis.fetch = originalFetch;
  delete globalThis.localStorage;
  delete globalThis.window;
  delete globalThis.document;
});

function details(id, { status = 'Running', actionable = true } = {}) {
  const step = {
    orderNo: 1, name: 'Ban Giám đốc', status: status === 'Running' ? 'InProgress' : 'Completed',
    approverNames: ['Giám đốc'], completedByName: null,
    completedAtUtc: null, action: null, reason: null,
  };
  return {
    instanceId: id, documentCode: `HD-${id}`, documentName: `Hợp đồng ${id}`, documentTypeName: 'Hợp đồng',
    fields: [], attachments: [], previousRounds: [],
    currentRound: { instanceId: id, status, submittedByName: 'Giám đốc', submittedAtUtc: '2026-11-14T01:00:00Z', steps: [step] },
    isActionable: actionable, statusMessage: actionable ? null : 'Lượt duyệt đã kết thúc, Hồ sơ không còn chờ xử lý.',
  };
}

function view(instanceId) {
  return <MemoryRouter><ApprovalInstanceReview instanceId={instanceId} /></MemoryRouter>;
}

async function mount(instanceId) {
  await act(async () => { renderer = create(view(instanceId)); });
}

async function reply(request, body, status = 200) {
  assert.ok(request, 'Expected an HTTP request');
  await act(async () => {
    request.resolve(new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } }));
    await new Promise(setImmediate);
  });
}

function text(node) {
  return typeof node === 'string' ? node : node.children.map(text).join('');
}

function approveButtons() {
  return renderer.root.findAllByType('button').filter((button) => /Phê duyệt hợp đồng/.test(text(button)));
}

function clickApprove() {
  act(() => { void approveButtons()[0].props.onClick(); });
}

test('a late response for A cannot replace B or change the document being approved', async () => {
  await mount('A');
  await act(async () => renderer.update(view('B')));
  await reply(requests[1], details('B'));
  await reply(requests[0], details('A'));

  assert.match(text(renderer.root.findByType('h1')), /Hợp đồng B/);
  assert.doesNotMatch(text(renderer.root.findByType('h1')), /Hợp đồng A/);
  clickApprove();
  assert.match(requests[2].url, /\/B\/decision$/);
});

test('a late failure for A cannot hide the successfully loaded B', async () => {
  await mount('A');
  await act(async () => renderer.update(view('B')));
  await reply(requests[1], details('B'));
  await reply(requests[0], { title: 'Không được xem hồ sơ A.' }, 403);

  assert.match(text(renderer.root.findByType('h1')), /Hợp đồng B/);
  assert.equal(approveButtons().length, 1);
});

test('a late response from the previous user cannot restore their approval buttons', async () => {
  await mount('A');
  act(() => {
    localStorage.setItem('qtkd.devUserId', 'viewer');
    window.dispatchEvent(new Event('dev-user-changed'));
  });
  assert.equal(requests[1].options.headers['X-Dev-User'], 'viewer');
  await reply(requests[1], details('A', { actionable: false }));
  await reply(requests[0], details('A'));

  assert.equal(approveButtons().length, 0);
});

test('409 reloads the current state and removes decisions for a completed round', async () => {
  await mount('A');
  await reply(requests[0], details('A'));
  clickApprove();
  await reply(requests[1], { title: 'Bước duyệt này đã được xử lý.' }, 409);

  assert.equal(requests.length, 3, '409 must trigger a fresh GET');
  assert.equal(approveButtons().length, 0, 'Do not offer actions while refreshing');
  await reply(requests[2], details('A', { status: 'Approved', actionable: false }));
  assert.equal(approveButtons().length, 0);
  assert.match(text(renderer.root), /Đã duyệt/);
  assert.match(text(renderer.root), /Bước duyệt này đã được xử lý/);
});

test('a failed refresh after 409 does not leave the stale decisions available', async () => {
  await mount('A');
  await reply(requests[0], details('A'));
  clickApprove();
  await reply(requests[1], { title: 'Bước duyệt này đã được xử lý.' }, 409);

  assert.equal(requests.length, 3, '409 must trigger a fresh GET');
  await reply(requests[2], { title: 'Không thể tải trạng thái mới.' }, 500);
  assert.equal(approveButtons().length, 0);
  assert.match(text(renderer.root), /Không thể tải trạng thái mới/);
});

for (const status of [200, 409]) {
  test(`a late decision response (${status}) for A cannot update B`, async () => {
    await mount('A');
    await reply(requests[0], details('A'));
    clickApprove();
    await act(async () => renderer.update(view('B')));
    await reply(requests[2], details('B'));
    await reply(requests[1], status === 200 ? details('A', { status: 'Approved', actionable: false }) : { title: 'Lỗi của A' }, status);

    assert.equal(requests.length, 3, 'Do not reload A after navigating to B');
    assert.match(text(renderer.root.findByType('h1')), /Hợp đồng B/);
    assert.doesNotMatch(text(renderer.root), /Thao tác thành công|Lỗi của A/);
    assert.equal(approveButtons()[0].props.disabled, false);
  });
}

for (const [label, decision] of [['Yêu cầu sửa', 'RequestRevision'], ['Từ chối', 'Reject']]) {
  test(`${decision} requires a reason and submits it for the visible round`, async () => {
    await mount('A');
    await reply(requests[0], details('A'));
    const button = renderer.root.findAllByType('button').find((candidate) => text(candidate) === label);
    act(() => button.props.onClick());

    const confirm = () => renderer.root.findAllByType('button').find((candidate) => /^Xác nhận/.test(text(candidate)));
    assert.equal(confirm().props.disabled, true);
    const reason = 'Cần điều chỉnh điều khoản thanh toán.';
    act(() => renderer.root.findByType('textarea').props.onChange({ target: { value: reason } }));
    assert.equal(confirm().props.disabled, false);
    act(() => confirm().props.onClick());

    assert.match(requests[1].url, /\/A\/decision$/);
    assert.deepEqual(JSON.parse(requests[1].options.body), { decision, reason });
  });
}
