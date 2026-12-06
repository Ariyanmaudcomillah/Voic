using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace UniversalVoiceTyping.App.LanguageManager
{
    public sealed class ModelDownloadProgress
    {
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; }
        public double Percentage => TotalBytes > 0 ? Math.Min(100.0, (BytesReceived * 100.0) / TotalBytes) : 0.0;
        public string Stage { get; set; } = "Downloading...";
    }

    public sealed class ModelVerificationResult
    {
        public bool IsValid { get; set; }
        public ModelInstallStatus Status { get; set; }
        public string Message { get; set; } = string.Empty;
        public string ActualHash { get; set; } = string.Empty;
        public long ActualSizeBytes { get; set; }
    }

    public sealed class ModelManagerService
    {
        private readonly ModelManifestRoot _manifest;

        public ModelManagerService(string? manifestPath = null)
        {
            string resolved = manifestPath ?? Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "models",
                "model-manifest.json");
            _manifest = LoadManifest(resolved);
        }

        public ModelManifestRoot Manifest => _manifest;

        public IReadOnlyList<LanguageManifestEntry> SupportedLanguages => _manifest.SupportedLanguages;

        public IReadOnlyList<ModelManifestEntry> AvailableModels => _manifest.Models;

        public static ModelManifestRoot LoadManifest(string filePath)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("Model manifest file was not found.", filePath);
            }

            using (var fs = File.OpenRead(filePath))
            {
                var settings = new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true };
                var serializer = new DataContractJsonSerializer(typeof(ModelManifestRoot), settings);
                if (serializer.ReadObject(fs) is ModelManifestRoot root)
                {
                    return root;
                }
            }

            throw new InvalidDataException("Failed to parse model-manifest.json.");
        }

        public ModelManifestEntry? GetModelById(string modelId)
        {
            return _manifest.Models.FirstOrDefault(m =>
                string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase));
        }

        public ModelManifestEntry? ResolveBestInstalledModel(
            string? preferredModelId,
            string languageCode,
            string storageDirectory,
            bool excludeWeakForBangla = false)
        {
            if (!string.IsNullOrWhiteSpace(preferredModelId))
            {
                var preferred = GetModelById(preferredModelId!);
                if (preferred != null &&
                    preferred.SupportedLanguageCodes.Exists(c => string.Equals(c, languageCode, StringComparison.OrdinalIgnoreCase)) &&
                    !(excludeWeakForBangla && string.Equals(languageCode, "bn", StringComparison.OrdinalIgnoreCase) &&
                      (preferred.Id == "whisper-tiny" || preferred.Id == "whisper-base")))
                {
                    var check = InspectInstalledModel(storageDirectory, preferred, verifyFullChecksum: false);
                    if (check.IsValid)
                    {
                        return preferred;
                    }
                }
            }

            string[] priorityOrder = string.Equals(languageCode, "bn", StringComparison.OrdinalIgnoreCase)
                ? new[] { "whisper-bengali-medium-q4", "whisper-large-v3-turbo-q5", "whisper-medium-q5", "whisper-small", "whisper-base", "whisper-tiny" }
                : new[] { "whisper-large-v3-turbo-q5", "whisper-medium-q5", "whisper-small", "whisper-base", "whisper-tiny" };

            foreach (string id in priorityOrder)
            {
                if (excludeWeakForBangla && string.Equals(languageCode, "bn", StringComparison.OrdinalIgnoreCase) &&
                    (id == "whisper-tiny" || id == "whisper-base"))
                {
                    continue;
                }

                var candidate = GetModelById(id);
                if (candidate == null) continue;
                if (!candidate.SupportedLanguageCodes.Exists(c => string.Equals(c, languageCode, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var check = InspectInstalledModel(storageDirectory, candidate, verifyFullChecksum: false);
                if (check.IsValid)
                {
                    return candidate;
                }
            }

            return null;
        }

        public string GetModelFilePath(string storageDirectory, ModelManifestEntry model)
        {
            return Path.Combine(storageDirectory, model.FileName);
        }

        public string GetPartialFilePath(string storageDirectory, ModelManifestEntry model)
        {
            return Path.Combine(storageDirectory, model.FileName + ".partial");
        }

        public ModelVerificationResult InspectInstalledModel(
            string storageDirectory,
            ModelManifestEntry model,
            bool verifyFullChecksum = true)
        {
            string finalPath = GetModelFilePath(storageDirectory, model);
            string partialPath = GetPartialFilePath(storageDirectory, model);

            if (!File.Exists(finalPath))
            {
                if (File.Exists(partialPath))
                {
                    long partialLen = new FileInfo(partialPath).Length;
                    return new ModelVerificationResult
                    {
                        IsValid = false,
                        Status = ModelInstallStatus.DownloadInterrupted,
                        ActualSizeBytes = partialLen,
                        Message = $"Incomplete download found ({FormatBytes(partialLen)} / {FormatBytes(model.ExpectedSizeBytes)}). Click Download to resume."
                    };
                }

                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.NotInstalled,
                    Message = "Model is not downloaded yet."
                };
            }

            var info = new FileInfo(finalPath);
            if (info.Length != model.ExpectedSizeBytes)
            {
                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.CorruptedOrChecksumMismatch,
                    ActualSizeBytes = info.Length,
                    Message = $"File size mismatch (expected {model.ExpectedSizeBytes:N0} bytes, found {info.Length:N0} bytes). Re-download or verify."
                };
            }

            // Quick header check: GGML Whisper magic 'ggml' (0x67676d6c)
            if (!HasValidGgmlMagic(finalPath))
            {
                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.CorruptedOrChecksumMismatch,
                    ActualSizeBytes = info.Length,
                    Message = "File header does not match a valid GGML Whisper binary."
                };
            }

            if (!verifyFullChecksum)
            {
                return new ModelVerificationResult
                {
                    IsValid = true,
                    Status = ModelInstallStatus.ReadyOffline,
                    ActualSizeBytes = info.Length,
                    Message = "Installed (Offline Ready)"
                };
            }

            return VerifyChecksum(finalPath, model);
        }

        public ModelVerificationResult VerifyChecksum(string filePath, ModelManifestEntry model)
        {
            if (!File.Exists(filePath))
            {
                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.NotInstalled,
                    Message = "Model file does not exist."
                };
            }

            var info = new FileInfo(filePath);
            if (info.Length != model.ExpectedSizeBytes)
            {
                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.CorruptedOrChecksumMismatch,
                    ActualSizeBytes = info.Length,
                    Message = $"Size mismatch: expected {FormatBytes(model.ExpectedSizeBytes)}, found {FormatBytes(info.Length)}."
                };
            }

            string expectedHash;
            bool useSha256;
            if (!string.IsNullOrWhiteSpace(model.Sha256))
            {
                expectedHash = model.Sha256.Trim().ToLowerInvariant();
                useSha256 = true;
            }
            else if (!string.IsNullOrWhiteSpace(model.Sha1))
            {
                expectedHash = model.Sha1.Trim().ToLowerInvariant();
                useSha256 = false;
            }
            else
            {
                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.CorruptedOrChecksumMismatch,
                    Message = "Manifest entry has no cryptographic checksum."
                };
            }

            string actualHash;
            using (var fs = File.OpenRead(filePath))
            using (HashAlgorithm hasher = useSha256 ? (HashAlgorithm)SHA256.Create() : SHA1.Create())
            {
                byte[] digest = hasher.ComputeHash(fs);
                actualHash = BitConverter.ToString(digest).Replace("-", string.Empty).ToLowerInvariant();
            }

            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.CorruptedOrChecksumMismatch,
                    ActualHash = actualHash,
                    ActualSizeBytes = info.Length,
                    Message = "Checksum mismatch. The downloaded model file may be corrupted or modified."
                };
            }

            return new ModelVerificationResult
            {
                IsValid = true,
                Status = ModelInstallStatus.ReadyOffline,
                ActualHash = actualHash,
                ActualSizeBytes = info.Length,
                Message = $"Verified ({(useSha256 ? "SHA-256" : "SHA-1")})"
            };
        }

        public bool HasSufficientDiskSpace(string storageDirectory, ModelManifestEntry model, out long availableBytes)
        {
            availableBytes = 0;
            try
            {
                Directory.CreateDirectory(storageDirectory);
                string root = Path.GetPathRoot(Path.GetFullPath(storageDirectory));
                if (string.IsNullOrWhiteSpace(root)) return true;

                var drive = new DriveInfo(root);
                availableBytes = drive.AvailableFreeSpace;
                long requiredWithMargin = model.ExpectedSizeBytes + (64L * 1024L * 1024L);
                return availableBytes >= requiredWithMargin;
            }
            catch
            {
                return true;
            }
        }

        public async Task<ModelVerificationResult> DownloadAndVerifyModelAsync(
            string storageDirectory,
            ModelManifestEntry model,
            IProgress<ModelDownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));

            Directory.CreateDirectory(storageDirectory);

            if (!HasSufficientDiskSpace(storageDirectory, model, out long availBytes))
            {
                return new ModelVerificationResult
                {
                    IsValid = false,
                    Status = ModelInstallStatus.InsufficientDiskSpace,
                    Message = $"Insufficient disk space. Need {FormatBytes(model.ExpectedSizeBytes + 64 * 1024 * 1024)}, only {FormatBytes(availBytes)} available."
                };
            }

            string finalPath = GetModelFilePath(storageDirectory, model);
            string partialPath = GetPartialFilePath(storageDirectory, model);

            if (File.Exists(finalPath))
            {
                var existingCheck = VerifyChecksum(finalPath, model);
                if (existingCheck.IsValid)
                {
                    return existingCheck;
                }
                File.Delete(finalPath);
            }

            long existingBytes = File.Exists(partialPath) ? new FileInfo(partialPath).Length : 0;
            if (existingBytes > model.ExpectedSizeBytes)
            {
                File.Delete(partialPath);
                existingBytes = 0;
            }

            using (var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                AutomaticDecompression = DecompressionMethods.None
            })
            using (var http = new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromMinutes(30);
                http.DefaultRequestHeaders.UserAgent.ParseAdd("UniversalVoiceTyping/1.0");

                using (var request = new HttpRequestMessage(HttpMethod.Get, model.DownloadUrl))
                {
                    if (existingBytes > 0)
                    {
                        request.Headers.Range = new RangeHeaderValue(existingBytes, null);
                    }

                    using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                    {
                        if (existingBytes > 0 && response.StatusCode == HttpStatusCode.OK)
                        {
                            // Server ignored Range header; restart cleanly from byte 0
                            existingBytes = 0;
                            if (File.Exists(partialPath)) File.Delete(partialPath);
                        }
                        else if (existingBytes > 0 && response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                        {
                            // Partial file might already be complete; verify below
                        }
                        else
                        {
                            response.EnsureSuccessStatusCode();
                        }

                        if (response.StatusCode != HttpStatusCode.RequestedRangeNotSatisfiable)
                        {
                            long totalBytes = model.ExpectedSizeBytes;
                            if (response.Content.Headers.ContentLength.HasValue)
                            {
                                totalBytes = existingBytes + response.Content.Headers.ContentLength.Value;
                            }

                            var fileMode = existingBytes > 0 ? FileMode.Append : FileMode.Create;
                            using (var netStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (var fs = new FileStream(partialPath, fileMode, FileAccess.Write, FileShare.None, 81920, true))
                            {
                                byte[] buffer = new byte[81920];
                                long received = existingBytes;
                                int read;
                                while ((read = await netStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
                                {
                                    await fs.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                                    received += read;
                                    progress?.Report(new ModelDownloadProgress
                                    {
                                        BytesReceived = received,
                                        TotalBytes = totalBytes,
                                        Stage = "Downloading..."
                                    });
                                }
                            }
                        }
                    }
                }
            }

            progress?.Report(new ModelDownloadProgress
            {
                BytesReceived = model.ExpectedSizeBytes,
                TotalBytes = model.ExpectedSizeBytes,
                Stage = "Verifying cryptographic checksum..."
            });

            var verified = VerifyChecksum(partialPath, model);
            if (!verified.IsValid)
            {
                return verified;
            }

            if (File.Exists(finalPath))
            {
                File.Delete(finalPath);
            }
            File.Move(partialPath, finalPath);
            return verified;
        }

        public bool TryDeleteModel(string storageDirectory, ModelManifestEntry model, Func<string, bool> isModelCurrentlyInUse, out string message)
        {
            string finalPath = GetModelFilePath(storageDirectory, model);
            string partialPath = GetPartialFilePath(storageDirectory, model);

            if (isModelCurrentlyInUse != null && isModelCurrentlyInUse(finalPath))
            {
                message = "Cannot remove this model while it is actively loaded or being used for voice typing. Switch or unload it first.";
                return false;
            }

            try
            {
                if (File.Exists(finalPath)) File.Delete(finalPath);
                if (File.Exists(partialPath)) File.Delete(partialPath);
                message = "Model files removed from local storage.";
                return true;
            }
            catch (Exception ex)
            {
                message = $"Failed to remove model file: {ex.Message}";
                return false;
            }
        }

        public static bool HasValidGgmlMagic(string filePath)
        {
            try
            {
                using (var fs = File.OpenRead(filePath))
                {
                    if (fs.Length < 4) return false;
                    byte[] magic = new byte[4];
                    int n = fs.Read(magic, 0, 4);
                    if (n != 4) return false;
                    // whisper.cpp GGML magic: 'lmgg' (little-endian 0x67676d6c) or 'ggjt'/'gguf'
                    uint val = BitConverter.ToUInt32(magic, 0);
                    return val == 0x67676d6c || val == 0x67676a74 || val == 0x46554747;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            double kb = bytes / 1024.0;
            if (kb < 1024.0) return $"{kb:0.0} KB";
            double mb = kb / 1024.0;
            if (mb < 1024.0) return $"{mb:0.1} MB";
            double gb = mb / 1024.0;
            return $"{gb:0.2} GB";
        }
    }
}
