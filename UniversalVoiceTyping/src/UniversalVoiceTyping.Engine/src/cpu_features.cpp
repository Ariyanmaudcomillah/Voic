#include "cpu_features.h"

#ifdef _WIN32
#include <windows.h>
#include <intrin.h>
#endif

namespace uvt {

static void query_cpuid(int func, int subfunc, int regs[4]) {
#if defined(_MSC_VER)
    __cpuidex(regs, func, subfunc);
#elif defined(__GNUC__) || defined(__clang__)
    __asm__ __volatile__(
        "cpuid"
        : "=a"(regs[0]), "=b"(regs[1]), "=c"(regs[2]), "=d"(regs[3])
        : "a"(func), "c"(subfunc)
    );
#else
    regs[0] = regs[1] = regs[2] = regs[3] = 0;
#endif
}

static uint64_t query_xcr0() {
#if defined(_MSC_VER)
    return _xgetbv(0);
#elif defined(__GNUC__) || defined(__clang__)
    uint32_t eax = 0, edx = 0;
    __asm__ __volatile__("xgetbv" : "=a"(eax), "=d"(edx) : "c"(0));
    return ((uint64_t)edx << 32) | eax;
#else
    return 0;
#endif
}

void detect_cpu_caps(UvtCpuCaps& caps) {
    caps = {};
#ifdef _WIN32
    SYSTEM_INFO si{};
    GetSystemInfo(&si);
    caps.logical_cores = static_cast<int32_t>(si.dwNumberOfProcessors > 0 ? si.dwNumberOfProcessors : 1);
#else
    caps.logical_cores = 1;
#endif

    int info[4]{};
    query_cpuid(0, 0, info);
    int max_id = info[0];
    if (max_id < 1) {
        return;
    }

    int leaf1[4]{};
    query_cpuid(1, 0, leaf1);
    caps.has_sse2  = (leaf1[3] & (1 << 26)) ? 1 : 0;
    caps.has_sse41 = (leaf1[2] & (1 << 19)) ? 1 : 0;

    bool os_xsave = (leaf1[2] & (1 << 27)) != 0;
    bool cpu_avx  = (leaf1[2] & (1 << 28)) != 0;
    bool cpu_fma  = (leaf1[2] & (1 << 12)) != 0;
    bool cpu_f16c = (leaf1[2] & (1 << 29)) != 0;

    bool ymm_os_enabled = false;
    if (os_xsave) {
        uint64_t xcr0 = query_xcr0();
        ymm_os_enabled = (xcr0 & 0x6) == 0x6; // XMM + YMM state enabled by OS
    }

    if (cpu_avx && ymm_os_enabled) {
        caps.has_avx = 1;
        caps.has_fma = cpu_fma ? 1 : 0;
        caps.has_f16c = cpu_f16c ? 1 : 0;
        if (max_id >= 7) {
            int leaf7[4]{};
            query_cpuid(7, 0, leaf7);
            caps.has_avx2 = (leaf7[1] & (1 << 5)) ? 1 : 0;
        }
    }
}

} // namespace uvt
