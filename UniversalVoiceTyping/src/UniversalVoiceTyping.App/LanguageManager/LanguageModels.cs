using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace UniversalVoiceTyping.App.LanguageManager
{
    public enum SupportedLanguageCode
    {
        bn,
        ar,
        en,
        ur
    }

    [DataContract]
    public sealed class LanguageManifestEntry
    {
        [DataMember(Name = "code")]
        public string Code { get; set; } = string.Empty;

        [DataMember(Name = "englishName")]
        public string EnglishName { get; set; } = string.Empty;

        [DataMember(Name = "nativeName")]
        public string NativeName { get; set; } = string.Empty;

        [DataMember(Name = "scriptDirection")]
        public string ScriptDirection { get; set; } = "ltr";

        [DataMember(Name = "samplePhrase")]
        public string SamplePhrase { get; set; } = string.Empty;
    }

    [DataContract]
    public sealed class ModelManifestEntry
    {
        [DataMember(Name = "id")]
        public string Id { get; set; } = string.Empty;

        [DataMember(Name = "tier")]
        public string Tier { get; set; } = string.Empty;

        [DataMember(Name = "fileName")]
        public string FileName { get; set; } = string.Empty;

        [DataMember(Name = "version")]
        public string Version { get; set; } = string.Empty;

        [DataMember(Name = "license")]
        public string License { get; set; } = string.Empty;

        [DataMember(Name = "licenseUrl")]
        public string LicenseUrl { get; set; } = string.Empty;

        [DataMember(Name = "sourceName")]
        public string SourceName { get; set; } = string.Empty;

        [DataMember(Name = "downloadUrl")]
        public string DownloadUrl { get; set; } = string.Empty;

        [DataMember(Name = "expectedSizeBytes")]
        public long ExpectedSizeBytes { get; set; }

        [DataMember(Name = "sha256")]
        public string Sha256 { get; set; } = string.Empty;

        [DataMember(Name = "sha1")]
        public string Sha1 { get; set; } = string.Empty;

        [DataMember(Name = "minimumRamMb")]
        public int MinimumRamMb { get; set; }

        [DataMember(Name = "isRecommended")]
        public bool IsRecommended { get; set; }

        [DataMember(Name = "isSharedMultilingual")]
        public bool IsSharedMultilingual { get; set; }

        [DataMember(Name = "supportedLanguageCodes")]
        public List<string> SupportedLanguageCodes { get; set; } = new List<string>();

        [DataMember(Name = "languageQualityNotes")]
        public Dictionary<string, string> LanguageQualityNotes { get; set; } = new Dictionary<string, string>();
    }

    [DataContract]
    public sealed class ModelManifestRoot
    {
        [DataMember(Name = "schemaVersion")]
        public string SchemaVersion { get; set; } = string.Empty;

        [DataMember(Name = "engine")]
        public string Engine { get; set; } = string.Empty;

        [DataMember(Name = "recommendedWhisperCppTag")]
        public string RecommendedWhisperCppTag { get; set; } = string.Empty;

        [DataMember(Name = "sharedMultilingualExplanation")]
        public string SharedMultilingualExplanation { get; set; } = string.Empty;

        [DataMember(Name = "supportedLanguages")]
        public List<LanguageManifestEntry> SupportedLanguages { get; set; } = new List<LanguageManifestEntry>();

        [DataMember(Name = "models")]
        public List<ModelManifestEntry> Models { get; set; } = new List<ModelManifestEntry>();
    }

    public enum ModelInstallStatus
    {
        NotInstalled,
        Downloading,
        Verifying,
        ReadyOffline,
        CorruptedOrChecksumMismatch,
        DownloadInterrupted,
        InsufficientDiskSpace,
        Error
    }

    public sealed class LanguageCardState
    {
        public string Code { get; set; } = "bn";
        public string NativeName { get; set; } = "বাংলা";
        public string EnglishName { get; set; } = "Bangla";
        public bool IsRightToLeft { get; set; }
        public string ScriptBadge { get; set; } = "BN";
        public bool IsSupportedByActiveModel { get; set; }
        public bool IsOfflineReady { get; set; }
        public string ActiveModelName { get; set; } = string.Empty;
        public string QualityNote { get; set; } = string.Empty;
        public string StorageNote { get; set; } = "Shared Multilingual Model";
        public string StatusSummary { get; set; } = "Model not downloaded";
    }
}
