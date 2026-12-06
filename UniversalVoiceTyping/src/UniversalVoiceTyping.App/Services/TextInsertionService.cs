using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using UniversalVoiceTyping.App.Models;

namespace UniversalVoiceTyping.App.Services
{
    public sealed class TextInsertionService
    {
        private const int INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const ushort VK_RETURN = 0x0D;
        private const ushort VK_CONTROL = 0x11;
        private const ushort VK_V = 0x56;

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint TOKEN_QUERY = 0x0008;
        private const int TokenElevation = 20;

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public int type;
            public INPUTUNION U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_ELEVATION
        {
            public int TokenIsElevated;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(
            IntPtr TokenHandle,
            int TokenInformationClass,
            out TOKEN_ELEVATION TokenInformation,
            int TokenInformationLength,
            out int ReturnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        /// <summary>
        /// Normalizes line endings (\r\n or \r -> \n) while preserving all Unicode code units
        /// including Bengali combining marks, Arabic/Urdu RTL characters, and UTF-16 surrogate pairs.
        /// </summary>
        public static string NormalizeTextForInsertion(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        public static List<ushort> BuildUtf16ScanUnits(string normalizedText)
        {
            var units = new List<ushort>(normalizedText.Length);
            foreach (char ch in normalizedText)
            {
                units.Add(ch);
            }
            return units;
        }

        public static bool IsCurrentProcessElevated()
        {
            return IsProcessElevated((uint)Process.GetCurrentProcess().Id);
        }

        public static bool IsOwnProcessForegroundWindow()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                GetWindowThreadProcessId(fg, out uint pid);
                return pid == (uint)Process.GetCurrentProcess().Id;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsForegroundWindowElevatedMismatch(out string diagnostic)
        {
            diagnostic = string.Empty;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;

                GetWindowThreadProcessId(fg, out uint pid);
                if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id) return false;

                bool targetElevated = IsProcessElevated(pid);
                bool selfElevated = IsCurrentProcessElevated();
                if (targetElevated && !selfElevated)
                {
                    diagnostic = "The active window is running as Administrator. Windows blocks standard apps from typing into elevated windows (UIPI). Click a standard app or run Universal Voice Typing as Administrator.";
                    return true;
                }
            }
            catch
            {
                // Ignore query failures on protected system windows
            }
            return false;
        }

        private static bool IsProcessElevated(uint pid)
        {
            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero)
            {
                // Access denied typically means the target process is elevated or protected (e.g., Protected Process Light)
                int err = Marshal.GetLastWin32Error();
                return err == 5; // ERROR_ACCESS_DENIED
            }

            try
            {
                if (!OpenProcessToken(hProc, TOKEN_QUERY, out IntPtr hToken))
                {
                    return false;
                }
                try
                {
                    int size = Marshal.SizeOf(typeof(TOKEN_ELEVATION));
                    if (GetTokenInformation(hToken, TokenElevation, out TOKEN_ELEVATION elev, size, out _))
                    {
                        return elev.TokenIsElevated != 0;
                    }
                    return false;
                }
                finally
                {
                    CloseHandle(hToken);
                }
            }
            finally
            {
                CloseHandle(hProc);
            }
        }

        public TextInsertionOutcome InsertText(string rawText, TextInsertionMethod method, int keystrokeDelayMs = 1)
        {
            string normalized = NormalizeTextForInsertion(rawText);
            if (string.IsNullOrEmpty(normalized))
            {
                return new TextInsertionOutcome { Success = true, MethodUsed = "None (Empty Speech)" };
            }

            if (IsForegroundWindowElevatedMismatch(out string elevationWarning))
            {
                return new TextInsertionOutcome
                {
                    Success = false,
                    ErrorMessage = elevationWarning,
                    MethodUsed = "Blocked by UIPI"
                };
            }

            if (method == TextInsertionMethod.ClipboardPastePreserve)
            {
                return InsertViaClipboardPreservingContent(normalized);
            }

            var unicodeOutcome = InsertViaUnicodeSendInput(normalized, keystrokeDelayMs);
            if (unicodeOutcome.Success)
            {
                return unicodeOutcome;
            }

            if (method == TextInsertionMethod.AutoUnicodeWithClipboardFallback)
            {
                var fallback = InsertViaClipboardPreservingContent(normalized);
                fallback.UsedClipboardFallback = true;
                return fallback;
            }

            return unicodeOutcome;
        }

