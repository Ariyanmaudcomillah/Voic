#include "whisper_session.h"
#include "whisper.h"

#ifdef _WIN32
#include <windows.h>
#endif

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <type_traits>
#include <utility>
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

// Decode strict valid UTF-8 codepoints, dropping any truncated/malformed trailing byte sequences
std::vector<uint32_t> decode_valid_utf8(const std::string& s, std::string& clean_utf8_out) {
    clean_utf8_out.clear();
    std::vector<uint32_t> cps;
    size_t i = 0;
    const size_t n = s.size();
    while (i < n) {
        uint8_t b0 = static_cast<uint8_t>(s[i]);
        uint32_t cp = 0;
        size_t len = 0;
        if (b0 < 0x80) {
            cp = b0;
            len = 1;
        } else if ((b0 & 0xE0) == 0xC0 && i + 1 < n) {
            uint8_t b1 = static_cast<uint8_t>(s[i + 1]);
            if ((b1 & 0xC0) == 0x80) {
                cp = ((b0 & 0x1F) << 6) | (b1 & 0x3F);
                len = (cp >= 0x80) ? 2 : 0;
            }
        } else if ((b0 & 0xF0) == 0xE0 && i + 2 < n) {
            uint8_t b1 = static_cast<uint8_t>(s[i + 1]);
            uint8_t b2 = static_cast<uint8_t>(s[i + 2]);
            if ((b1 & 0xC0) == 0x80 && (b2 & 0xC0) == 0x80) {
                cp = ((b0 & 0x0F) << 12) | ((b1 & 0x3F) << 6) | (b2 & 0x3F);
                len = (cp >= 0x800 && !(cp >= 0xD800 && cp <= 0xDFFF)) ? 3 : 0;
            }
        } else if ((b0 & 0xF8) == 0xF0 && i + 3 < n) {
            uint8_t b1 = static_cast<uint8_t>(s[i + 1]);
            uint8_t b2 = static_cast<uint8_t>(s[i + 2]);
            uint8_t b3 = static_cast<uint8_t>(s[i + 3]);
            if ((b1 & 0xC0) == 0x80 && (b2 & 0xC0) == 0x80 && (b3 & 0xC0) == 0x80) {
                cp = ((b0 & 0x07) << 18) | ((b1 & 0x3F) << 12) | ((b2 & 0x3F) << 6) | (b3 & 0x3F);
                len = (cp >= 0x10000 && cp <= 0x10FFFF) ? 4 : 0;
            }
        }

        if (len == 0) {
            ++i; // Skip malformed byte instead of emitting U+FFFD
            continue;
        }
        if (cp != 0xFFFD) {
            cps.push_back(cp);
            clean_utf8_out.append(s, i, len);
        }
        i += len;
    }
    return cps;
}

bool is_bengali_combining_only_mark(uint32_t cp) {
    return (cp >= 0x0981 && cp <= 0x0983) || // ঁ, ং, ঃ
           (cp >= 0x09BC && cp <= 0x09CD) || // Nukta, vowel signs, Hasanta
           cp == 0x09D7;
}

bool is_meaningful_letter_or_digit(uint32_t cp) {
    if ((cp >= '0' && cp <= '9') ||
        (cp >= 'A' && cp <= 'Z') ||
        (cp >= 'a' && cp <= 'z')) {
        return true;
    }
    if (cp >= 0x0980 && cp <= 0x09FF) {
        return !is_bengali_combining_only_mark(cp) && cp != 0x0964 && cp != 0x0965;
    }
    if ((cp >= 0x0620 && cp <= 0x064A) ||
        (cp >= 0x0660 && cp <= 0x06D5) ||
        (cp >= 0x0750 && cp <= 0x077F) ||
        (cp >= 0xFB50 && cp <= 0xFDFF) ||
        (cp >= 0xFE70 && cp <= 0xFEFF)) {
        return true;
    }
    return cp >= 0x00C0 && cp <= 0x02AF;
}

