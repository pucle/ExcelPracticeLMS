import test from 'node:test';
import assert from 'node:assert/strict';

// Pure logic mirrors of Web/src/utils/officeHost.ts (tested directly in Node without browser DOM)
function normalizeExamApp(rawApp = '', fallbackText = '') {
  const a = String(rawApp).trim().toLowerCase();
  if (['word', 'docx', 'mo-110', 'mo110'].includes(a)) return 'word';
  if (['powerpoint', 'ppt', 'pptx', 'mo-310', 'mo310'].includes(a)) return 'powerpoint';
  if (['excel', 'xlsx', 'mo-210', 'mo210'].includes(a)) return 'excel';
  const t = String(fallbackText).toLowerCase();
  if (t.includes('word') || t.includes('mo-110') || t.includes('mo110')) return 'word';
  if (t.includes('powerpoint') || t.includes('pptx') || t.includes('mo-310') || t.includes('mo310')) return 'powerpoint';
  return 'excel';
}

function checkHostExamMatch(host, examApp) {
  if (host === examApp) return { allowed: true };
  return {
    allowed: false,
    reason: `Host ${host} cannot open ${examApp} exam`,
  };
}

function hexLuminance(hex) {
  const clean = hex.replace('#', '').trim();
  const r = parseInt(clean.slice(0, 2), 16);
  const g = parseInt(clean.slice(2, 4), 16);
  const b = parseInt(clean.slice(4, 6), 16);
  return (0.299 * r + 0.587 * g + 0.114 * b) / 255;
}

test('normalizeExamApp maps aliases and exam codes accurately', () => {
  assert.equal(normalizeExamApp('MO-110'), 'word');
  assert.equal(normalizeExamApp('pptx'), 'powerpoint');
  assert.equal(normalizeExamApp('xlsx'), 'excel');
  assert.equal(normalizeExamApp('', 'Đề thi thử PowerPoint MO-310'), 'powerpoint');
  assert.equal(normalizeExamApp('', 'Tài liệu Word MO-110'), 'word');
  assert.equal(normalizeExamApp('', 'Đề cũ không ghi app'), 'excel');
});

test('checkHostExamMatch blocks mismatched subject and allows matching subject', () => {
  assert.equal(checkHostExamMatch('excel', 'excel').allowed, true);
  assert.equal(checkHostExamMatch('word', 'word').allowed, true);
  assert.equal(checkHostExamMatch('powerpoint', 'powerpoint').allowed, true);
  assert.equal(checkHostExamMatch('excel', 'word').allowed, false);
  assert.equal(checkHostExamMatch('word', 'powerpoint').allowed, false);
  assert.equal(checkHostExamMatch('powerpoint', 'excel').allowed, false);
});

test('Office theme luminance classifies Dark Gray / Black vs White accurately', () => {
  assert.ok(hexLuminance('#1E1E1E') < 0.45, 'Office Black should be dark');
  assert.ok(hexLuminance('#444444') < 0.45, 'Office Dark Gray should be dark');
  assert.ok(hexLuminance('#FFFFFF') >= 0.45, 'Office White should be light');
  assert.ok(hexLuminance('#F3F2F1') >= 0.45, 'Office Colorful should be light');
});
