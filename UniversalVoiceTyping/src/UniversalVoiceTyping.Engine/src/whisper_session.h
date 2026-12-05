#pragma once

#include <mutex>
#include <string>
#include <vector>

struct whisper_context;

namespace uvt {

class WhisperSession {
public:
    WhisperSession() = default;
    ~WhisperSession();

    WhisperSession(const WhisperSession&) = delete;
    WhisperSession& operator=(const WhisperSession&) = delete;

    bool load_model(const wchar_t* model_path_utf16, std::string& error_out);
    void unload_model();
    bool is_loaded() const;

    bool transcribe(
        const float* pcm16k,
        int sample_count,
        const char* language_code,
        int threads,
        bool use_beam_search,
        std::string& out_utf8,
        std::string& error_out);

private:
    mutable std::mutex mutex_;
    whisper_context* ctx_ = nullptr;
};

} // namespace uvt
