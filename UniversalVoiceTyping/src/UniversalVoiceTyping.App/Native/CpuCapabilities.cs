using System;
using System.Runtime.InteropServices;

namespace UniversalVoiceTyping.App.Native
{
    public sealed class CpuDetectionSummary
    {
        public bool HasSse2 { get; set; }
        public bool HasAvx2 { get; set; }
        public bool Is64BitProcess { get; set; }
        public string RecommendedEngineVariant => HasAvx2 ? "AVX2 (High Speed)" : "SSE2 (Legacy CPU Compatible)";
    }

    public static class CpuCapabilities
    {
        private const int PF_XMMI64_INSTRUCTIONS_AVAILABLE = 10; // SSE2
        private const int PF_AVX2_INSTRUCTIONS_AVAILABLE = 40;   // Win10+ only

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsProcessorFeaturePresent(int processorFeature);

        public static CpuDetectionSummary DetectSafeBaseline()
        {
            bool hasSse2 = false;
            bool hasAvx2 = false;
            try
            {
                hasSse2 = IsProcessorFeaturePresent(PF_XMMI64_INSTRUCTIONS_AVAILABLE);
                // PF_AVX2_INSTRUCTIONS_AVAILABLE returns false on Windows 7/8 even on AVX2 CPUs,
                // so we refine AVX2 via native uvt_get_cpu_caps after loading SSE2 DLL first.
                hasAvx2 = IsProcessorFeaturePresent(PF_AVX2_INSTRUCTIONS_AVAILABLE);
            }
            catch
            {
                hasSse2 = true;
            }

            return new CpuDetectionSummary
            {
                HasSse2 = hasSse2,
                HasAvx2 = hasAvx2,
                Is64BitProcess = Environment.Is64BitProcess
            };
        }
    }
}
