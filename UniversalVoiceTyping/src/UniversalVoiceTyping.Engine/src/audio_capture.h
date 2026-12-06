#pragma once

#include "uvt_engine.h"
#include <atomic>
#include <chrono>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace uvt {

class AudioCapture {
public:
    explicit AudioCapture(int32_t max_record_seconds = 120);
    ~AudioCapture();

    AudioCapture(const AudioCapture&) = delete;
    AudioCapture& operator=(const AudioCapture&) = delete;

    static int32_t enumerate_devices(std::vector<UvtAudioDevice>& devices);

    int32_t start(
        const wchar_t* device_id_or_null,
        int32_t preferred_backend,
        bool record_samples,
        UvtLevelCallback level_cb,
        UvtErrorCallback error_cb,
        void* user_data,
        std::string& error_out);

    void stop(std::vector<float>* out_pcm16k);
    void cancel();
    void take_recorded_chunk(std::vector<float>& out_pcm16k);
    bool is_running() const { return running_.load(); }

private:
    void wasapi_loop(std::wstring device_id, bool record_samples);
    void winmm_loop(std::wstring device_id, bool record_samples);
    void push_pcm16k(const float* mono_samples, size_t count, uint32_t src_rate, bool record_samples);
    static float compute_rms(const float* samples, size_t count);

    int32_t max_record_seconds_;
    std::atomic<bool> running_{false};
    std::atomic<bool> stop_requested_{false};
    std::thread worker_;

    std::mutex buffer_mutex_;
    std::vector<float> pcm16k_buffer_;
    double resample_pos_ = 0.0;
    float prev_sample_ = 0.0f;

    std::chrono::steady_clock::time_point last_level_emit_{};
    float pending_peak_rms_ = 0.0f;

    UvtLevelCallback level_cb_ = nullptr;
    UvtErrorCallback error_cb_ = nullptr;
    void* user_data_ = nullptr;
};

} // namespace uvt
