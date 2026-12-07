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
        private readonly ToolStripMenuItem _formatMenu;
        private readonly ToolStripMenuItem _formatUnicode;
        private readonly ToolStripMenuItem _formatBijoy;

        private Icon? _idleIcon;
        private Icon? _listeningIcon;
        private Icon? _processingIcon;
        private Icon? _errorIcon;

        private Icon? _lastAssignedIcon;
        private DictationState? _lastState;
        private bool? _lastBijoyMode;
        private string? _lastTooltip;

        public event Action? StartRequested;
        public event Action? StopRequested;
        public event Action<bool>? FormatSelected;
        public event Action? OpenMainRequested;
        public event Action? OpenSettingsRequested;
        public event Action? OpenAboutRequested;
        public event Action? ExitRequested;

        public TrayIconService()
        {
            LoadIcons();

            _menu = new ContextMenuStrip();
            _startItem = new ToolStripMenuItem("Start Bangla Voice Typing", null, (_, _) => StartRequested?.Invoke());
            _stopItem = new ToolStripMenuItem("Stop & Write Bangla", null, (_, _) => StopRequested?.Invoke());

            _formatUnicode = new ToolStripMenuItem("বাংলা Unicode (অভ্র/সাধারণ)", null, (_, _) => FormatSelected?.Invoke(false));
            _formatBijoy = new ToolStripMenuItem("বাংলা Bijoy (SutonnyMJ)", null, (_, _) => FormatSelected?.Invoke(true));

            _formatMenu = new ToolStripMenuItem("Bangla Output Format");
            _formatMenu.DropDownItems.AddRange(new ToolStripItem[] { _formatUnicode, _formatBijoy });

            var openMainItem = new ToolStripMenuItem("Open Universal Voice Typing", null, (_, _) => OpenMainRequested?.Invoke());
            var settingsItem = new ToolStripMenuItem("Open Settings", null, (_, _) => OpenSettingsRequested?.Invoke());
            var aboutItem = new ToolStripMenuItem("About", null, (_, _) => OpenAboutRequested?.Invoke());
            var exitItem = new ToolStripMenuItem("Exit", null, (_, _) => ExitRequested?.Invoke());

            _menu.Items.Add(_startItem);
            _menu.Items.Add(_stopItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_formatMenu);
            _menu.Items.Add(openMainItem);
            _menu.Items.Add(settingsItem);
            _menu.Items.Add(aboutItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);

            _notifyIcon = new NotifyIcon
            {
                Icon = _idleIcon ?? SystemIcons.Application,
                Visible = true,
                Text = "Universal Voice Typing — বাংলা",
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

        public void UpdateState(DictationState state, bool isBijoyMode, string statusSummary)
        {
            if (_lastBijoyMode != isBijoyMode)
            {
                _formatUnicode.Checked = !isBijoyMode;
                _formatBijoy.Checked = isBijoyMode;
                _lastBijoyMode = isBijoyMode;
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
                DictationState.Listening => "Listening (Bangla)",
                DictationState.Processing => "Writing Bangla...",
                DictationState.Error => "Error",
                DictationState.ModelNotReady => "Bangla Model Missing",
                _ => isBijoyMode ? "Bangla Bijoy Ready" : "Bangla Unicode Ready"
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
