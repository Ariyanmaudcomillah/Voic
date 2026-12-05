using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using UniversalVoiceTyping.App.Models;

namespace UniversalVoiceTyping.App.Services
{
    public sealed class GlobalHotkeyService : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID = 0x5548; // 'UV'
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private HwndSource? _source;
        private bool _isRegistered;
        private HotkeyBinding _currentBinding = new HotkeyBinding();

        public event Action? HotkeyPressed;
        public HotkeyBinding CurrentBinding => _currentBinding;
        public bool IsRegistered => _isRegistered;
        public string LastError { get; private set; } = string.Empty;

        public void Initialize()
        {
            if (_source != null) return;
            var parameters = new HwndSourceParameters("UniversalVoiceTypingHotkeyHost")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0
            };
            _source = new HwndSource(parameters);
            _source.AddHook(WndProc);
        }

        public static bool ValidateBinding(HotkeyBinding binding, out string error)
        {
            if (binding == null)
            {
                error = "Shortcut cannot be null.";
                return false;
            }
            if (!binding.Control && !binding.Alt && !binding.Shift)
            {
                error = "Global shortcut must include at least one modifier key (Ctrl, Alt, or Shift).";
                return false;
            }
            if (binding.VirtualKey <= 0)
            {
                error = "Please select a valid trigger key.";
                return false;
            }
            // Avoid dangerous system-reserved combinations like Ctrl+Alt+Del or Alt+Tab
            if (binding.Control && binding.Alt && binding.VirtualKey == 0x2E) // Delete
            {
                error = "Ctrl + Alt + Delete is reserved by Windows.";
                return false;
            }
            if (binding.Alt && !binding.Control && !binding.Shift && binding.VirtualKey == 0x09) // Tab
            {
                error = "Alt + Tab is reserved by Windows.";
                return false;
            }
            if (binding.Alt && !binding.Control && !binding.Shift && binding.VirtualKey == 0x73) // F4
            {
                error = "Alt + F4 is reserved by Windows.";
                return false;
            }

            error = string.Empty;
            return true;
        }

        public bool TryRegister(HotkeyBinding binding, out string errorMessage)
        {
            if (!ValidateBinding(binding, out errorMessage))
            {
                LastError = errorMessage;
                return false;
            }

            Initialize();
            if (_source == null || _source.Handle == IntPtr.Zero)
            {
                errorMessage = "Unable to create hidden message window for global shortcut.";
                LastError = errorMessage;
                return false;
            }

            HotkeyBinding previous = _currentBinding;
            bool wasRegistered = _isRegistered;

            if (_isRegistered)
            {
                UnregisterHotKey(_source.Handle, HOTKEY_ID);
                _isRegistered = false;
            }

            uint mods = 0;
            if (binding.Control) mods |= MOD_CONTROL;
            if (binding.Alt) mods |= MOD_ALT;
            if (binding.Shift) mods |= MOD_SHIFT;

            bool ok = RegisterHotKey(_source.Handle, HOTKEY_ID, mods | MOD_NOREPEAT, (uint)binding.VirtualKey);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 1409) // ERROR_HOTKEY_ALREADY_REGISTERED
                {
                    errorMessage = $"Shortcut '{binding.DisplayText}' is already used by another application. Choose a different combination.";
                }
                else
                {
                    // Retry without MOD_NOREPEAT for older compatibility edge cases
                    ok = RegisterHotKey(_source.Handle, HOTKEY_ID, mods, (uint)binding.VirtualKey);
                    if (!ok)
                    {
                        errorMessage = $"Failed to register global shortcut '{binding.DisplayText}' (Win32 error {Marshal.GetLastWin32Error()}).";
                    }
                }
            }

            if (ok)
            {
                _currentBinding = binding;
                _isRegistered = true;
                LastError = string.Empty;
                errorMessage = string.Empty;
                return true;
            }

            // Roll back previous shortcut if possible
            if (wasRegistered)
            {
                uint prevMods = (previous.Control ? MOD_CONTROL : 0)
                              | (previous.Alt ? MOD_ALT : 0)
                              | (previous.Shift ? MOD_SHIFT : 0);
                if (RegisterHotKey(_source.Handle, HOTKEY_ID, prevMods | MOD_NOREPEAT, (uint)previous.VirtualKey))
                {
                    _isRegistered = true;
                    _currentBinding = previous;
                }
            }

            LastError = errorMessage;
            return false;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                HotkeyPressed?.Invoke();
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (_source != null)
            {
                if (_isRegistered && _source.Handle != IntPtr.Zero)
                {
                    UnregisterHotKey(_source.Handle, HOTKEY_ID);
                }
                _isRegistered = false;
                _source.RemoveHook(WndProc);
                _source.Dispose();
                _source = null;
            }
        }
    }
}
