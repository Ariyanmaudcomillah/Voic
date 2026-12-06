import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { formatByteSize, filterRepoFiles, getFileCategories, type RepoSummaryData } from './repoData';

const summaryPath = path.resolve(process.cwd(), 'src/data/repoSummary.json');
const summary: RepoSummaryData = JSON.parse(fs.readFileSync(summaryPath, 'utf-8'));

test('repository index contains 4 supported languages and valid multilingual/Bangla models', () => {
  assert.equal(summary.manifest.supportedLanguages.length, 4);
  const codes = summary.manifest.supportedLanguages.map((l) => l.code).sort();
  assert.deepEqual(codes, ['ar', 'bn', 'en', 'ur']);
  assert.ok(summary.manifest.models.length >= 4);
  assert.ok(summary.manifest.models.some((m) => m.isSharedMultilingual));
  assert.ok(summary.manifest.models.some((m) => m.id === 'whisper-bengali-medium-q4'));
  for (const model of summary.manifest.models) {
    assert.ok(model.supportedLanguageCodes.length >= 1);
    assert.ok(model.sha256 || model.sha1);
  }
});

test('filterRepoFiles narrows files by query and category', () => {
  const workflows = filterRepoFiles(summary.files, 'release', '.github');
  assert.equal(workflows.length, 1);
  assert.equal(workflows[0].path, '.github/workflows/release.yml');

  const categories = getFileCategories(summary.files);
  assert.ok(categories.includes('src'));
  assert.ok(categories.includes('.github'));
});

test('formatByteSize formats bytes human-readably', () => {
  assert.equal(formatByteSize(512), '512 B');
  assert.equal(formatByteSize(147951465), '141.1 MB');
});
