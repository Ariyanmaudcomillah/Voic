import { useMemo, useState } from 'react';
import {
  CheckCircle2,
  Code2,
  Cpu,
  Download,
  FileCode2,
  FolderTree,
  Globe,
  HardDrive,
  Info,
  ShieldCheck,
  Terminal,
  AlertTriangle,
} from 'lucide-react';
import rawSummary from './data/repoSummary.json';
import {
  filterRepoFiles,
  formatByteSize,
  getFileCategories,
  type RepoFileItem,
  type RepoSummaryData,
} from './utils/repoData';

const summary = rawSummary as RepoSummaryData;

type TabId = 'overview' | 'compatibility' | 'files' | 'tests';

const COMPAT_ROWS = [
  {
    os: 'Windows 7 SP1 (x64 / x86)',
    dotnet: '.NET Framework 4.8 + KB4474419',
    engine: 'whisper.cpp v1.7.6 (_WIN32_WINNT=0x0601, /MT, SSE2 fallback)',
    audio: 'WASAPI Shared + WinMM fallback',
    status: 'Not tested (requires real Win7 VM)',
    statusTone: 'amber',
  },
  {
    os: 'Windows 8 / 8.1 (x64 / x86)',
    dotnet: '.NET Framework 4.8 (TLS 1.2 enabled)',
    engine: 'whisper.cpp v1.7.6 (/MT, SSE2 / AVX2)',
    audio: 'WASAPI Shared + WinMM fallback',
    status: 'Not tested (no CI runner)',
    statusTone: 'amber',
  },
  {
    os: 'Windows 10 (1809–22H2)',
    dotnet: '.NET Framework 4.8 built-in',
    engine: 'AVX2 + SSE2 dual DLL dispatch',
    audio: 'WASAPI Shared',
    status: 'Targeted in CI (windows-latest)',
    statusTone: 'blue',
  },
  {
    os: 'Windows 11 (22H2–24H2)',
    dotnet: '.NET Framework 4.8 + guarded DWM corners',
    engine: 'AVX2 + SSE2 dual DLL dispatch',
    audio: 'WASAPI Shared',
    status: 'Targeted in CI (windows-latest)',
    statusTone: 'blue',
  },
];

const ACCEPTANCE_ITEMS = [
  { id: 1, title: 'Application builds from repository', status: 'Not tested (Requires Windows CI)', ok: false },
  { id: 10, title: 'Bangla-only manifest (bn) & Bengali Whisper models', status: 'Passed (Validated)', ok: true },
  { id: 11, title: 'Model download & SHA-256 / SHA-1 verifier logic', status: 'Implemented (Run test.yml on Windows)', ok: false },
  { id: 17, title: 'Unicode SendInput + Clipboard fallback + UIPI check', status: 'Implemented (Run on Windows)', ok: false },
  { id: 21, title: 'GitHub Actions workflows (build, test, release) valid', status: 'Passed (YAML & structure validated)', ok: true },
  { id: 23, title: 'Windows 7–11 compatibility matrix & honest limits', status: 'Passed', ok: true },
];

