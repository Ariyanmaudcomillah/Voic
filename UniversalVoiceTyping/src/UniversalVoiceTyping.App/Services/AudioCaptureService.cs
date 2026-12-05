using System;
using System.Collections.Generic;
using UniversalVoiceTyping.App.Models;
using UniversalVoiceTyping.App.Native;

namespace UniversalVoiceTyping.App.Services
{
    public sealed class AudioCaptureService
    {
        private readonly VoiceTypingEngineService _engine;
        private readonly NativeEngineInterop.UvtLevelCallback _activeLevelDelegate;
        private readonly NativeEngineInterop.UvtErrorCallback _activeErrorDelegate;

        private volatile bool _isMicMonitoring;

        public event Action<float>? InputLevelChanged;
        public event Action<int, string>? CaptureErrorOccurred;
        public event Action? MicTestStoppedAutomatically;

        public AudioCaptureService(VoiceTypingEngineService engine)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _activeLevelDelegate = OnNativeLevel;
            _activeErrorDelegate = OnNativeError;
        }

        private void OnNativeLevel(float level, IntPtr _)
        {
            try
            {
                float safeLevel = float.IsNaN(level) || float.IsInfinity(level) ? 0f : Math.Max(0f, Math.Min(1f, level));
                InputLevelChanged?.Invoke(safeLevel);
            }
            catch
            {
                // Never allow a managed exception to propagate into native audio worker thread
            }
        }

        private void OnNativeError(int code, IntPtr msgPtr, IntPtr _)
        {
            try
            {
                _isMicMonitoring = false;
                string msg = NativeEngineInterop.DecodeUtf8Ptr(msgPtr);
                CaptureErrorOccurred?.Invoke(code, msg);
            }
            catch
            {
                // Never allow a managed exception to propagate into native audio worker thread
            }
        }

        public IReadOnlyList<AudioInputDevice> GetMicrophones(out string errorMessage)
        {
            errorMessage = string.Empty;
            var list = new List<AudioInputDevice>();

            if (!_engine.Initialize(out errorMessage))
            {
                return list;
            }

            var lib = _engine.GetLibraryUnsafe();
            if (lib == null)
            {
                errorMessage = "Audio engine library is not available.";
                return list;
            }

            var raw = new NativeEngineInterop.UvtAudioDevice[32];
            int rc = lib.EnumerateAudioDevices(raw, raw.Length, out int count);
            if (rc == NativeEngineInterop.UVT_ERR_NO_MICROPHONE || count == 0)
            {
                errorMessage = "No microphone detected. Please connect a microphone or enable microphone permissions in Windows.";
                return list;
            }

            int take = Math.Min(count, raw.Length);
            for (int i = 0; i < take; i++)
            {
                list.Add(new AudioInputDevice
                {
                    Id = raw[i].id ?? string.Empty,
                    Name = string.IsNullOrWhiteSpace(raw[i].name) ? $"Microphone {i + 1}" : raw[i].name,
                    IsDefault = raw[i].is_default != 0,
                    BackendType = raw[i].backend_type
                });
            }

            return list;
        }

        public bool StartDictationCapture(string? deviceId, out string errorMessage)
        {
            if (_isMicMonitoring)
            {
                StopMicrophoneTest();
                MicTestStoppedAutomatically?.Invoke();
            }

            if (!_engine.Initialize(out errorMessage))
            {
                return false;
            }

            var lib = _engine.GetLibraryUnsafe();
            IntPtr handle = _engine.GetHandleUnsafe();
            if (lib == null || handle == IntPtr.Zero)
            {
                errorMessage = "Speech engine is not ready.";
                return false;
            }

            byte[] errBuf = new byte[512];
            string? targetDevice = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
            int rc = lib.StartCapture(handle, targetDevice, _activeLevelDelegate, _activeErrorDelegate, IntPtr.Zero, errBuf, errBuf.Length);
            if (rc != NativeEngineInterop.UVT_OK)
            {
                string nativeErr = NativeEngineInterop.DecodeUtf8Buffer(errBuf);
                errorMessage = string.IsNullOrWhiteSpace(nativeErr)
                    ? $"Unable to start microphone capture (code {rc})."
                    : nativeErr;
                return false;
            }

            errorMessage = string.Empty;
            return true;
        }

        public bool StartMicrophoneTest(string? deviceId, out string errorMessage)
        {
            if (!_engine.Initialize(out errorMessage))
            {
                return false;
            }

            var lib = _engine.GetLibraryUnsafe();
            IntPtr handle = _engine.GetHandleUnsafe();
            if (lib == null || handle == IntPtr.Zero)
            {
                errorMessage = "Audio engine is not ready.";
                return false;
            }

            byte[] errBuf = new byte[512];
            string? targetDevice = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
            int rc = lib.StartMicMonitor(handle, targetDevice, _activeLevelDelegate, _activeErrorDelegate, IntPtr.Zero, errBuf, errBuf.Length);
            if (rc != NativeEngineInterop.UVT_OK)
            {
                string nativeErr = NativeEngineInterop.DecodeUtf8Buffer(errBuf);
                errorMessage = string.IsNullOrWhiteSpace(nativeErr)
                    ? $"Unable to test microphone (code {rc})."
                    : nativeErr;
                return false;
            }

            _isMicMonitoring = true;
            errorMessage = string.Empty;
            return true;
        }

        public void StopMicrophoneTest()
        {
            _isMicMonitoring = false;
            var lib = _engine.GetLibraryUnsafe();
            IntPtr handle = _engine.GetHandleUnsafe();
            if (lib != null && handle != IntPtr.Zero)
            {
                lib.StopMicMonitor(handle);
            }
            InputLevelChanged?.Invoke(0f);
        }
    }
}
