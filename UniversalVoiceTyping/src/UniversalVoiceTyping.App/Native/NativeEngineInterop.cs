using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace UniversalVoiceTyping.App.Native
{
    internal static class NativeEngineInterop
    {
        public const int UVT_OK = 0;
        public const int UVT_ERR_INVALID_ARG = -1;
        public const int UVT_ERR_NO_MICROPHONE = -2;
        public const int UVT_ERR_MIC_UNAVAILABLE = -3;
        public const int UVT_ERR_MIC_UNPLUGGED = -4;
        public const int UVT_ERR_MODEL_LOAD = -5;
        public const int UVT_ERR_MODEL_NOT_LOADED = -6;
        public const int UVT_ERR_TRANSCRIBE = -7;
        public const int UVT_ERR_BUSY = -8;
        public const int UVT_ERR_BUFFER_TOO_SMALL = -9;
        public const int UVT_ERR_INTERNAL = -10;

        [StructLayout(LayoutKind.Sequential)]
        public struct UvtCpuCaps
        {
            public int has_sse2;
            public int has_sse41;
            public int has_avx;
            public int has_avx2;
            public int has_fma;
            public int has_f16c;
            public int logical_cores;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct UvtAudioDevice
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string id;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string name;

            public int is_default;
            public int backend_type;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct UvtEngineConfig
        {
            public int preferred_backend;
            public int max_record_seconds;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void UvtLevelCallback(float rmsLevel, IntPtr userData);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void UvtErrorCallback(int errorCode, IntPtr utf8Message, IntPtr userData);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void FnGetCpuCaps(out UvtCpuCaps caps);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int FnEnumerateAudioDevices([Out] UvtAudioDevice[]? devices, int maxDevices, out int outCount);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int FnCreate(ref UvtEngineConfig config, out IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void FnDestroy(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        public delegate int FnLoadModel(IntPtr handle, string modelPath, byte[] errBuf, int errBufLen);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void FnUnloadModel(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int FnIsModelLoaded(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        public delegate int FnStartCapture(
            IntPtr handle,
            string? deviceIdOrNull,
            UvtLevelCallback? levelCb,
            UvtErrorCallback? errorCb,
            IntPtr userData,
            byte[] errBuf,
            int errBufLen);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int FnStopCaptureAndTranscribe(
            IntPtr handle,
            [MarshalAs(UnmanagedType.LPStr)] string languageCode,
            int threads,
            int useBeamSearch,
            byte[] outTextUtf8,
            int outTextCap,
            byte[] errBuf,
            int errBufLen);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int FnTakeChunkAndTranscribe(
            IntPtr handle,
            [MarshalAs(UnmanagedType.LPStr)] string languageCode,
            int threads,
            int useBeamSearch,
            byte[] outTextUtf8,
            int outTextCap,
            byte[] errBuf,
            int errBufLen);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate int FnCancelCapture(IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        public delegate int FnStartMicMonitor(
            IntPtr handle,
            string? deviceIdOrNull,
            UvtLevelCallback? levelCb,
            UvtErrorCallback? errorCb,
            IntPtr userData,
            byte[] errBuf,
            int errBufLen);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void FnStopMicMonitor(IntPtr handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr hModule);

        public static string DecodeUtf8Buffer(byte[] buf)
        {
            int len = Array.IndexOf<byte>(buf, 0);
            if (len < 0) len = buf.Length;
            return Encoding.UTF8.GetString(buf, 0, len);
        }

        public static string DecodeUtf8Ptr(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return string.Empty;
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return string.Empty;
            byte[] bytes = new byte[len];
            Marshal.Copy(ptr, bytes, 0, len);
            return Encoding.UTF8.GetString(bytes);
        }

        public sealed class LoadedEngineLibrary : IDisposable
        {
            private IntPtr _module;

            public string LoadedDllName { get; }
            public UvtCpuCaps CpuCaps { get; }

            public FnGetCpuCaps GetCpuCaps { get; }
            public FnEnumerateAudioDevices EnumerateAudioDevices { get; }
            public FnCreate Create { get; }
            public FnDestroy Destroy { get; }
            public FnLoadModel LoadModel { get; }
            public FnUnloadModel UnloadModel { get; }
            public FnIsModelLoaded IsModelLoaded { get; }
            public FnStartCapture StartCapture { get; }
            public FnStopCaptureAndTranscribe StopCaptureAndTranscribe { get; }
            public FnTakeChunkAndTranscribe TakeChunkAndTranscribe { get; }
            public FnCancelCapture CancelCapture { get; }
            public FnStartMicMonitor StartMicMonitor { get; }
            public FnStopMicMonitor StopMicMonitor { get; }

            private LoadedEngineLibrary(IntPtr module, string dllName)
            {
                _module = module;
                LoadedDllName = dllName;
                GetCpuCaps = GetDelegate<FnGetCpuCaps>("uvt_get_cpu_caps");
                EnumerateAudioDevices = GetDelegate<FnEnumerateAudioDevices>("uvt_enumerate_audio_devices");
                Create = GetDelegate<FnCreate>("uvt_create");
                Destroy = GetDelegate<FnDestroy>("uvt_destroy");
                LoadModel = GetDelegate<FnLoadModel>("uvt_load_model");
                UnloadModel = GetDelegate<FnUnloadModel>("uvt_unload_model");
                IsModelLoaded = GetDelegate<FnIsModelLoaded>("uvt_is_model_loaded");
                StartCapture = GetDelegate<FnStartCapture>("uvt_start_capture");
                StopCaptureAndTranscribe = GetDelegate<FnStopCaptureAndTranscribe>("uvt_stop_capture_and_transcribe");
                TakeChunkAndTranscribe = GetDelegate<FnTakeChunkAndTranscribe>("uvt_take_chunk_and_transcribe");
                CancelCapture = GetDelegate<FnCancelCapture>("uvt_cancel_capture");
                StartMicMonitor = GetDelegate<FnStartMicMonitor>("uvt_start_mic_monitor");
                StopMicMonitor = GetDelegate<FnStopMicMonitor>("uvt_stop_mic_monitor");

                GetCpuCaps(out var caps);
                CpuCaps = caps;
            }

            private T GetDelegate<T>(string name) where T : Delegate
            {
                IntPtr addr = GetProcAddress(_module, name);
                if (addr == IntPtr.Zero)
                {
                    throw new EntryPointNotFoundException($"Native export '{name}' not found in {LoadedDllName}.");
                }
                return Marshal.GetDelegateForFunctionPointer<T>(addr);
            }

            public static LoadedEngineLibrary LoadBestAvailable(string baseDirectory)
            {
                string sse2Path = Path.Combine(baseDirectory, "UniversalVoiceTyping.Engine.sse2.dll");
                string avx2Path = Path.Combine(baseDirectory, "UniversalVoiceTyping.Engine.avx2.dll");

                // Probe SSE2 DLL first so CPUID + XGETBV runs safely even on Windows 7 CPUs without AVX2
                if (File.Exists(sse2Path))
                {
                    IntPtr sseMod = LoadLibraryW(sse2Path);
                    if (sseMod == IntPtr.Zero)
                    {
                        int err = Marshal.GetLastWin32Error();
                        throw new DllNotFoundException($"Failed to load {Path.GetFileName(sse2Path)} (Win32 error {err}).");
                    }

                    var sseLib = new LoadedEngineLibrary(sseMod, Path.GetFileName(sse2Path));
                    if (sseLib.CpuCaps.has_avx2 != 0 && sseLib.CpuCaps.has_fma != 0 && File.Exists(avx2Path))
                    {
                        IntPtr avxMod = LoadLibraryW(avx2Path);
                        if (avxMod != IntPtr.Zero)
                        {
                            sseLib.Dispose();
                            return new LoadedEngineLibrary(avxMod, Path.GetFileName(avx2Path));
                        }
                    }
                    return sseLib;
                }

                if (File.Exists(avx2Path))
                {
                    var baseline = CpuCapabilities.DetectSafeBaseline();
                    if (!baseline.HasSse2)
                    {
                        throw new PlatformNotSupportedException("This processor does not support SSE2 instructions required by the speech engine.");
                    }

                    IntPtr avxMod = LoadLibraryW(avx2Path);
                    if (avxMod == IntPtr.Zero)
                    {
                        int err = Marshal.GetLastWin32Error();
                        throw new DllNotFoundException($"Failed to load {Path.GetFileName(avx2Path)} (Win32 error {err}).");
                    }
                    return new LoadedEngineLibrary(avxMod, Path.GetFileName(avx2Path));
                }

                throw new DllNotFoundException(
                    "Native speech engine DLL is missing. Expected UniversalVoiceTyping.Engine.sse2.dll or UniversalVoiceTyping.Engine.avx2.dll in " + baseDirectory);
            }

            public void Dispose()
            {
                if (_module != IntPtr.Zero)
                {
                    FreeLibrary(_module);
                    _module = IntPtr.Zero;
                }
            }
        }
    }
}
