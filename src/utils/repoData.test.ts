import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { formatByteSize, filterRepoFiles, getFileCategories, type RepoSummaryData } from './repoData';

const summaryPath = path.resolve(process.cwd(), 'src/data/repoSummary.json');
const summary: RepoSummaryData = JSON.parse(fs.readFileSync(summaryPath, 'utf-8'));

test('repository index contains Bangla-only language and valid Bengali models', () => {
  assert.equal(summary.manifest.supportedLanguages.length, 1);
  const codes = summary.manifest.supportedLanguages.map((l) => l.code);
  assert.deepEqual(codes, ['bn']);
  assert.equal(summary.manifest.models.length, 4);
  const recommended = summary.manifest.models.find((m) => m.id === 'whisper-bengali-medium-q4');
  assert.ok(recommended);
  assert.equal(recommended.isRecommended, true);
  assert.ok(!summary.manifest.models.some((m) => m.id === 'whisper-tiny' || m.id === 'whisper-base'));
  for (const model of summary.manifest.models) {
    assert.deepEqual(model.supportedLanguageCodes, ['bn']);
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
