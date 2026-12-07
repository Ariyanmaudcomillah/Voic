#include "uvt_engine.h"
#include "audio_capture.h"
#include "cpu_features.h"
#include "whisper_session.h"

#include <algorithm>
#include <cmath>
#include <cstring>
#include <memory>
#include <string>
#include <vector>

struct UvtEngineHandle {
    uvt::AudioCapture capture;
    uvt::WhisperSession whisper;

    explicit UvtEngineHandle(int32_t max_seconds) : capture(max_seconds) {}
};

namespace {

void write_err(char* err_buf, int32_t err_buf_len, const std::string& msg) {
    if (!err_buf || err_buf_len <= 0) return;
    size_t copy_len = std::min<size_t>(msg.size(), static_cast<size_t>(err_buf_len - 1));
    if (copy_len > 0) {
        std::memcpy(err_buf, msg.data(), copy_len);
    }
    err_buf[copy_len] = '\0';
}

} // namespace

extern "C" {

UVT_API void UVT_CALL uvt_get_cpu_caps(UvtCpuCaps* out_caps) {
    if (!out_caps) return;
    uvt::detect_cpu_caps(*out_caps);
}

UVT_API int32_t UVT_CALL uvt_enumerate_audio_devices(
    UvtAudioDevice* out_devices,
    int32_t max_devices,
    int32_t* out_count) {

    if (out_count) *out_count = 0;
    std::vector<UvtAudioDevice> list;
    int32_t rc = uvt::AudioCapture::enumerate_devices(list);
    if (out_count) {
        *out_count = static_cast<int32_t>(list.size());
    }
    if (out_devices && max_devices > 0 && !list.empty()) {
        int32_t copy_n = std::min<int32_t>(max_devices, static_cast<int32_t>(list.size()));
        for (int32_t i = 0; i < copy_n; ++i) {
            out_devices[i] = list[static_cast<size_t>(i)];
        }
    }
    return rc;
}

UVT_API int32_t UVT_CALL uvt_create(
    const UvtEngineConfig* config,
    UvtEngineHandle** out_handle) {

    if (!out_handle) return UVT_ERR_INVALID_ARG;
    int32_t max_sec = (config && config->max_record_seconds > 0) ? config->max_record_seconds : 120;
    auto* handle = new (std::nothrow) UvtEngineHandle(max_sec);
    if (!handle) return UVT_ERR_INTERNAL;
    *out_handle = handle;
    return UVT_OK;
}

UVT_API void UVT_CALL uvt_destroy(UvtEngineHandle* handle) {
    delete handle;
}

UVT_API int32_t UVT_CALL uvt_load_model(
    UvtEngineHandle* handle,
    const wchar_t* model_path_utf16,
    char* err_buf,
    int32_t err_buf_len) {

    if (!handle) {
        write_err(err_buf, err_buf_len, "Engine handle is null.");
        return UVT_ERR_INVALID_ARG;
    }
    std::string err;
    if (!handle->whisper.load_model(model_path_utf16, err)) {
        write_err(err_buf, err_buf_len, err);
        return UVT_ERR_MODEL_LOAD;
    }
    write_err(err_buf, err_buf_len, "");
    return UVT_OK;
}

UVT_API void UVT_CALL uvt_unload_model(UvtEngineHandle* handle) {
    if (!handle) return;
    handle->whisper.unload_model();
}

UVT_API int32_t UVT_CALL uvt_is_model_loaded(UvtEngineHandle* handle) {
    if (!handle) return 0;
    return handle->whisper.is_loaded() ? 1 : 0;
}

UVT_API int32_t UVT_CALL uvt_start_capture(
    UvtEngineHandle* handle,
    const wchar_t* device_id_or_null,
    UvtLevelCallback level_cb,
    UvtErrorCallback error_cb,
    void* user_data,
    char* err_buf,
    int32_t err_buf_len) {

    if (!handle) {
        write_err(err_buf, err_buf_len, "Engine handle is null.");
        return UVT_ERR_INVALID_ARG;
    }
    if (!handle->whisper.is_loaded()) {
        write_err(err_buf, err_buf_len, "Speech model is not loaded. Download and verify a model in Language Manager first.");
        return UVT_ERR_MODEL_NOT_LOADED;
    }
    std::string err;
    int32_t rc = handle->capture.start(device_id_or_null, 0, true, level_cb, error_cb, user_data, err);
    if (rc != UVT_OK) {
        write_err(err_buf, err_buf_len, err);
    } else {
        write_err(err_buf, err_buf_len, "");
    }
    return rc;
}

static bool has_speech_energy(const std::vector<float>& pcm) {
    if (pcm.size() < 2400) { // < 0.15s at 16kHz
        return false;
    }

    constexpr size_t kFrameSize = 320; // 20ms at 16kHz
    size_t active_frames = 0;
    float global_peak = 0.0f;
    double active_sum_sq = 0.0;
    size_t active_samples = 0;

    for (size_t start = 0; start < pcm.size(); start += kFrameSize) {
        size_t end = std::min(pcm.size(), start + kFrameSize);
        size_t count = end - start;
        double frame_sq = 0.0;
        float frame_peak = 0.0f;
        for (size_t i = start; i < end; ++i) {
            float s = pcm[i];
            float a = s < 0.0f ? -s : s;
            if (a > frame_peak) frame_peak = a;
            frame_sq += static_cast<double>(s) * static_cast<double>(s);
        }
        if (frame_peak > global_peak) global_peak = frame_peak;
        double frame_rms = std::sqrt(frame_sq / static_cast<double>(count));
        if (frame_rms >= 0.0025 || (frame_peak >= 0.008f && frame_rms >= 0.0015)) {
            ++active_frames;
            active_sum_sq += frame_sq;
            active_samples += count;
        }
    }

    if (active_frames < 2 || active_samples == 0 || global_peak < 0.006f) {
        return false;
    }

    double active_rms = std::sqrt(active_sum_sq / static_cast<double>(active_samples));
    return active_rms >= 0.0020;
}

UVT_API int32_t UVT_CALL uvt_stop_capture_and_transcribe(
    UvtEngineHandle* handle,
    const char* language_code,
    int32_t threads,
    int32_t use_beam_search,
    char* out_text_utf8,
    int32_t out_text_cap,
    char* err_buf,
    int32_t err_buf_len) {

    if (!handle || !out_text_utf8 || out_text_cap <= 0) {
        write_err(err_buf, err_buf_len, "Invalid arguments passed to stop_capture_and_transcribe.");
        return UVT_ERR_INVALID_ARG;
    }

    std::vector<float> pcm;
    handle->capture.stop(&pcm);

    if (!handle->whisper.is_loaded()) {
        write_err(err_buf, err_buf_len, "Speech model is not loaded.");
        return UVT_ERR_MODEL_NOT_LOADED;
    }

    if (!has_speech_energy(pcm)) {
        out_text_utf8[0] = '\0';
        write_err(err_buf, err_buf_len, "");
        return UVT_OK;
    }

    std::string utf8_text;
    std::string err;
    if (!handle->whisper.transcribe(pcm.data(), static_cast<int>(pcm.size()), language_code, threads, use_beam_search != 0, utf8_text, err)) {
        write_err(err_buf, err_buf_len, err);
        return UVT_ERR_TRANSCRIBE;
    }

    if (static_cast<int32_t>(utf8_text.size() + 1) > out_text_cap) {
        write_err(err_buf, err_buf_len, "Output text buffer too small.");
        return UVT_ERR_BUFFER_TOO_SMALL;
    }

    if (!utf8_text.empty()) {
        std::memcpy(out_text_utf8, utf8_text.data(), utf8_text.size());
    }
    out_text_utf8[utf8_text.size()] = '\0';
    write_err(err_buf, err_buf_len, "");
    return UVT_OK;
}

UVT_API int32_t UVT_CALL uvt_take_chunk_and_transcribe(
    UvtEngineHandle* handle,
    const char* language_code,
    int32_t threads,
    int32_t use_beam_search,
    char* out_text_utf8,
    int32_t out_text_cap,
    char* err_buf,
    int32_t err_buf_len) {

    if (!handle || !out_text_utf8 || out_text_cap <= 0) {
        write_err(err_buf, err_buf_len, "Invalid arguments passed to take_chunk_and_transcribe.");
        return UVT_ERR_INVALID_ARG;
    }

    std::vector<float> pcm;
    handle->capture.take_recorded_chunk(pcm);

    if (!handle->whisper.is_loaded()) {
        write_err(err_buf, err_buf_len, "Speech model is not loaded.");
        return UVT_ERR_MODEL_NOT_LOADED;
    }

    if (!has_speech_energy(pcm)) {
        out_text_utf8[0] = '\0';
        write_err(err_buf, err_buf_len, "");
        return UVT_OK;
    }

    std::string utf8_text;
    std::string err;
    if (!handle->whisper.transcribe(pcm.data(), static_cast<int>(pcm.size()), language_code, threads, use_beam_search != 0, utf8_text, err)) {
        write_err(err_buf, err_buf_len, err);
        return UVT_ERR_TRANSCRIBE;
    }

    if (static_cast<int32_t>(utf8_text.size() + 1) > out_text_cap) {
        write_err(err_buf, err_buf_len, "Output text buffer too small.");
        return UVT_ERR_BUFFER_TOO_SMALL;
    }

    if (!utf8_text.empty()) {
        std::memcpy(out_text_utf8, utf8_text.data(), utf8_text.size());
    }
    out_text_utf8[utf8_text.size()] = '\0';
    write_err(err_buf, err_buf_len, "");
    return UVT_OK;
}

UVT_API int32_t UVT_CALL uvt_cancel_capture(UvtEngineHandle* handle) {
    if (!handle) return UVT_ERR_INVALID_ARG;
    handle->capture.cancel();
    return UVT_OK;
}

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
    int32_t err_buf_len) {

    if (!handle || !out_text_utf8 || out_text_cap <= 0) {
        write_err(err_buf, err_buf_len, "Invalid arguments passed to uvt_transcribe_pcm16k.");
        return UVT_ERR_INVALID_ARG;
    }
    if (!handle->whisper.is_loaded()) {
        write_err(err_buf, err_buf_len, "Speech model is not loaded.");
        return UVT_ERR_MODEL_NOT_LOADED;
    }

    std::string utf8_text;
    std::string err;
    if (!handle->whisper.transcribe(samples, sample_count, language_code, threads, use_beam_search != 0, utf8_text, err)) {
        write_err(err_buf, err_buf_len, err);
        return UVT_ERR_TRANSCRIBE;
    }

    if (static_cast<int32_t>(utf8_text.size() + 1) > out_text_cap) {
        write_err(err_buf, err_buf_len, "Output text buffer too small.");
        return UVT_ERR_BUFFER_TOO_SMALL;
    }

    if (!utf8_text.empty()) {
        std::memcpy(out_text_utf8, utf8_text.data(), utf8_text.size());
    }
    out_text_utf8[utf8_text.size()] = '\0';
    write_err(err_buf, err_buf_len, "");
    return UVT_OK;
}

UVT_API int32_t UVT_CALL uvt_start_mic_monitor(
    UvtEngineHandle* handle,
    const wchar_t* device_id_or_null,
    UvtLevelCallback level_cb,
    UvtErrorCallback error_cb,
    void* user_data,
    char* err_buf,
    int32_t err_buf_len) {

    if (!handle) {
        write_err(err_buf, err_buf_len, "Engine handle is null.");
        return UVT_ERR_INVALID_ARG;
    }
    std::string err;
    int32_t rc = handle->capture.start(device_id_or_null, 0, false, level_cb, error_cb, user_data, err);
    if (rc != UVT_OK) {
        write_err(err_buf, err_buf_len, err);
    } else {
        write_err(err_buf, err_buf_len, "");
    }
    return rc;
}

UVT_API void UVT_CALL uvt_stop_mic_monitor(UvtEngineHandle* handle) {
    if (!handle) return;
    handle->capture.cancel();
}

} // extern "C"
