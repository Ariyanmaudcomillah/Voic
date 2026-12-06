using System;
using System.IO;
using System.Runtime.Serialization;
using UniversalVoiceTyping.App.Models;

namespace UniversalVoiceTyping.App.Settings
{
    [DataContract]
    public sealed class AppSettings
    {
        [DataMember]
        public bool HasCompletedFirstLaunch { get; set; }

        [DataMember]
        public string SelectedLanguageCode { get; set; } = "bn";

        [DataMember]
        public string SelectedModelId { get; set; } = "whisper-medium-q5";

        [DataMember]
        public string ModelStorageDirectory { get; set; } = GetDefaultModelDirectory();

        [DataMember]
        public string SelectedMicrophoneId { get; set; } = string.Empty;

        [DataMember]
        public bool StartWithWindows { get; set; }

        [DataMember]
        public bool MinimizeToTray { get; set; } = false;

        [DataMember]
        public bool ShowFloatingWidget { get; set; } = true;

        [DataMember]
        public bool FloatingWidgetAlwaysOnTop { get; set; } = true;

        [DataMember]
        public double FloatingWidgetLeft { get; set; } = -1;

        [DataMember]
        public double FloatingWidgetTop { get; set; } = -1;

        [DataMember]
        public bool HotkeyControl { get; set; } = true;

        [DataMember]
        public bool HotkeyShift { get; set; } = true;

        [DataMember]
        public bool HotkeyAlt { get; set; }

        [DataMember]
        public int HotkeyVirtualKey { get; set; } = 0x56; // V

        [DataMember]
        public string HotkeyKeyDisplay { get; set; } = "V";

        [DataMember]
        public TextInsertionMethod InsertionMethod { get; set; } = TextInsertionMethod.AutoUnicodeWithClipboardFallback;

        [DataMember]
        public int UnicodeKeystrokeDelayMs { get; set; } = 1;

        [DataMember]
        public int SettingsSchemaVersion { get; set; } = 3;

        [DataMember]
        public int InferenceThreads { get; set; } = GetSafeDefaultThreads();

        [DataMember]
        public bool UseBeamSearch { get; set; }

        [DataMember]
        public bool AppendTrailingSpace { get; set; } = true;

        [DataMember]
        public BengaliOutputMode BengaliOutputMode { get; set; } = BengaliOutputMode.Unicode;

        [DataMember]
        public bool AutoLiveDictation { get; set; } = true;

        [DataMember]
        public int SilenceTimeoutSeconds { get; set; } = 3;

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            // DataContractJsonSerializer bypasses constructors and field initializers in .NET Framework 4.8.
            // Resetting defaults here prevents missing properties in older settings.json from defaulting to false/0.
            SelectedLanguageCode = "bn";
            SelectedModelId = "whisper-medium-q5";
            ModelStorageDirectory = GetDefaultModelDirectory();
            SelectedMicrophoneId = string.Empty;
            StartWithWindows = false;
            MinimizeToTray = false;
            ShowFloatingWidget = true;
            FloatingWidgetAlwaysOnTop = true;
            FloatingWidgetLeft = -1;
            FloatingWidgetTop = -1;
            HotkeyControl = true;
            HotkeyShift = true;
            HotkeyAlt = false;
            HotkeyVirtualKey = 0x56;
            HotkeyKeyDisplay = "V";
            InsertionMethod = TextInsertionMethod.AutoUnicodeWithClipboardFallback;
            UnicodeKeystrokeDelayMs = 1;
            SettingsSchemaVersion = 1;
            InferenceThreads = GetSafeDefaultThreads();
            UseBeamSearch = false;
            AppendTrailingSpace = true;
            BengaliOutputMode = BengaliOutputMode.Unicode;
            AutoLiveDictation = true;
            SilenceTimeoutSeconds = 3;
        }

        public static int GetSafeDefaultThreads()
        {
            int cores = Environment.ProcessorCount;
            if (cores <= 2) return 1;
            if (cores <= 4) return 2;
            return Math.Min(3, cores / 2);
        }

        public static string GetDefaultModelDirectory()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "UniversalVoiceTyping", "Models");
        }

        public HotkeyBinding ToHotkeyBinding()
        {
            return new HotkeyBinding
            {
                Control = HotkeyControl,
                Shift = HotkeyShift,
                Alt = HotkeyAlt,
                VirtualKey = HotkeyVirtualKey,
                KeyDisplay = string.IsNullOrWhiteSpace(HotkeyKeyDisplay) ? "V" : HotkeyKeyDisplay
            };
        }
    }
}
