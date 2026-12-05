#pragma once

#include <stdint.h>
#include <stddef.h>

#ifdef _WIN32
  #ifdef UVT_ENGINE_EXPORTS
    #define UVT_API __declspec(dllexport)
  #else
    #define UVT_API __declspec(dllimport)
  #endif
  #define UVT_CALL __cdecl
#else
  #define UVT_API
  #define UVT_CALL
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef struct UvtEngineHandle UvtEngineHandle;

typedef struct UvtCpuCaps {
    int32_t has_sse2;
    int32_t has_sse41;
    int32_t has_avx;
    int32_t has_avx2;
    int32_t has_fma;
    int32_t has_f16c;
    int32_t logical_cores;
} UvtCpuCaps;

typedef struct UvtAudioDevice {
    wchar_t id[256];
    wchar_t name[256];
    int32_t is_default;
    int32_t backend_type; // 0 = WASAPI, 1 = WinMM
} UvtAudioDevice;

typedef struct UvtEngineConfig {
    int32_t preferred_backend; // 0 = Auto (WASAPI -> WinMM), 1 = WASAPI, 2 = WinMM
    int32_t max_record_seconds; // Safety cap to prevent unbounded memory growth (e.g. 120s)
} UvtEngineConfig;

// Error codes returned by uvt_* functions
enum UvtStatus {
    UVT_OK = 0,
    UVT_ERR_INVALID_ARG = -1,
    UVT_ERR_NO_MICROPHONE = -2,
    UVT_ERR_MIC_UNAVAILABLE = -3,
    UVT_ERR_MIC_UNPLUGGED = -4,
    UVT_ERR_MODEL_LOAD = -5,
    UVT_ERR_MODEL_NOT_LOADED = -6,
    UVT_ERR_TRANSCRIBE = -7,
    UVT_ERR_BUSY = -8,
    UVT_ERR_BUFFER_TOO_SMALL = -9,
    UVT_ERR_INTERNAL = -10
};

typedef void (UVT_CALL *UvtLevelCallback)(float rms_level, void* user_data);
typedef void (UVT_CALL *UvtErrorCallback)(int32_t error_code, const char* utf8_message, void* user_data);

UVT_API void UVT_CALL uvt_get_cpu_caps(UvtCpuCaps* out_caps);

UVT_API int32_t UVT_CALL uvt_enumerate_audio_devices(
    UvtAudioDevice* out_devices,
    int32_t max_devices,
    int32_t* out_count);

UVT_API int32_t UVT_CALL uvt_create(
    const UvtEngineConfig* config,
    UvtEngineHandle** out_handle);

UVT_API void UVT_CALL uvt_destroy(UvtEngineHandle* handle);

UVT_API int32_t UVT_CALL uvt_load_model(
    UvtEngineHandle* handle,
    const wchar_t* model_path_utf16,
    char* err_buf,
    int32_t err_buf_len);

UVT_API void UVT_CALL uvt_unload_model(UvtEngineHandle* handle);

UVT_API int32_t UVT_CALL uvt_is_model_loaded(UvtEngineHandle* handle);

UVT_API int32_t UVT_CALL uvt_start_capture(
    UvtEngineHandle* handle,
    const wchar_t* device_id_or_null,
    UvtLevelCallback level_cb,
    UvtErrorCallback error_cb,
    void* user_data,
    char* err_buf,
    int32_t err_buf_len);

UVT_API int32_t UVT_CALL uvt_stop_capture_and_transcribe(
    UvtEngineHandle* handle,
    const char* language_code,
    int32_t threads,
    int32_t use_beam_search,
    char* out_text_utf8,
    int32_t out_text_cap,
    char* err_buf,
    int32_t err_buf_len);

UVT_API int32_t UVT_CALL uvt_take_chunk_and_transcribe(
    UvtEngineHandle* handle,
    const char* language_code,
    int32_t threads,
    int32_t use_beam_search,
    char* out_text_utf8,
    int32_t out_text_cap,
    char* err_buf,
    int32_t err_buf_len);

UVT_API int32_t UVT_CALL uvt_cancel_capture(UvtEngineHandle* handle);

UVT_API int32_t UVT_CALL uvt_transcribe_pcm16k(
    UvtEngineHandle* handle,
    const float* samples,
    int32_t sample_count,
    const char* language_code,
    int32_t threads,
    int32_t use_beam_search,
    char* out_text_utf8,
    int32_t out_text_cap,
    char* err_buf,
    int32_t err_buf_len);

UVT_API int32_t UVT_CALL uvt_start_mic_monitor(
    UvtEngineHandle* handle,
    const wchar_t* device_id_or_null,
    UvtLevelCallback level_cb,
    UvtErrorCallback error_cb,
    void* user_data,
    char* err_buf,
    int32_t err_buf_len);

UVT_API void UVT_CALL uvt_stop_mic_monitor(UvtEngineHandle* handle);

#ifdef __cplusplus
}
#endif
