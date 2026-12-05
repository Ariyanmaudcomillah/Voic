using System;
using System.Runtime.InteropServices;

namespace UniversalVoiceTyping.App.Services
{
    public static class OsVersionHelper
    {
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct OSVERSIONINFOEXW
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion;
            public int dwMinorVersion;
            public int dwBuildNumber;
            public int dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szCSDVersion;
            public ushort wServicePackMajor;
            public ushort wServicePackMinor;
            public ushort wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll", SetLastError = true)]
        private static extern int RtlGetVersion(ref OSVERSIONINFOEXW versionInfo);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static Version GetRealWindowsVersion()
        {
            try
            {
                var info = new OSVERSIONINFOEXW
                {
                    dwOSVersionInfoSize = Marshal.SizeOf(typeof(OSVERSIONINFOEXW)),
                    szCSDVersion = string.Empty
                };
                if (RtlGetVersion(ref info) == 0)
                {
                    return new Version(info.dwMajorVersion, info.dwMinorVersion, info.dwBuildNumber, 0);
                }
            }
            catch
            {
                // Fallback to Environment.OSVersion
            }
            return Environment.OSVersion.Version;
        }

        public static bool IsWindows11OrGreater()
        {
            var v = GetRealWindowsVersion();
            return v.Major > 10 || (v.Major == 10 && v.Build >= 22000);
        }

        public static string GetFriendlyOsName()
        {
            var v = GetRealWindowsVersion();
            if (v.Major == 10 && v.Build >= 22000) return $"Windows 11 (Build {v.Build})";
            if (v.Major == 10) return $"Windows 10 (Build {v.Build})";
            if (v.Major == 6 && v.Minor == 3) return "Windows 8.1";
            if (v.Major == 6 && v.Minor == 2) return "Windows 8";
            if (v.Major == 6 && v.Minor == 1) return "Windows 7 SP1";
            return $"Windows {v.Major}.{v.Minor} (Build {v.Build})";
        }

        public static void TryEnableWindows11RoundedCorners(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindows11OrGreater()) return;
            try
            {
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch
            {
                // Safe no-op on Windows 7/8/8.1/10 where DWMWA_WINDOW_CORNER_PREFERENCE is unsupported
            }
        }
    }
}