export default function App() {
  const [activeTab, setActiveTab] = useState<TabId>('overview');
  const [searchQuery, setSearchQuery] = useState('');
  const [selectedCategory, setSelectedCategory] = useState('all');
  const [selectedFile, setSelectedFile] = useState<RepoFileItem>(
    () =>
      summary.files.find((f) => f.path.endsWith('MainWindow.xaml')) ??
      summary.files[0]
  );

  const categories = useMemo(() => getFileCategories(summary.files), []);
  const filteredFiles = useMemo(
    () => filterRepoFiles(summary.files, searchQuery, selectedCategory),
    [searchQuery, selectedCategory]
  );

  return (
    <div className="min-h-screen bg-[#f4f8ff] text-[#0f2547] font-sans">
      {/* Top Header */}
      <header className="bg-white border-b border-[#dbe7f8] sticky top-0 z-20">
        <div className="max-w-7xl mx-auto px-5 py-4 flex flex-wrap items-center justify-between gap-4">
          <div className="flex items-center gap-3">
            <div className="w-11 h-11 rounded-full bg-gradient-to-b from-[#208dff] to-[#0a61db] flex items-center justify-center text-white shadow-sm">
              <Cpu className="w-5 h-5" />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <h1 className="text-lg font-bold tracking-tight text-[#0c2244]">
                  Universal Voice Typing
                </h1>
                <span className="text-xs font-semibold px-2 py-0.5 rounded bg-[#eaf2ff] text-[#0f54bd] border border-[#cde0fa]">
                  Native Windows C# / C++ / WPF Repository
                </span>
              </div>
              <p className="text-xs text-[#4e688d]">
                Bangla Offline Voice Typing • Post-Speech Unicode &amp; Bijoy — Complete desktop source, workflows &amp; installer package
              </p>
            </div>
          </div>

          <div className="flex items-center gap-3">
            <a
              href="/UniversalVoiceTyping.zip"
              download="UniversalVoiceTyping.zip"
              className="inline-flex items-center gap-2 px-4 py-2.5 rounded-lg bg-gradient-to-b from-[#208dff] to-[#0a61db] text-white text-sm font-semibold shadow-sm hover:opacity-95 transition"
            >
              <Download className="w-4 h-4" />
              Download Repository ZIP ({formatByteSize(summary.zipSizeBytes)})
            </a>
          </div>
        </div>

        {/* Navigation Tabs */}
        <nav className="max-w-7xl mx-auto px-5 flex gap-1 overflow-x-auto" aria-label="Repository Sections">
          {(
            [
              ['overview', 'Overview & Assets', Info],
              ['compatibility', 'Compatibility & Models', HardDrive],
              ['files', `Repository Files (${summary.fileCount})`, FolderTree],
              ['tests', 'Test Report & GitHub', Terminal],
            ] as const
          ).map(([id, label, Icon]) => {
            const active = activeTab === id;
            return (
              <button
                key={id}
                type="button"
                onClick={() => setActiveTab(id)}
                className={`inline-flex items-center gap-2 px-4 py-2.5 text-sm font-semibold border-b-2 transition cursor-pointer whitespace-nowrap ${
                  active
                    ? 'border-[#117df6] text-[#0a61db]'
                    : 'border-transparent text-[#4e688d] hover:text-[#0f2547]'
                }`}
              >
                <Icon className="w-4 h-4" />
                {label}
              </button>
            );
          })}
        </nav>
      </header>

      <main className="max-w-7xl mx-auto px-5 py-6">
        {/* Linux Container Notice */}
        <div className="mb-6 rounded-xl bg-white border border-[#cde0fa] p-4 flex items-start gap-3 shadow-xs">
          <AlertTriangle className="w-5 h-5 text-[#d97706] shrink-0 mt-0.5" />
          <div className="text-sm text-[#274066]">
            <strong className="text-[#0f2547]">Native Windows Deliverable Portal:</strong>{' '}
            This workspace generated the complete native C# (<code>net48</code> WPF/XAML), C++ (<code>whisper.cpp v1.7.6</code> + WASAPI/WinMM), Inno Setup 6, and GitHub Actions repository inside{' '}
            <code>/UniversalVoiceTyping/</code>. Because this container runs Linux, Windows binaries must be compiled via{' '}
            <code>.github/workflows/build-windows.yml</code> or Visual Studio 2022 on Windows.
          </div>
        </div>

        {activeTab === 'overview' && (
          <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
            {/* Left 2 Columns */}
            <div className="lg:col-span-2 space-y-6">
              <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs">
                <h2 className="text-base font-bold text-[#0f2547] mb-3 flex items-center gap-2">
                  <Globe className="w-4 h-4 text-[#117df6]" />
                  Bangla-Only Offline Voice Typing (Post-Speech + Unicode / Bijoy)
                </h2>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  {summary.manifest.supportedLanguages.map((lang) => (
                    <div
                      key={lang.code}
                      className="rounded-lg border border-[#d7e5f8] bg-[#f8fbff] p-3.5"
                    >
                      <div className="text-xs font-bold text-[#0f54bd] uppercase">
                        {lang.code} • {lang.scriptDirection.toUpperCase()} • BANGLA ONLY
                      </div>
                      <div className="text-base font-bold text-[#0f2547] mt-1">
                        {lang.nativeName} ({lang.englishName})
                      </div>
                      <div className="text-xs text-[#4e688d] mt-1">
                        Output: Unicode &amp; Bijoy (SutonnyMJ)
                      </div>
                    </div>
                  ))}
                  <div className="rounded-lg border border-[#d7e5f8] bg-[#f8fbff] p-3.5">
                    <div className="text-xs font-bold text-[#059669] uppercase">
                      Post-Speech Mode • Quick Bangla Pad
                    </div>
                    <div className="text-sm font-bold text-[#0f2547] mt-1">
                      কথা বলার পরে নির্ভুল বাংলা
                    </div>
                    <div className="text-xs text-[#4e688d] mt-1">
                      Records complete utterance without chunk drops, auto-pastes via clipboard, and backs up to Quick Bangla Pad.
                    </div>
                  </div>
                </div>
              </section>

              <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs">
                <h2 className="text-base font-bold text-[#0f2547] mb-3">
                  UI Design Reference &amp; WPF Recreation
                </h2>
                <img
                  src="/assets/aistudio/file_00000000530882119a3e7e3a0aee2c64_795ea08e.png"
                  alt="Universal Voice Typing Windows Desktop UI Reference"
                  className="w-full rounded-lg border border-[#dbe7f8]"
                />
              </section>
            </div>

            {/* Right Column: Developer Identity + Bengali Welcome */}
            <div className="space-y-6">
              <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs">
                <h2 className="text-base font-bold text-[#0f2547] mb-4">
                  Developer Identity &amp; Packaged Portrait
                </h2>
                <div className="flex flex-col items-center text-center">
                  <img
                    src="/assets/aistudio/1794886326430_ac4343a7_ac4343a7.jpg"
                    alt="Maulana Mahmudul Hasan Arman"
                    className="w-32 h-32 rounded-full object-cover border-4 border-[#117df6] shadow-sm"
                  />
                  <div className="mt-3 text-xs font-semibold text-[#117df6]">Developed by</div>
                  <div className="text-base font-bold text-[#0f2547] mt-0.5">
                    মাওলানা মাহমুদুল হাসান আরমান
                  </div>
                  <div className="text-sm font-semibold text-[#2557a7]">
                    Maulana Mahmudul Hasan Arman
                  </div>
                  <div className="mt-3 w-full rounded-lg bg-[#eff5ff] border border-[#d2e3fb] px-3 py-2 text-xs font-medium text-[#0f3d8a]">
                    © 2026 Maulana Mahmudul Hasan Arman. All Rights Reserved.
                  </div>
                </div>
              </section>

              <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs">
                <h2 className="text-base font-bold text-[#0f2547] mb-3">
                  First-Launch Bengali Welcome Screen
                </h2>
                <div className="rounded-lg bg-[#f4f8ff] border border-[#d7e5f8] p-4 text-center space-y-2 text-sm">
                  <div className="text-xl font-bold text-[#0a61db]">স্বাগতম!</div>
                  <div className="font-semibold text-[#0f2547]">
                    Universal Voice Typing-এ আপনাকে স্বাগতম।
                  </div>
                  <div className="text-[#1d4ed8] font-medium">
                    আপনার কণ্ঠস্বর, আপনার বাংলা, আপনার টাইপিং।
                  </div>
                  <p className="text-xs text-[#354f73] leading-relaxed">
                    শুধুমাত্র বাংলা ভাষায় ১০০% অফলাইন ভয়েস টাইপিং — কথা শেষে নির্ভুল Unicode ও Bijoy লেখা।
                  </p>
                  <div className="text-xs font-semibold text-[#0f3d8a] pt-1">
                    Developed by মাওলানা মাহমুদুল হাসান আরমান
                  </div>
                </div>
              </section>
            </div>
          </div>
        )}

        {activeTab === 'compatibility' && (
          <div className="space-y-6">
            <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs overflow-x-auto">
              <h2 className="text-base font-bold text-[#0f2547] mb-3">
                Windows 7 SP1 – Windows 11 Compatibility Matrix
              </h2>
              <table className="w-full text-left border-collapse text-sm">
                <thead>
                  <tr className="border-b border-[#dbe7f8] text-xs uppercase text-[#4e688d]">
                    <th className="py-2.5 pr-4">OS Version</th>
                    <th className="py-2.5 pr-4">.NET &amp; WPF</th>
                    <th className="py-2.5 pr-4">Native C++ Engine</th>
                    <th className="py-2.5 pr-4">Audio Capture</th>
                    <th className="py-2.5">Verification Status</th>
                  </tr>
                </thead>
                <tbody>
                  {COMPAT_ROWS.map((row) => (
                    <tr key={row.os} className="border-b border-[#eef4fc] last:border-none">
                      <td className="py-3 pr-4 font-semibold">{row.os}</td>
                      <td className="py-3 pr-4 text-[#354f73]">{row.dotnet}</td>
                      <td className="py-3 pr-4 text-[#354f73]">{row.engine}</td>
                      <td className="py-3 pr-4 text-[#354f73]">{row.audio}</td>
                      <td className="py-3">
                        <span
                          className={`inline-block text-xs font-semibold px-2.5 py-1 rounded ${
                            row.statusTone === 'blue'
                              ? 'bg-[#eaf2ff] text-[#0f54bd]'
                              : 'bg-[#fef3c7] text-[#92400e]'
                          }`}
                        >
                          {row.status}
                        </span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </section>

            <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs overflow-x-auto">
              <h2 className="text-base font-bold text-[#0f2547] mb-3">
                Official Speech Model Manifest (<code>models/model-manifest.json</code>)
              </h2>
              <table className="w-full text-left border-collapse text-sm">
                <thead>
                  <tr className="border-b border-[#dbe7f8] text-xs uppercase text-[#4e688d]">
                    <th className="py-2.5 pr-4">Tier</th>
                    <th className="py-2.5 pr-4">File</th>
                    <th className="py-2.5 pr-4">Exact Size</th>
                    <th className="py-2.5 pr-4">Min RAM</th>
                    <th className="py-2.5">Checksum</th>
                  </tr>
                </thead>
                <tbody>
                  {summary.manifest.models.map((m) => (
                    <tr key={m.id} className="border-b border-[#eef4fc] last:border-none">
                      <td className="py-3 pr-4 font-semibold">
                        {m.tier}
                        {m.isRecommended && (
                          <span className="ml-2 text-xs px-2 py-0.5 rounded bg-[#dcfce7] text-[#166534]">
                            Recommended
                          </span>
                        )}
                      </td>
                      <td className="py-3 pr-4 font-mono text-xs">{m.fileName}</td>
                      <td className="py-3 pr-4">{formatByteSize(m.expectedSizeBytes)}</td>
                      <td className="py-3 pr-4">{m.minimumRamMb} MB</td>
                      <td className="py-3 font-mono text-xs text-[#4e688d]">
                        {m.sha256 ? `SHA-256: ${m.sha256.slice(0, 18)}...` : `SHA-1: ${m.sha1.slice(0, 18)}...`}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </section>
          </div>
        )}

        {activeTab === 'files' && (
          <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
            <div className="lg:col-span-5 bg-white rounded-xl border border-[#d7e5f8] p-4 shadow-xs flex flex-col max-h-[680px]">
              <div className="flex flex-col sm:flex-row gap-2 mb-3">
                <label className="sr-only" htmlFor="file-search">
                  Search repository files
                </label>
                <input
                  id="file-search"
                  type="text"
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  placeholder="Filter files (e.g. .xaml, .cpp, .yml)..."
                  className="flex-1 rounded-lg border border-[#cfe0f7] px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-[#117df6]"
                />
                <label className="sr-only" htmlFor="cat-select">
                  Filter by folder
                </label>
                <select
                  id="cat-select"
                  value={selectedCategory}
                  onChange={(e) => setSelectedCategory(e.target.value)}
                  className="rounded-lg border border-[#cfe0f7] px-3 py-2 text-sm bg-white"
                >
                  {categories.map((c) => (
                    <option key={c} value={c}>
                      {c === 'all' ? 'All folders' : c}
                    </option>
                  ))}
                </select>
              </div>
              <div className="overflow-y-auto divide-y divide-[#eef4fc] flex-1">
                {filteredFiles.map((file) => {
                  const active = selectedFile?.path === file.path;
                  return (
                    <button
                      key={file.path}
                      type="button"
                      onClick={() => setSelectedFile(file)}
                      className={`w-full text-left px-3 py-2.5 flex items-center justify-between gap-2 text-xs transition cursor-pointer ${
                        active ? 'bg-[#eaf2ff] text-[#0a61db] font-semibold' : 'hover:bg-[#f6faff]'
                      }`}
                    >
                      <span className="truncate flex items-center gap-2">
                        <FileCode2 className="w-3.5 h-3.5 shrink-0" />
                        <span className="truncate">{file.path}</span>
                      </span>
                      <span className="text-[#647d9e] shrink-0">
                        {formatByteSize(file.size)}
                      </span>
                    </button>
                  );
                })}
              </div>
            </div>

            <div className="lg:col-span-7 bg-white rounded-xl border border-[#d7e5f8] p-4 shadow-xs flex flex-col max-h-[680px]">
              <div className="flex items-center justify-between border-b border-[#eef4fc] pb-3 mb-3">
                <div className="flex items-center gap-2 font-mono text-xs font-semibold text-[#0f2547]">
                  <Code2 className="w-4 h-4 text-[#117df6]" />
                  {selectedFile?.path}
                </div>
                <span className="text-xs text-[#4e688d]">
                  {selectedFile ? formatByteSize(selectedFile.size) : ''}
                </span>
              </div>
              <pre className="flex-1 overflow-auto rounded-lg bg-[#0f1f38] text-[#e6f0ff] p-4 text-xs leading-relaxed font-mono">
                {selectedFile?.content ||
                  '[Binary asset — included inside UniversalVoiceTyping.zip]'}
              </pre>
            </div>
          </div>
        )}

        {activeTab === 'tests' && (
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
            <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs">
              <h2 className="text-base font-bold text-[#0f2547] mb-3 flex items-center gap-2">
                <ShieldCheck className="w-4 h-4 text-[#16a34a]" />
                Honest Verification Status (Full Report in <code>docs/TEST-REPORT.md</code>)
              </h2>
              <div className="space-y-2.5">
                {ACCEPTANCE_ITEMS.map((item) => (
                  <div
                    key={item.id}
                    className="flex items-center justify-between gap-3 rounded-lg border border-[#e3eefb] p-3 text-sm"
                  >
                    <span className="font-medium text-[#1b3559]">
                      #{item.id} {item.title}
                    </span>
                    <span
                      className={`inline-flex items-center gap-1.5 text-xs font-semibold px-2.5 py-1 rounded shrink-0 ${
                        item.ok
                          ? 'bg-[#dcfce7] text-[#166534]'
                          : 'bg-[#fef3c7] text-[#92400e]'
                      }`}
                    >
                      {item.ok && <CheckCircle2 className="w-3.5 h-3.5" />}
                      {item.status}
                    </span>
                  </div>
                ))}
              </div>
            </section>

            <section className="bg-white rounded-xl border border-[#d7e5f8] p-5 shadow-xs">
              <h2 className="text-base font-bold text-[#0f2547] mb-3">
                GitHub Actions &amp; Release Instructions
              </h2>
              <ol className="list-decimal list-inside space-y-2.5 text-sm text-[#2a4264]">
                <li>
                  Download <strong>UniversalVoiceTyping.zip</strong> using the button above and extract the <code>UniversalVoiceTyping/</code> folder.
                </li>
                <li>
                  Push to a new GitHub repository (<code>main</code> branch). GitHub Actions automatically runs <code>build-windows.yml</code> and <code>test.yml</code>.
                </li>
                <li>
                  To publish an official Windows installer &amp; portable ZIP release, tag and push:
                  <pre className="mt-2 rounded bg-[#0f1f38] text-[#e6f0ff] p-3 text-xs font-mono">
{`git tag v1.0.0
git push origin v1.0.0`}
                  </pre>
                </li>
                <li>
                  Download <code>UniversalVoiceTyping-1.0.0-win-x64-Setup.exe</code> and <code>SHA256SUMS.txt</code> from GitHub Releases.
                </li>
              </ol>
            </section>
          </div>
        )}
      </main>
    </div>
  );
}
