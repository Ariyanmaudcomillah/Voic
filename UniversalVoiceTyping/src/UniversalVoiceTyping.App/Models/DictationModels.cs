using System;

namespace UniversalVoiceTyping.App.Models
{
    public enum DictationState
    {
        ModelNotReady,
        Idle,
        Listening,
        Processing,
        Error
    }

    public enum TextInsertionMethod
    {
        AutoUnicodeWithClipboardFallback,
        UnicodeKeyboardOnly,
        ClipboardPastePreserve
    }

    public enum BengaliOutputMode
    {
        Unicode = 0,
        BijoyAnsi = 1
    }

    public sealed class AudioInputDevice
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = "Default Microphone";
        public bool IsDefault { get; set; }
        public int BackendType { get; set; }

        public override string ToString()
        {
            return IsDefault ? $"{Name} (System Default)" : Name;
        }
    }

    public sealed class HotkeyBinding
    {
        public bool Control { get; set; } = true;
        public bool Shift { get; set; } = true;
        public bool Alt { get; set; }
        public int VirtualKey { get; set; } = 0x56; // 'V'
        public string KeyDisplay { get; set; } = "V";

        public string DisplayText
        {
            get
            {
                var parts = new System.Collections.Generic.List<string>();
                if (Control) parts.Add("Ctrl");
                if (Alt) parts.Add("Alt");
                if (Shift) parts.Add("Shift");
                if (!string.IsNullOrWhiteSpace(KeyDisplay)) parts.Add(KeyDisplay);
                return string.Join(" + ", parts);
            }
        }
    }

    public sealed class TextInsertionOutcome
    {
        public bool Success { get; set; }
        public bool UsedClipboardFallback { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
        public string MethodUsed { get; set; } = string.Empty;
    }
}
