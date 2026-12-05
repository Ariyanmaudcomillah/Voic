export interface RepoFileItem {
  path: string;
  size: number;
  category: string;
  content: string;
}

export interface ManifestModel {
  id: string;
  tier: string;
  fileName: string;
  expectedSizeBytes: number;
  sha256: string;
  sha1: string;
  minimumRamMb: number;
  license: string;
  isRecommended: boolean;
  isSharedMultilingual: boolean;
  supportedLanguageCodes: string[];
}

export interface RepoSummaryData {
  zipSizeBytes: number;
  fileCount: number;
  manifest: {
    engine: string;
    recommendedWhisperCppTag: string;
    supportedLanguages: Array<{
      code: string;
      englishName: string;
      nativeName: string;
      scriptDirection: string;
    }>;
    models: ManifestModel[];
  };
  files: RepoFileItem[];
}

export function formatByteSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  const kb = bytes / 1024;
  if (kb < 1024) return `${kb.toFixed(1)} KB`;
  const mb = kb / 1024;
  if (mb < 1024) return `${mb.toFixed(1)} MB`;
  return `${(mb / 1024).toFixed(2)} GB`;
}

export function filterRepoFiles(
  files: RepoFileItem[],
  query: string,
  category: string
): RepoFileItem[] {
  const q = query.trim().toLowerCase();
  return files.filter((f) => {
    const catMatch = category === 'all' || f.category === category;
    const textMatch = !q || f.path.toLowerCase().includes(q);
    return catMatch && textMatch;
  });
}

export function getFileCategories(files: RepoFileItem[]): string[] {
  const set = new Set<string>();
  for (const f of files) set.add(f.category);
  return ['all', ...Array.from(set).sort()];
}
