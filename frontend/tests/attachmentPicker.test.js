import test from 'node:test';
import assert from 'node:assert/strict';
import { takePickedFiles } from '../src/services/attachmentPicker.js';

// Giống trình duyệt: files là danh sách "sống", đặt value = '' thì danh sách thành rỗng.
function fakeFileInput(fileNames) {
  let files = fileNames.map((name) => ({ name, size: 10 }));
  return {
    get files() { return files; },
    get value() { return files.length ? `C:\\fakepath\\${files[0].name}` : ''; },
    set value(text) { if (text === '') files = []; }
  };
}

test('picked files survive resetting the input', () => {
  const input = fakeFileInput(['phu-luc.pdf', 'bien-ban.docx']);

  const picked = takePickedFiles(input);

  assert.deepEqual(picked.map((file) => file.name), ['phu-luc.pdf', 'bien-ban.docx']);
  assert.equal(input.files.length, 0);
  assert.equal(input.value, '');
});

test('input without files gives an empty list', () => {
  assert.deepEqual(takePickedFiles(fakeFileInput([])), []);
  assert.deepEqual(takePickedFiles(null), []);
});
