using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using UniversalVoiceTyping.App.Models;

namespace UniversalVoiceTyping.App.Tray
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _startItem;
        private readonly ToolStripMenuItem _stopItem;
        private readonly ToolStripMenuItem _langMenu;
        private readonly ToolStripMenuItem _langBn;
        private readonly ToolStripMenuItem _langAr;
        private readonly ToolStripMenuItem _langEn;
        private readonly ToolStripMenuItem _langUr;

        private Icon? _idleIcon;
        private Icon? _listeningIcon;
        private Icon? _processingIcon;
        private Icon? _errorIcon;

        private Icon? _lastAssignedIcon;
        private DictationState? _lastState;
        private string? _lastLang;
        private string? _lastTooltip;

        public event Action? StartRequested;
        public event Action? StopRequested;
        public event Action<string>? LanguageSelected;
        public event Action? OpenMainRequested;
        public event Action? OpenSettingsRequested;
        public event Action? OpenAboutRequested;
        public event Action? ExitRequested;

        public TrayIconService()
        {
            LoadIcons();

            _menu = new ContextMenuStrip();
            _startItem = new ToolStripMenuItem("Start Voice Typing", null, (_, _) => StartRequested?.Invoke());
            _stopItem = new ToolStripMenuItem("Stop Voice Typing", null, (_, _) => StopRequested?.Invoke());

            _langBn = new ToolStripMenuItem("বাংলা (Bangla)", null, (_, _) => LanguageSelected?.Invoke("bn"));
            _langAr = new ToolStripMenuItem("العربية (Arabic)", null, (_, _) => LanguageSelected?.Invoke("ar"));
            _langEn = new ToolStripMenuItem("English (English)", null, (_, _) => LanguageSelected?.Invoke("en"));
            _langUr = new ToolStripMenuItem("اردو (Urdu)", null, (_, _) => LanguageSelected?.Invoke("ur"));

            _langMenu = new ToolStripMenuItem("Select Language");
            _langMenu.DropDownItems.AddRange(new ToolStripItem[] { _langBn, _langAr, _langEn, _langUr });

            var openMainItem = new ToolStripMenuItem("Open Universal Voice Typing", null, (_, _) => OpenMainRequested?.Invoke());
            var settingsItem = new ToolStripMenuItem("Open Settings", null, (_, _) => OpenSettingsRequested?.Invoke());
            var aboutItem = new ToolStripMenuItem("About", null, (_, _) => OpenAboutRequested?.Invoke());
            var exitItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitRequested?.Invoke());

            _menu.Items.Add(_startItem);
            _menu.Items.Add(_stopItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_langMenu);
            _menu.Items.Add(openMainItem);
            _menu.Items.Add(settingsItem);
            _menu.Items.Add(aboutItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);

            _notifyIcon = new NotifyIcon
            {
                Icon = _idleIcon ?? SystemIcons.Application,
                Visible = true,
                Text = "Universal Voice Typing — Idle",
                ContextMenuStrip = _menu
            };
            _notifyIcon.DoubleClick += (_, _) => OpenMainRequested?.Invoke();
        }

        private void LoadIcons()
        {
            string iconsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Icons");
            _idleIcon = TryLoadIcon(Path.Combine(iconsDir, "tray-idle.ico"));
            _listeningIcon = TryLoadIcon(Path.Combine(iconsDir, "tray-listening.ico"));
            _processingIcon = TryLoadIcon(Path.Combine(iconsDir, "tray-processing.ico"));
            _errorIcon = TryLoadIcon(Path.Combine(iconsDir, "tray-error.ico"));
        }

        private static Icon? TryLoadIcon(string path)
        {
            try
            {
                return File.Exists(path) ? new Icon(path, 32, 32) : null;
            }
            catch
            {
                return null;
            }
        }

        public void UpdateState(DictationState state, string selectedLanguageCode, string statusSummary)
        {
            if (_lastLang != selectedLanguageCode)
            {
                _langBn.Checked = selectedLanguageCode == "bn";
                _langAr.Checked = selectedLanguageCode == "ar";
                _langEn.Checked = selectedLanguageCode == "en";
                _langUr.Checked = selectedLanguageCode == "ur";
                _lastLang = selectedLanguageCode;
            }

            if (_lastState != state)
            {
                _startItem.Enabled = state == DictationState.Idle || state == DictationState.Error;
                _stopItem.Enabled = state == DictationState.Listening;
                _lastState = state;
            }

            Icon? targetIcon = state switch
            {
                DictationState.Listening => _listeningIcon,
                DictationState.Processing => _processingIcon,
                DictationState.Error => _errorIcon,
                DictationState.ModelNotReady => _errorIcon,
                _ => _idleIcon
            };
            if (targetIcon != null && !ReferenceEquals(targetIcon, _lastAssignedIcon))
            {
                _notifyIcon.Icon = targetIcon;
                _lastAssignedIcon = targetIcon;
            }

            string prefix = state switch
            {
                DictationState.Listening => "Listening Live",
                DictationState.Processing => "Recognizing...",
                DictationState.Error => "Error",
                DictationState.ModelNotReady => "Offline Model Missing",
                _ => "Ready (Offline)"
            };

            string tooltip = $"Universal Voice Typing — {prefix}";
            if (state != DictationState.Listening && !string.IsNullOrWhiteSpace(statusSummary))
            {
                string combined = $"{tooltip}: {statusSummary}";
                tooltip = combined.Length > 63 ? combined.Substring(0, 60) + "..." : combined;
            }

            if (!string.Equals(_lastTooltip, tooltip, StringComparison.Ordinal))
            {
                _notifyIcon.Text = tooltip;
                _lastTooltip = tooltip;
            }
        }

        public void ShowBalloon(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
        {
            _notifyIcon.ShowBalloonTip(2500, title, message, icon);
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
            _idleIcon?.Dispose();
            _listeningIcon?.Dispose();
            _processingIcon?.Dispose();
            _errorIcon?.Dispose();
        }
    }
}