std::string to_lower_ascii(const std::string& s) {
    std::string out = s;
    for (char& ch : out) {
        if (ch >= 'A' && ch <= 'Z') {
            ch = static_cast<char>(ch - 'A' + 'a');
        }
    }
    return out;
}

bool is_common_silence_hallucination(const std::string& utf8_text) {
    std::string lower = to_lower_ascii(trim_whitespace(utf8_text));
    while (!lower.empty() && (lower.back() == '.' || lower.back() == '!' || lower.back() == '?' || lower.back() == ',')) {
        lower.pop_back();
    }
    lower = trim_whitespace(lower);
    return lower == "thank you" ||
           lower == "thanks for watching" ||
           lower == "thank you for watching" ||
           lower == "thanks" ||
           lower == "you" ||
           lower == "bye" ||
           lower == "goodbye" ||
           lower == "mbc" ||
           lower == "amara.org" ||
           lower == "subtitles by";
}

bool is_hallucinated_repetition(const std::vector<uint32_t>& cps, const std::string& valid_utf8) {
    if (cps.empty()) return true;
    if (is_common_silence_hallucination(valid_utf8)) return true;

    std::vector<uint32_t> non_space;
    non_space.reserve(cps.size());
    size_t mark_count = 0;
    size_t meaningful_count = 0;
    for (uint32_t cp : cps) {
        if (cp == ' ' || cp == '\t' || cp == '\r' || cp == '\n') continue;
        non_space.push_back(cp);
        if (is_bengali_combining_only_mark(cp)) {
            ++mark_count;
        }
        if (is_meaningful_letter_or_digit(cp)) {
            ++meaningful_count;
        }
    }

    if (non_space.empty()) return true;
    // Reject pure symbol/punctuation output (e.g. "---", "...", "???") with zero real letters/digits
    if (meaningful_count == 0) return true;
    // Reject output made solely of Bengali diacritics/Chandrabindu (e.g. "ঁঁঁ...")
    if (mark_count == non_space.size()) return true;

    // Reject 4+ consecutive identical non-digit characters (classic Whisper byte-token loop)
    size_t run = 1;
    for (size_t i = 1; i < non_space.size(); ++i) {
        if (non_space[i] == non_space[i - 1]) {
            ++run;
            bool is_digit = (non_space[i] >= '0' && non_space[i] <= '9') ||
                            (non_space[i] >= 0x09E6 && non_space[i] <= 0x09EF);
            if (!is_digit && run >= 4) {
                return true;
            }
        } else {
            run = 1;
        }
    }

    // Reject long gibberish with <= 2 distinct characters
    if (non_space.size() >= 6) {
        std::vector<uint32_t> uniq = non_space;
        std::sort(uniq.begin(), uniq.end());
        uniq.erase(std::unique(uniq.begin(), uniq.end()), uniq.end());
        if (uniq.size() <= 2) {
            return true;
        }
    }

    return false;
}

template <typename T, typename = void>
struct has_suppress_non_speech_tokens : std::false_type {};

template <typename T>
struct has_suppress_non_speech_tokens<T, std::void_t<decltype(std::declval<T&>().suppress_non_speech_tokens)>> : std::true_type {};

template <typename T, typename = void>
struct has_suppress_nst : std::false_type {};

template <typename T>
struct has_suppress_nst<T, std::void_t<decltype(std::declval<T&>().suppress_nst)>> : std::true_type {};

