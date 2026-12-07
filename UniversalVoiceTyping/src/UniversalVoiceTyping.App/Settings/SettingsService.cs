using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace UniversalVoiceTyping.App.Settings
{
    public sealed class SettingsService
    {
        private readonly string _settingsFilePath;
        private readonly object _lock = new object();

        public SettingsService(string? customSettingsPath = null)
        {
            if (!string.IsNullOrWhiteSpace(customSettingsPath))
            {
                _settingsFilePath = customSettingsPath!;
            }
            else
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "UniversalVoiceTyping");
                _settingsFilePath = Path.Combine(dir, "settings.json");
            }
        }

        public string SettingsFilePath => _settingsFilePath;

        public AppSettings Load()
        {
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(_settingsFilePath))
                    {
                        var fresh = new AppSettings();
                        EnsureValidDefaults(fresh);
                        return fresh;
                    }

                    using (var fs = File.OpenRead(_settingsFilePath))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                        if (serializer.ReadObject(fs) is AppSettings loaded)
                        {
                            EnsureValidDefaults(loaded);
                            return loaded;
                        }
                    }
                }
                catch
                {
                    // Fall back safely if settings JSON was corrupted rather than crashing startup
                }

                var fallback = new AppSettings();
                EnsureValidDefaults(fallback);
                return fallback;
            }
        }

        public void Save(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            lock (_lock)
            {
                string? dir = Path.GetDirectoryName(_settingsFilePath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir!);
                }

                string tempPath = _settingsFilePath + ".tmp";
                using (var ms = new MemoryStream())
                {
                    using (var writer = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, true, true, "  "))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(AppSettings));
                        serializer.WriteObject(writer, settings);
                        writer.Flush();
                    }
                    File.WriteAllBytes(tempPath, ms.ToArray());
                }

                if (File.Exists(_settingsFilePath))
                {
                    File.Replace(tempPath, _settingsFilePath, null);
                }
                else
                {
                    File.Move(tempPath, _settingsFilePath);
                }
            }
        }

        private static void EnsureValidDefaults(AppSettings s)
        {
            s.SelectedLanguageCode = "bn";
            if (string.IsNullOrWhiteSpace(s.SelectedModelId) ||
                string.Equals(s.SelectedModelId, "whisper-tiny", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.SelectedModelId, "whisper-base", StringComparison.OrdinalIgnoreCase))
            {
                s.SelectedModelId = "whisper-bengali-medium-q4";
            }
            if (string.IsNullOrWhiteSpace(s.ModelStorageDirectory)) s.ModelStorageDirectory = AppSettings.GetDefaultModelDirectory();

            if (s.SettingsSchemaVersion < 2)
            {
                if (s.SilenceTimeoutSeconds <= 0 || s.SilenceTimeoutSeconds == 6)
                {
                    s.SilenceTimeoutSeconds = 3;
                }

                int safeDefault = AppSettings.GetSafeDefaultThreads();
                if (s.InferenceThreads <= 0 || s.InferenceThreads > safeDefault)
                {
                    s.InferenceThreads = safeDefault;
                }

                s.SettingsSchemaVersion = 2;
            }

            if (s.SettingsSchemaVersion < 4)
            {
                s.SelectedLanguageCode = "bn";
                s.AutoLiveDictation = false;
                s.SilenceTimeoutSeconds = 3;
                s.InsertionMethod = Models.TextInsertionMethod.ClipboardPastePreserve;
                if (string.Equals(s.SelectedModelId, "whisper-medium-q5", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.SelectedModelId, "whisper-small", StringComparison.OrdinalIgnoreCase))
                {
                    // Keep valid installed choice; ResolveBestInstalledModel handles fallback if missing
                }
                else if (string.IsNullOrWhiteSpace(s.SelectedModelId))
                {
                    s.SelectedModelId = "whisper-bengali-medium-q4";
                }
                s.SettingsSchemaVersion = 4;
            }

            if (s.InferenceThreads <= 0) s.InferenceThreads = AppSettings.GetSafeDefaultThreads();
            if (s.SilenceTimeoutSeconds < 2) s.SilenceTimeoutSeconds = 3;
            if (s.SilenceTimeoutSeconds > 10) s.SilenceTimeoutSeconds = 10;
            if (s.UnicodeKeystrokeDelayMs < 1) s.UnicodeKeystrokeDelayMs = 2;
            if (s.HotkeyVirtualKey <= 0)
            {
                s.HotkeyControl = true;
                s.HotkeyShift = true;
                s.HotkeyAlt = false;
                s.HotkeyVirtualKey = 0x56;
                s.HotkeyKeyDisplay = "V";
            }
        }
    }
}
