#include "whisper_session.h"
#include "whisper.h"

#ifdef _WIN32
#include <windows.h>
#endif

#include <algorithm>
#include <cstdio>
#include <vector>

namespace uvt {

namespace {

std::string utf16_to_utf8(const wchar_t* wstr) {
    if (!wstr || !*wstr) return {};
#ifdef _WIN32
    int size = WideCharToMultiByte(CP_UTF8, 0, wstr, -1, nullptr, 0, nullptr, nullptr);
    if (size <= 1) return {};
    std::string result(static_cast<size_t>(size - 1), '\0');
    WideCharToMultiByte(CP_UTF8, 0, wstr, -1, result.data(), size, nullptr, nullptr);
    return result;
#else
    return {};
#endif
}

bool is_ascii(const std::wstring& s) {
    for (wchar_t ch : s) {
        if (ch > 0x7F) return false;
    }
    return true;
}

std::string trim_whitespace(const std::string& s) {
    size_t start = s.find_first_not_of(" \t\r\n");
    if (start == std::string::npos) return {};
    size_t end = s.find_last_not_of(" \t\r\n");
    return s.substr(start, end - start + 1);
}

} // namespace

WhisperSession::~WhisperSession() {
    unload_model();
}

bool WhisperSession::load_model(const wchar_t* model_path_utf16, std::string& error_out) {
    if (!model_path_utf16 || !*model_path_utf16) {
        error_out = "Model path cannot be empty.";
        return false;
    }

    std::lock_guard<std::mutex> lock(mutex_);
    if (ctx_) {
        whisper_free(ctx_);
        ctx_ = nullptr;
    }

    whisper_context_params cparams = whisper_context_default_params();
    cparams.use_gpu = false; // CPU inference required for broad Windows 7-11 compatibility

    std::wstring path_w(model_path_utf16);
#ifdef _WIN32
    DWORD attrs = GetFileAttributesW(path_w.c_str());
    if (attrs == INVALID_FILE_ATTRIBUTES) {
        error_out = "Model file does not exist at the configured path.";
        return false;
    }

    // Try 8.3 short ASCII path first so whisper_init_from_file_with_params handles non-ASCII Windows usernames cleanly
    std::string path_for_whisper;
    if (is_ascii(path_w)) {
        path_for_whisper = utf16_to_utf8(path_w.c_str());
    } else {
        wchar_t short_buf[MAX_PATH * 2]{};
        DWORD short_len = GetShortPathNameW(path_w.c_str(), short_buf, static_cast<DWORD>(std::size(short_buf)));
        if (short_len > 0 && is_ascii(short_buf)) {
            path_for_whisper = utf16_to_utf8(short_buf);
        }
    }

    if (!path_for_whisper.empty()) {
        ctx_ = whisper_init_from_file_with_params(path_for_whisper.c_str(), cparams);
    } else {
        // Fallback: open via _wfopen and initialize from memory buffer
        FILE* f = _wfopen(path_w.c_str(), L"rb");
        if (!f) {
            error_out = "Unable to open model file for reading.";
            return false;
        }
        _fseeki64(f, 0, SEEK_END);
        __int64 fsize = _ftelli64(f);
        _fseeki64(f, 0, SEEK_SET);
        if (fsize <= 0) {
            fclose(f);
            error_out = "Model file is empty or unreadable.";
            return false;
        }
        std::vector<uint8_t> buf(static_cast<size_t>(fsize));
        size_t read_bytes = fread(buf.data(), 1, buf.size(), f);
        fclose(f);
        if (read_bytes != buf.size()) {
            error_out = "Failed to read full model file into memory.";
            return false;
        }
        ctx_ = whisper_init_from_buffer_with_params(buf.data(), buf.size(), cparams);
    }
#else
    std::string utf8_path = utf16_to_utf8(path_w.c_str());
    ctx_ = whisper_init_from_file_with_params(utf8_path.c_str(), cparams);
#endif

    if (!ctx_) {
        error_out = "Failed to initialize Whisper model. The GGML file may be corrupted or unsupported.";
        return false;
    }

    return true;
}

void WhisperSession::unload_model() {
    std::lock_guard<std::mutex> lock(mutex_);
    if (ctx_) {
        whisper_free(ctx_);
        ctx_ = nullptr;
    }
}

bool WhisperSession::is_loaded() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return ctx_ != nullptr;
}

bool WhisperSession::transcribe(
    const float* pcm16k,
    int sample_count,
    const char* language_code,
    int threads,
    bool use_beam_search,
    std::string& out_utf8,
    std::string& error_out) {

    out_utf8.clear();
    std::lock_guard<std::mutex> lock(mutex_);
    if (!ctx_) {
        error_out = "Speech model is not loaded.";
        return false;
    }

    if (!pcm16k || sample_count <= 0) {
        return true; // Nothing recorded
    }

    // Pad audio shorter than 1.0s (16000 samples) because Whisper expects >= 1s segments,
    // and gently boost quiet laptop microphones into Whisper's reliable dynamic range.
    float peak = 0.0f;
    for (int i = 0; i < sample_count; ++i) {
        float a = pcm16k[i] < 0.0f ? -pcm16k[i] : pcm16k[i];
        if (a > peak) peak = a;
    }

    float gain = 1.0f;
    if (peak > 0.001f && peak < 0.25f) {
        gain = std::min(12.0f, 0.55f / peak);
    }

    int target_len = std::max(16000, sample_count);
    std::vector<float> prepared(static_cast<size_t>(target_len), 0.0f);
    for (int i = 0; i < sample_count; ++i) {
        float v = pcm16k[i] * gain;
        if (v > 0.95f) v = 0.95f;
        else if (v < -0.95f) v = -0.95f;
        prepared[static_cast<size_t>(i)] = v;
    }

    const float* audio_ptr = prepared.data();
    int audio_len = target_len;

    whisper_full_params wparams = whisper_full_default_params(
        use_beam_search ? WHISPER_SAMPLING_BEAM_SEARCH : WHISPER_SAMPLING_GREEDY);

    wparams.n_threads = std::max(1, threads);
    wparams.translate = false; // Transcribe in the selected native script (bn, ar, en, ur)
    wparams.language = (language_code && *language_code) ? language_code : "en";
    wparams.detect_language = false;
    wparams.no_context = true;
    wparams.single_segment = false;
    wparams.print_special = false;
    wparams.print_progress = false;
    wparams.print_realtime = false;
    wparams.print_timestamps = false;
    wparams.suppress_blank = true;
    wparams.no_speech_thold = 0.85f;
    wparams.temperature = 0.0f;
    wparams.temperature_inc = 0.0f; // Prevent 6x fallback retry loop that freezes low-power CPUs

    if (use_beam_search) {
        wparams.beam_search.beam_size = 2;
    }

    int rc = whisper_full(ctx_, wparams, audio_ptr, audio_len);
    if (rc != 0) {
        error_out = "Whisper inference failed with status code " + std::to_string(rc) + ".";
        return false;
    }

    const int n_segments = whisper_full_n_segments(ctx_);
    std::string combined;
    for (int i = 0; i < n_segments; ++i) {
        const char* seg_text = whisper_full_get_segment_text(ctx_, i);
        if (seg_text && *seg_text) {
            if (!combined.empty()) combined += ' ';
            combined += trim_whitespace(seg_text);
        }
    }

    out_utf8 = trim_whitespace(combined);
    return true;
}

} // namespace uvt