template <typename Params>
void configure_non_speech_suppression(Params& p, bool enabled) {
    if constexpr (has_suppress_non_speech_tokens<Params>::value) {
        p.suppress_non_speech_tokens = enabled;
    } else if constexpr (has_suppress_nst<Params>::value) {
        p.suppress_nst = enabled;
    }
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

    // 1. 20ms frame-based VAD silence trimming: reject room fan hum & single clicks before running Whisper
    constexpr int kFrameSize = 320; // 20ms at 16kHz
    int first_active_sample = -1;
    int last_active_sample = -1;
    int active_frames = 0;

    for (int start = 0; start < sample_count; start += kFrameSize) {
        int end = std::min(sample_count, start + kFrameSize);
        int count = end - start;
        double frame_sq = 0.0;
        float frame_peak = 0.0f;
        for (int i = start; i < end; ++i) {
            float s = pcm16k[i];
            float a = s < 0.0f ? -s : s;
            if (a > frame_peak) frame_peak = a;
            frame_sq += static_cast<double>(s) * static_cast<double>(s);
        }
        double frame_rms = std::sqrt(frame_sq / static_cast<double>(count));
        if (frame_rms >= 0.010 || (frame_peak >= 0.025f && frame_rms >= 0.0055)) {
            if (first_active_sample < 0) first_active_sample = start;
            last_active_sample = end;
            ++active_frames;
        }
    }

    if (active_frames < 3 || first_active_sample < 0 || last_active_sample <= first_active_sample) {
        return true; // Pure silence/ambient noise
    }

    int trim_start = std::max(0, first_active_sample - 2400);
    int trim_end = std::min(sample_count, last_active_sample + 2400);
    int trimmed_len = trim_end - trim_start;
    if (trimmed_len < 2400) { // < 150ms of active window
        return true;
    }

    double sum_sq = 0.0;
    float peak = 0.0f;
    for (int i = trim_start; i < trim_end; ++i) {
        float s = pcm16k[i];
        float a = s < 0.0f ? -s : s;
        if (a > peak) peak = a;
        sum_sq += static_cast<double>(s) * static_cast<double>(s);
    }
    double rms = std::sqrt(sum_sq / static_cast<double>(trimmed_len));
    if (peak < 0.022f || rms < 0.0055) {
        return true; // Sub-speech background hum
    }

    // 2. Gentle gain normalization ONLY for real speech (capped at 3.0x so background static isn't amplified)
    float gain = 1.0f;
    if (peak > 0.02f && peak < 0.35f) {
        gain = std::min(3.0f, 0.45f / peak);
    }

    int target_len = std::max(16000, trimmed_len);
    std::vector<float> prepared(static_cast<size_t>(target_len), 0.0f);
    for (int i = 0; i < trimmed_len; ++i) {
        float v = pcm16k[trim_start + i] * gain;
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
    wparams.no_timestamps = true;
    wparams.single_segment = false; // Allow natural EOT termination without forcing warped segments
    wparams.max_tokens = 96; // Cap runaway token loops while allowing full spoken sentences
    wparams.audio_ctx = 0; // Keep full native 1500 encoder context; truncating to 512 breaks Bengali/non-English decoding
    wparams.print_special = false;
    wparams.print_progress = false;
    wparams.print_realtime = false;
    wparams.print_timestamps = false;
    wparams.suppress_blank = true;
    configure_non_speech_suppression(wparams, false);
    wparams.no_speech_thold = 0.65f;
    wparams.entropy_thold = 2.40f;
    wparams.logprob_thold = -1.00f;
    wparams.temperature = 0.0f;
    wparams.temperature_inc = 0.0f; // Single deterministic pass keeps CPU responsive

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
        if (whisper_full_get_segment_no_speech_prob(ctx_, i) > 0.65f) {
            continue;
        }
        const char* seg_text = whisper_full_get_segment_text(ctx_, i);
        if (seg_text && *seg_text) {
            std::string trimmed = trim_whitespace(seg_text);
            std::string valid_utf8;
            auto cps = decode_valid_utf8(trimmed, valid_utf8);
            if (!valid_utf8.empty() && !is_hallucinated_repetition(cps, valid_utf8)) {
                if (!combined.empty()) combined += ' ';
                combined += valid_utf8;
            }
        }
    }

    out_utf8 = trim_whitespace(combined);
    return true;
}

} // namespace uvt
