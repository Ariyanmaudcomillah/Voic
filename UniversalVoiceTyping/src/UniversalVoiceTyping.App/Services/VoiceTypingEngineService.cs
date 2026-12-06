using System;
using System.IO;
using System.Threading;
using UniversalVoiceTyping.App.Native;

namespace UniversalVoiceTyping.App.Services
{
    public sealed class VoiceTypingEngineService : IDisposable
    {
        private readonly object _sync = new object();
        private NativeEngineInterop.LoadedEngineLibrary? _library;
        private IntPtr _handle = IntPtr.Zero;
        private string _loadedModelPath = string.Empty;
        private bool _disposed;

        public bool IsInitialized => _library != null && _handle != IntPtr.Zero;
        public string LoadedDllName => _library?.LoadedDllName ?? "Not loaded";
        public string LoadedModelPath => _loadedModelPath;
        public string InitializationError { get; private set; } = string.Empty;
        internal NativeEngineInterop.UvtCpuCaps CpuCaps => _library?.CpuCaps ?? default;

        public bool Initialize(out string errorMessage)
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    errorMessage = "Engine service has been disposed.";
                    return false;
                }

                if (IsInitialized)
                {
                    errorMessage = string.Empty;
                    return true;
                }

                try
                {
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    _library = NativeEngineInterop.LoadedEngineLibrary.LoadBestAvailable(baseDir);

                    var cfg = new NativeEngineInterop.UvtEngineConfig
                    {
                        preferred_backend = 0, // Auto: WASAPI with WinMM fallback
                        max_record_seconds = 120
                    };

                    int rc = _library.Create(ref cfg, out _handle);
                    if (rc != NativeEngineInterop.UVT_OK || _handle == IntPtr.Zero)
                    {
                        InitializationError = $"Native speech engine failed to create session (code {rc}).";
                        errorMessage = InitializationError;
                        _library.Dispose();
                        _library = null;
                        return false;
                    }

                    InitializationError = string.Empty;
                    errorMessage = string.Empty;
                    return true;
                }
                catch (Exception ex)
                {
                    InitializationError = ex.Message;
                    errorMessage = ex.Message;
                    _library?.Dispose();
                    _library = null;
                    _handle = IntPtr.Zero;
                    return false;
                }
            }
        }

        internal NativeEngineInterop.LoadedEngineLibrary? GetLibraryUnsafe() => _library;
        internal IntPtr GetHandleUnsafe() => _handle;

        public bool IsModelPathInUse(string modelPath)
        {
            lock (_sync)
            {
                if (string.IsNullOrWhiteSpace(_loadedModelPath) || string.IsNullOrWhiteSpace(modelPath))
                {
                    return false;
                }
                return string.Equals(
                    Path.GetFullPath(_loadedModelPath),
                    Path.GetFullPath(modelPath),
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        public bool LoadModel(string modelFilePath, out string errorMessage)
        {
            lock (_sync)
            {
                if (!IsInitialized && !Initialize(out errorMessage))
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(modelFilePath) || !File.Exists(modelFilePath))
                {
                    errorMessage = "Speech model file was not found.";
                    return false;
                }

                if (IsModelPathInUse(modelFilePath) && _library!.IsModelLoaded(_handle) == 1)
                {
                    errorMessage = string.Empty;
                    return true;
                }

                byte[] errBuf = new byte[512];
                int rc = _library!.LoadModel(_handle, modelFilePath, errBuf, errBuf.Length);
                if (rc != NativeEngineInterop.UVT_OK)
                {
                    _loadedModelPath = string.Empty;
                    string nativeErr = NativeEngineInterop.DecodeUtf8Buffer(errBuf);
                    errorMessage = string.IsNullOrWhiteSpace(nativeErr)
                        ? $"Failed to load Whisper model (error {rc})."
                        : nativeErr;
                    return false;
                }

                _loadedModelPath = modelFilePath;
                errorMessage = string.Empty;
                return true;
            }
        }

        public void UnloadModel()
        {
            lock (_sync)
            {
                if (_library != null && _handle != IntPtr.Zero)
                {
                    _library.UnloadModel(_handle);
                }
                _loadedModelPath = string.Empty;
            }
        }

        public bool IsModelLoaded
        {
            get
            {
                lock (_sync)
                {
                    return _library != null && _handle != IntPtr.Zero && _library.IsModelLoaded(_handle) == 1;
                }
            }
        }

        public bool StopCaptureAndTranscribe(
            string languageCode,
            int threads,
            bool useBeamSearch,
            out string recognizedText,
            out string errorMessage)
        {
            recognizedText = string.Empty;
            lock (_sync)
            {
                if (_disposed || !IsInitialized)
                {
                    errorMessage = "Native speech engine is not initialized.";
                    return false;
                }

                int effectiveThreads = ClampInferenceThreads(threads);
                byte[] textBuf = new byte[65536];
                byte[] errBuf = new byte[512];
                ThreadPriority prevPriority = Thread.CurrentThread.Priority;
                int rc;
                try
                {
                    Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                    rc = _library!.StopCaptureAndTranscribe(
                        _handle,
                        languageCode,
                        effectiveThreads,
                        useBeamSearch ? 1 : 0,
                        textBuf,
                        textBuf.Length,
                        errBuf,
                        errBuf.Length);
                }
                finally
                {
                    try { Thread.CurrentThread.Priority = prevPriority; } catch { }
                }

                if (rc != NativeEngineInterop.UVT_OK)
                {
                    string nativeErr = NativeEngineInterop.DecodeUtf8Buffer(errBuf);
                    errorMessage = string.IsNullOrWhiteSpace(nativeErr)
                        ? $"Speech recognition failed (error {rc})."
                        : nativeErr;
                    return false;
                }

                recognizedText = NativeEngineInterop.DecodeUtf8Buffer(textBuf).Trim();
                errorMessage = string.Empty;
                return true;
            }
        }

        public bool TakeChunkAndTranscribe(
            string languageCode,
            int threads,
            bool useBeamSearch,
            out string recognizedText,
            out string errorMessage)
        {
            recognizedText = string.Empty;
            lock (_sync)
            {
                if (_disposed || !IsInitialized)
                {
                    errorMessage = "Native speech engine is not initialized.";
                    return false;
                }

                int effectiveThreads = ClampInferenceThreads(threads);
                byte[] textBuf = new byte[65536];
                byte[] errBuf = new byte[512];
                ThreadPriority prevPriority = Thread.CurrentThread.Priority;
                int rc;
                try
                {
                    Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                    rc = _library!.TakeChunkAndTranscribe(
                        _handle,
                        languageCode,
                        effectiveThreads,
                        useBeamSearch ? 1 : 0,
                        textBuf,
                        textBuf.Length,
                        errBuf,
                        errBuf.Length);
                }
                finally
                {
                    try { Thread.CurrentThread.Priority = prevPriority; } catch { }
                }

                if (rc != NativeEngineInterop.UVT_OK)
                {
                    string nativeErr = NativeEngineInterop.DecodeUtf8Buffer(errBuf);
                    errorMessage = string.IsNullOrWhiteSpace(nativeErr)
                        ? $"Speech recognition failed (error {rc})."
                        : nativeErr;
                    return false;
                }

                recognizedText = NativeEngineInterop.DecodeUtf8Buffer(textBuf).Trim();
                errorMessage = string.Empty;
                return true;
            }
        }

        private static int ClampInferenceThreads(int requestedThreads)
        {
            int cores = Environment.ProcessorCount;
            int maxSafe = cores <= 2 ? 1 : (cores <= 4 ? 2 : Math.Min(4, cores - 2));
            return Math.Max(1, Math.Min(requestedThreads, maxSafe));
        }

        public void CancelCapture()
        {
            if (_disposed) return;
            var lib = _library;
            IntPtr handle = _handle;
            if (lib != null && handle != IntPtr.Zero)
            {
                try
                {
                    lib.CancelCapture(handle);
                }
                catch
                {
                    // Ignore transient cancellation race during shutdown
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            var lib = _library;
            IntPtr handle = _handle;
            if (lib != null && handle != IntPtr.Zero)
            {
                try { lib.CancelCapture(handle); } catch { }
            }

            if (Monitor.TryEnter(_sync, 150))
            {
                try
                {
                    if (_library != null && _handle != IntPtr.Zero)
                    {
                        _library.Destroy(_handle);
                        _handle = IntPtr.Zero;
                    }
                    _library?.Dispose();
                    _library = null;
                    _loadedModelPath = string.Empty;
                }
                finally
                {
                    Monitor.Exit(_sync);
                }
            }
        }
    }
}