        private static TextInsertionOutcome InsertViaUnicodeSendInput(string text, int delayMs)
        {
            try
            {
                int structSize = Marshal.SizeOf(typeof(INPUT));
                int effectiveDelay = Math.Max(1, delayMs);
                var singleCharBatch = new List<INPUT>(4);

                for (int i = 0; i < text.Length; i++)
                {
                    singleCharBatch.Clear();
                    char ch = text[i];

                    if (ch == '\n')
                    {
                        singleCharBatch.Add(MakeVirtualKeyInput(VK_RETURN, false));
                        singleCharBatch.Add(MakeVirtualKeyInput(VK_RETURN, true));
                    }
                    else if (char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    {
                        char low = text[++i];
                        singleCharBatch.Add(MakeUnicodeInput(ch, false));
                        singleCharBatch.Add(MakeUnicodeInput(ch, true));
                        singleCharBatch.Add(MakeUnicodeInput(low, false));
                        singleCharBatch.Add(MakeUnicodeInput(low, true));
                    }
                    else
                    {
                        singleCharBatch.Add(MakeUnicodeInput(ch, false));
                        singleCharBatch.Add(MakeUnicodeInput(ch, true));
                    }

                    uint sent = SendInput((uint)singleCharBatch.Count, singleCharBatch.ToArray(), structSize);
                    if (sent == 0)
                    {
                        int err = Marshal.GetLastWin32Error();
                        return new TextInsertionOutcome
                        {
                            Success = false,
                            MethodUsed = "Unicode SendInput",
                            ErrorMessage = $"SendInput was blocked by the active window or OS security policy (Win32 error {err})."
                        };
                    }

                    if (i + 1 < text.Length)
                    {
                        Thread.Sleep(effectiveDelay);
                    }
                }

                return new TextInsertionOutcome
                {
                    Success = true,
                    MethodUsed = "Unicode Keyboard Injection (SendInput)"
                };
            }
            catch (Exception ex)
            {
                return new TextInsertionOutcome
                {
                    Success = false,
                    MethodUsed = "Unicode SendInput",
                    ErrorMessage = ex.Message
                };
            }
        }

        private static TextInsertionOutcome InsertViaClipboardPreservingContent(string text)
        {
            var outcome = new TextInsertionOutcome { MethodUsed = "Clipboard Paste (Preserved)" };
            Application.Current.Dispatcher.Invoke(() =>
            {
                string? prevUnicode = null;
                bool hadText = false;
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    {
                        prevUnicode = Clipboard.GetText(TextDataFormat.UnicodeText);
                        hadText = true;
                    }
                }
                catch
                {
                    // Ignore inaccessible clipboard formats
                }

                try
                {
                    Clipboard.SetText(text, TextDataFormat.UnicodeText);
                    var inputs = new[]
                    {
                        MakeVirtualKeyInput(VK_CONTROL, false),
                        MakeVirtualKeyInput(VK_V, false),
                        MakeVirtualKeyInput(VK_V, true),
                        MakeVirtualKeyInput(VK_CONTROL, true)
                    };
                    uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
                    if (sent == 0)
                    {
                        outcome.Success = false;
                        outcome.ErrorMessage = "Clipboard paste shortcut (Ctrl+V) was rejected by the active window.";
                        return;
                    }

                    Thread.Sleep(260);
                    outcome.Success = true;
                }
                catch (Exception ex)
                {
                    outcome.Success = false;
                    outcome.ErrorMessage = $"Clipboard fallback failed: {ex.Message}";
                }
                finally
                {
                    try
                    {
                        if (hadText && prevUnicode != null)
                        {
                            Clipboard.SetText(prevUnicode, TextDataFormat.UnicodeText);
                        }
                        else if (!hadText)
                        {
                            Clipboard.Clear();
                        }
                    }
                    catch
                    {
                        // Do not crash if another app briefly locks the clipboard
                    }
                }
            });
            return outcome;
        }

        private static INPUT MakeUnicodeInput(char ch, bool keyUp)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = KEYEVENTF_UNICODE | (keyUp ? KEYEVENTF_KEYUP : 0),
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
        }

        private static INPUT MakeVirtualKeyInput(ushort vk, bool keyUp)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = 0,
                        dwFlags = keyUp ? KEYEVENTF_KEYUP : 0,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
        }
    }
}
