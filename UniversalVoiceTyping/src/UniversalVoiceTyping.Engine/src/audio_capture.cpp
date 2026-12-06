#include "audio_capture.h"

#ifdef _WIN32
#include <windows.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <mmsystem.h>
#include <ksmedia.h>
#endif

#include <algorithm>
#include <cmath>
#include <cstring>
#include <exception>

namespace uvt {

#ifdef _WIN32
namespace {

struct RunningGuard {
    std::atomic<bool>& flag;
    explicit RunningGuard(std::atomic<bool>& f) : flag(f) {}
    ~RunningGuard() { flag.store(false); }
};

struct ComScope {
    bool initialized = false;
    ComScope() {
        HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        initialized = SUCCEEDED(hr);
    }
    ~ComScope() {
        if (initialized) {
            CoUninitialize();
        }
    }
};

template <typename T>
struct ComPtr {
    T* ptr = nullptr;
    ~ComPtr() { reset(); }
    void reset(T* p = nullptr) {
        if (ptr) {
            ptr->Release();
        }
        ptr = p;
    }
    T** put() {
        reset();
        return &ptr;
    }
    T* operator->() const { return ptr; }
    explicit operator bool() const { return ptr != nullptr; }
};

inline float sanitize_sample(float v) {
    return std::isfinite(v) ? v : 0.0f;
}

bool extract_mono_float(const uint8_t* data, UINT32 frames, const WAVEFORMATEX* fmt, std::vector<float>& out_mono) {
    out_mono.clear();
    if (!data || frames == 0 || !fmt || fmt->nChannels == 0) return false;

    bool is_float = false;
    bool is_pcm = false;

    if (fmt->wFormatTag == WAVE_FORMAT_IEEE_FLOAT) {
        is_float = true;
    } else if (fmt->wFormatTag == WAVE_FORMAT_PCM) {
        is_pcm = true;
    } else if (fmt->wFormatTag == WAVE_FORMAT_EXTENSIBLE && fmt->cbSize >= 22) {
        const auto* ext = reinterpret_cast<const WAVEFORMATEXTENSIBLE*>(fmt);
        if (IsEqualGUID(ext->SubFormat, KSDATAFORMAT_SUBTYPE_IEEE_FLOAT)) {
            is_float = true;
        } else if (IsEqualGUID(ext->SubFormat, KSDATAFORMAT_SUBTYPE_PCM)) {
            is_pcm = true;
        }
    }

    if (!is_float && !is_pcm) return false;

    const uint16_t ch = fmt->nChannels;
    const uint16_t bps = fmt->wBitsPerSample;
    out_mono.resize(frames, 0.0f);

    if (is_float && bps == 32) {
        const float* f = reinterpret_cast<const float*>(data);
        for (UINT32 i = 0; i < frames; ++i) {
            float sum = 0.0f;
            for (uint16_t c = 0; c < ch; ++c) {
                sum += sanitize_sample(f[i * ch + c]);
            }
            out_mono[i] = sum / static_cast<float>(ch);
        }
        return true;
    }

    if (is_pcm && bps == 16) {
        const int16_t* s = reinterpret_cast<const int16_t*>(data);
        for (UINT32 i = 0; i < frames; ++i) {
            float sum = 0.0f;
            for (uint16_t c = 0; c < ch; ++c) {
                sum += static_cast<float>(s[i * ch + c]) / 32768.0f;
            }
            out_mono[i] = sum / static_cast<float>(ch);
        }
        return true;
    }

    if (is_pcm && bps == 24) {
        for (UINT32 i = 0; i < frames; ++i) {
            float sum = 0.0f;
            for (uint16_t c = 0; c < ch; ++c) {
                const uint8_t* p = data + (i * ch + c) * 3;
                int32_t v = (static_cast<int32_t>(p[0])) |
                            (static_cast<int32_t>(p[1]) << 8) |
                            (static_cast<int32_t>(static_cast<int8_t>(p[2])) << 16);
                sum += static_cast<float>(v) / 8388608.0f;
            }
            out_mono[i] = sum / static_cast<float>(ch);
        }
        return true;
    }

    if (is_pcm && bps == 32) {
        const int32_t* s = reinterpret_cast<const int32_t*>(data);
        for (UINT32 i = 0; i < frames; ++i) {
            float sum = 0.0f;
            for (uint16_t c = 0; c < ch; ++c) {
                sum += static_cast<float>(static_cast<double>(s[i * ch + c]) / 2147483648.0);
            }
            out_mono[i] = sum / static_cast<float>(ch);
        }
        return true;
    }

    if (is_pcm && bps == 8) {
        for (UINT32 i = 0; i < frames; ++i) {
            float sum = 0.0f;
            for (uint16_t c = 0; c < ch; ++c) {
                sum += (static_cast<float>(data[i * ch + c]) - 128.0f) / 128.0f;
            }
            out_mono[i] = sum / static_cast<float>(ch);
        }
        return true;
    }

    return false;
}

bool is_supported_mix_format(const WAVEFORMATEX* fmt) {
    if (!fmt || fmt->nChannels == 0 || fmt->nSamplesPerSec == 0) return false;
    bool is_float = false;
    bool is_pcm = false;
    if (fmt->wFormatTag == WAVE_FORMAT_IEEE_FLOAT) {
        is_float = true;
    } else if (fmt->wFormatTag == WAVE_FORMAT_PCM) {
        is_pcm = true;
    } else if (fmt->wFormatTag == WAVE_FORMAT_EXTENSIBLE && fmt->cbSize >= 22) {
        const auto* ext = reinterpret_cast<const WAVEFORMATEXTENSIBLE*>(fmt);
        if (IsEqualGUID(ext->SubFormat, KSDATAFORMAT_SUBTYPE_IEEE_FLOAT)) {
            is_float = true;
        } else if (IsEqualGUID(ext->SubFormat, KSDATAFORMAT_SUBTYPE_PCM)) {
            is_pcm = true;
        }
    }
    if (is_float) return fmt->wBitsPerSample == 32;
    if (is_pcm) return fmt->wBitsPerSample == 8 || fmt->wBitsPerSample == 16 || fmt->wBitsPerSample == 24 || fmt->wBitsPerSample == 32;
    return false;
}

} // namespace
#endif

AudioCapture::AudioCapture(int32_t max_record_seconds)
    : max_record_seconds_(std::max<int32_t>(10, max_record_seconds)) {}

AudioCapture::~AudioCapture() {
    cancel();
}

int32_t AudioCapture::enumerate_devices(std::vector<UvtAudioDevice>& devices) {
    devices.clear();
#ifdef _WIN32
    ComScope com;
    ComPtr<IMMDeviceEnumerator> enumerator;
    HRESULT hr = CoCreateInstance(
        __uuidof(MMDeviceEnumerator),
        nullptr,
        CLSCTX_ALL,
        __uuidof(IMMDeviceEnumerator),
        reinterpret_cast<void**>(enumerator.put()));

    if (SUCCEEDED(hr) && enumerator) {
        std::wstring default_id;
        ComPtr<IMMDevice> def_dev;
        if (SUCCEEDED(enumerator->GetDefaultAudioEndpoint(eCapture, eConsole, def_dev.put())) && def_dev) {
            LPWSTR id_str = nullptr;
            if (SUCCEEDED(def_dev->GetId(&id_str)) && id_str) {
                default_id = id_str;
                CoTaskMemFree(id_str);
            }
        }

        ComPtr<IMMDeviceCollection> collection;
        if (SUCCEEDED(enumerator->EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, collection.put())) && collection) {
            UINT count = 0;
            collection->GetCount(&count);
            for (UINT i = 0; i < count; ++i) {
                ComPtr<IMMDevice> dev;
                if (FAILED(collection->Item(i, dev.put())) || !dev) continue;

                LPWSTR id_str = nullptr;
                if (FAILED(dev->GetId(&id_str)) || !id_str) continue;
                std::wstring id_w(id_str);
                CoTaskMemFree(id_str);

                std::wstring friendly = L"Microphone";
                ComPtr<IPropertyStore> props;
                if (SUCCEEDED(dev->OpenPropertyStore(STGM_READ, props.put())) && props) {
                    PROPVARIANT var_name;
                    PropVariantInit(&var_name);
                    if (SUCCEEDED(props->GetValue(PKEY_Device_FriendlyName, &var_name))) {
                        if (var_name.vt == VT_LPWSTR && var_name.pwszVal) {
                            friendly = var_name.pwszVal;
                        }
                    }
                    PropVariantClear(&var_name);
                }

                UvtAudioDevice item{};
                wcsncpy_s(item.id, id_w.c_str(), _TRUNCATE);
                wcsncpy_s(item.name, friendly.c_str(), _TRUNCATE);
                item.is_default = (id_w == default_id) ? 1 : 0;
                item.backend_type = 0;
                devices.push_back(item);
            }
        }
    }

    // Fallback to WinMM enumeration if WASAPI yielded zero endpoints
    if (devices.empty()) {
        UINT num_devs = waveInGetNumDevs();
        for (UINT i = 0; i < num_devs; ++i) {
            WAVEINCAPSW caps{};
            if (waveInGetDevCapsW(i, &caps, sizeof(caps)) == MMSYSERR_NOERROR) {
                UvtAudioDevice item{};
                std::wstring id_w = L"winmm:" + std::to_wstring(i);
                wcsncpy_s(item.id, id_w.c_str(), _TRUNCATE);
                wcsncpy_s(item.name, caps.szPname, _TRUNCATE);
                item.is_default = (i == 0) ? 1 : 0;
                item.backend_type = 1;
                devices.push_back(item);
            }
        }
    }
#endif
    return devices.empty() ? UVT_ERR_NO_MICROPHONE : UVT_OK;
}

int32_t AudioCapture::start(
    const wchar_t* device_id_or_null,
    int32_t preferred_backend,
    bool record_samples,
    UvtLevelCallback level_cb,
    UvtErrorCallback error_cb,
    void* user_data,
    std::string& error_out) {

    if (running_.load()) {
        error_out = "Audio capture is already active.";
        return UVT_ERR_BUSY;
    }

    // Reap any previously finished worker thread before reassigning worker_
    if (worker_.joinable()) {
        if (std::this_thread::get_id() == worker_.get_id()) {
            error_out = "Audio capture cannot be restarted from inside the capture callback thread.";
            return UVT_ERR_BUSY;
        }
        worker_.join();
    }

    std::vector<UvtAudioDevice> devs;
    if (enumerate_devices(devs) != UVT_OK || devs.empty()) {
        error_out = "No active microphone device was found. Please connect a microphone and check Windows Privacy settings.";
        return UVT_ERR_NO_MICROPHONE;
    }

    {
        std::lock_guard<std::mutex> lock(buffer_mutex_);
        pcm16k_buffer_.clear();
        pcm16k_buffer_.reserve(16000 * 15);
        resample_pos_ = 0.0;
        prev_sample_ = 0.0f;
    }

    level_cb_ = level_cb;
    error_cb_ = error_cb;
    user_data_ = user_data;
    last_level_emit_ = std::chrono::steady_clock::time_point{};
    pending_peak_rms_ = 0.0f;
    stop_requested_.store(false);

    std::wstring dev_id = device_id_or_null ? device_id_or_null : L"";
    bool use_winmm = (preferred_backend == 2) || (dev_id.rfind(L"winmm:", 0) == 0);

    running_.store(true);
    try {
        if (use_winmm) {
            worker_ = std::thread(&AudioCapture::winmm_loop, this, dev_id, record_samples);
        } else {
            worker_ = std::thread(&AudioCapture::wasapi_loop, this, dev_id, record_samples);
        }
    } catch (const std::exception& ex) {
        running_.store(false);
        error_out = std::string("Failed to start audio capture thread: ") + ex.what();
        return UVT_ERR_INTERNAL;
    }

    return UVT_OK;
}

void AudioCapture::stop(std::vector<float>* out_pcm16k) {
    stop_requested_.store(true);
    if (worker_.joinable()) {
        if (std::this_thread::get_id() != worker_.get_id()) {
            worker_.join();
        }
    }
    running_.store(false);

    if (out_pcm16k) {
        std::lock_guard<std::mutex> lock(buffer_mutex_);
        *out_pcm16k = std::move(pcm16k_buffer_);
        pcm16k_buffer_.clear();
    }
}

void AudioCapture::cancel() {
    stop(nullptr);
    std::lock_guard<std::mutex> lock(buffer_mutex_);
    pcm16k_buffer_.clear();
}

void AudioCapture::take_recorded_chunk(std::vector<float>& out_pcm16k) {
    out_pcm16k.clear();
    std::lock_guard<std::mutex> lock(buffer_mutex_);
    if (!pcm16k_buffer_.empty()) {
        out_pcm16k = std::move(pcm16k_buffer_);
        pcm16k_buffer_.clear();
        pcm16k_buffer_.reserve(16000 * 10);
    }
}

float AudioCapture::compute_rms(const float* samples, size_t count) {
    if (!samples || count == 0) return 0.0f;
    double sum_sq = 0.0;
    size_t valid_count = 0;
    for (size_t i = 0; i < count; ++i) {
        double v = static_cast<double>(samples[i]);
        if (!std::isfinite(v)) continue;
        sum_sq += v * v;
        ++valid_count;
    }
    if (valid_count == 0) return 0.0f;
    float rms = static_cast<float>(std::sqrt(sum_sq / static_cast<double>(valid_count)));
    if (!std::isfinite(rms)) return 0.0f;
    return std::min(1.0f, std::max(0.0f, rms * 3.5f));
}

void AudioCapture::push_pcm16k(const float* mono_samples, size_t count, uint32_t src_rate, bool record_samples) {
    if (!mono_samples || count == 0 || src_rate == 0) return;

    float rms = compute_rms(mono_samples, count);
    if (rms > pending_peak_rms_) {
        pending_peak_rms_ = rms;
    }
    if (level_cb_ && !stop_requested_.load()) {
        auto now = std::chrono::steady_clock::now();
        if (last_level_emit_ == std::chrono::steady_clock::time_point{} ||
            std::chrono::duration_cast<std::chrono::milliseconds>(now - last_level_emit_).count() >= 50) {
            float emit_rms = pending_peak_rms_;
            pending_peak_rms_ = 0.0f;
            last_level_emit_ = now;
            level_cb_(emit_rms, user_data_);
        }
    }

    if (!record_samples) {
        return;
    }

    std::lock_guard<std::mutex> lock(buffer_mutex_);
    const size_t max_samples = static_cast<size_t>(max_record_seconds_) * 16000ULL;
    if (pcm16k_buffer_.size() >= max_samples) {
        return;
    }

    if (src_rate == 16000) {
        size_t take = std::min(count, max_samples - pcm16k_buffer_.size());
        pcm16k_buffer_.insert(pcm16k_buffer_.end(), mono_samples, mono_samples + take);
        prev_sample_ = mono_samples[count - 1];
        return;
    }

    const double step = static_cast<double>(src_rate) / 16000.0;
    while (resample_pos_ < static_cast<double>(count)) {
        if (pcm16k_buffer_.size() >= max_samples) break;

        if (resample_pos_ < 0.0) {
            resample_pos_ = 0.0;
        }
        size_t idx0 = static_cast<size_t>(std::floor(resample_pos_));
        if (idx0 >= count) break;
        double frac = resample_pos_ - static_cast<double>(idx0);
        float s0 = mono_samples[idx0];
        float s1 = (idx0 + 1 < count) ? mono_samples[idx0 + 1] : mono_samples[count - 1];
        float out = static_cast<float>(s0 + (s1 - s0) * frac);
        pcm16k_buffer_.push_back(out);
        resample_pos_ += step;
    }
    resample_pos_ -= static_cast<double>(count);
    if (resample_pos_ < 0.0) resample_pos_ = 0.0;
    prev_sample_ = mono_samples[count - 1];
}

void AudioCapture::wasapi_loop(std::wstring device_id, bool record_samples) {
#ifdef _WIN32
    RunningGuard guard(running_);
    try {
        ComScope com;
        ComPtr<IMMDeviceEnumerator> enumerator;
        HRESULT hr = CoCreateInstance(
            __uuidof(MMDeviceEnumerator),
            nullptr,
            CLSCTX_ALL,
            __uuidof(IMMDeviceEnumerator),
            reinterpret_cast<void**>(enumerator.put()));

        if (FAILED(hr) || !enumerator) {
            winmm_loop(L"", record_samples);
            return;
        }

        ComPtr<IMMDevice> device;
        if (!device_id.empty()) {
            hr = enumerator->GetDevice(device_id.c_str(), device.put());
        }
        if (FAILED(hr) || !device) {
            hr = enumerator->GetDefaultAudioEndpoint(eCapture, eConsole, device.put());
        }
        if (FAILED(hr) || !device) {
            running_.store(false);
            if (error_cb_ && !stop_requested_.load()) {
                error_cb_(UVT_ERR_MIC_UNAVAILABLE, "Unable to open selected microphone device.", user_data_);
            }
            return;
        }

        ComPtr<IAudioClient> audio_client;
        hr = device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(audio_client.put()));
        if (FAILED(hr) || !audio_client) {
            winmm_loop(L"", record_samples);
            return;
        }

        WAVEFORMATEX* mix_fmt = nullptr;
        hr = audio_client->GetMixFormat(&mix_fmt);
        if (FAILED(hr) || !mix_fmt) {
            winmm_loop(L"", record_samples);
            return;
        }
        if (!is_supported_mix_format(mix_fmt)) {
            CoTaskMemFree(mix_fmt);
            winmm_loop(L"", record_samples);
            return;
        }

        const REFERENCE_TIME buffer_duration = 1000000; // 100 ms
        hr = audio_client->Initialize(
            AUDCLNT_SHAREMODE_SHARED,
            0,
            buffer_duration,
            0,
            mix_fmt,
            nullptr);

        if (FAILED(hr) && hr != E_ACCESSDENIED) {
            // Retry with default engine buffer duration (0) for drivers rejecting 100ms
            hr = audio_client->Initialize(
                AUDCLNT_SHAREMODE_SHARED,
                0,
                0,
                0,
                mix_fmt,
                nullptr);
        }

        if (FAILED(hr)) {
            CoTaskMemFree(mix_fmt);
            if (hr == E_ACCESSDENIED) {
                running_.store(false);
                if (error_cb_ && !stop_requested_.load()) {
                    error_cb_(UVT_ERR_MIC_UNAVAILABLE, "Microphone access was denied by Windows Privacy settings or another exclusive app.", user_data_);
                }
                return;
            }
            winmm_loop(L"", record_samples);
            return;
        }

        ComPtr<IAudioCaptureClient> capture_client;
        hr = audio_client->GetService(__uuidof(IAudioCaptureClient), reinterpret_cast<void**>(capture_client.put()));
        if (FAILED(hr) || !capture_client) {
            CoTaskMemFree(mix_fmt);
            winmm_loop(L"", record_samples);
            return;
        }

        hr = audio_client->Start();
        if (FAILED(hr)) {
            CoTaskMemFree(mix_fmt);
            running_.store(false);
            if (error_cb_ && !stop_requested_.load()) {
                error_cb_(UVT_ERR_MIC_UNAVAILABLE, "Failed to start microphone capture stream.", user_data_);
            }
            return;
        }

        std::vector<float> mono;
        const uint32_t sample_rate = mix_fmt->nSamplesPerSec;

        while (!stop_requested_.load()) {
            Sleep(15);
            UINT32 packet_len = 0;
            hr = capture_client->GetNextPacketSize(&packet_len);
            if (hr == AUDCLNT_E_DEVICE_INVALIDATED) {
                running_.store(false);
                if (error_cb_ && !stop_requested_.load()) {
                    error_cb_(UVT_ERR_MIC_UNPLUGGED, "Microphone was disconnected or invalidated during capture.", user_data_);
                }
                break;
            }
            if (FAILED(hr)) {
                running_.store(false);
                if (error_cb_ && !stop_requested_.load()) {
                    error_cb_(UVT_ERR_MIC_UNAVAILABLE, "Audio capture stream stopped unexpectedly.", user_data_);
                }
                break;
            }

            while (SUCCEEDED(hr) && packet_len > 0 && !stop_requested_.load()) {
                BYTE* data = nullptr;
                UINT32 num_frames = 0;
                DWORD flags = 0;
                hr = capture_client->GetBuffer(&data, &num_frames, &flags, nullptr, nullptr);
                if (hr == AUDCLNT_E_DEVICE_INVALIDATED) {
                    running_.store(false);
                    if (error_cb_ && !stop_requested_.load()) {
                        error_cb_(UVT_ERR_MIC_UNPLUGGED, "Microphone was unplugged during recording.", user_data_);
                    }
                    stop_requested_.store(true);
                    break;
                }
                if (hr == AUDCLNT_S_BUFFER_EMPTY || FAILED(hr)) {
                    break;
                }

                if (num_frames > 0) {
                    if (flags & AUDCLNT_BUFFERFLAGS_SILENT) {
                        mono.assign(num_frames, 0.0f);
                        push_pcm16k(mono.data(), mono.size(), sample_rate, record_samples);
                    } else if (extract_mono_float(data, num_frames, mix_fmt, mono)) {
                        push_pcm16k(mono.data(), mono.size(), sample_rate, record_samples);
                    }
                }

                capture_client->ReleaseBuffer(num_frames);
                hr = capture_client->GetNextPacketSize(&packet_len);
            }
        }

        audio_client->Stop();
        CoTaskMemFree(mix_fmt);
    } catch (const std::exception& ex) {
        running_.store(false);
        if (error_cb_ && !stop_requested_.load()) {
            error_cb_(UVT_ERR_INTERNAL, ex.what(), user_data_);
        }
    } catch (...) {
        running_.store(false);
        if (error_cb_ && !stop_requested_.load()) {
            error_cb_(UVT_ERR_INTERNAL, "Unexpected native error during audio capture.", user_data_);
        }
    }
#else
    (void)device_id;
    (void)record_samples;
    running_.store(false);
#endif
}

void AudioCapture::winmm_loop(std::wstring device_id, bool record_samples) {
#ifdef _WIN32
    RunningGuard guard(running_);
    try {
        UINT dev_idx = WAVE_MAPPER;
        if (device_id.rfind(L"winmm:", 0) == 0) {
            dev_idx = static_cast<UINT>(_wtoi(device_id.c_str() + 6));
        }

        HANDLE event_handle = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        HWAVEIN hwi = nullptr;
        uint32_t sample_rate = 16000;
        const uint32_t candidate_rates[] = { 16000, 48000, 44100 };

        for (uint32_t rate : candidate_rates) {
            WAVEFORMATEX fmt{};
            fmt.wFormatTag = WAVE_FORMAT_PCM;
            fmt.nChannels = 1;
            fmt.nSamplesPerSec = rate;
            fmt.wBitsPerSample = 16;
            fmt.nBlockAlign = 2;
            fmt.nAvgBytesPerSec = rate * 2;

            MMRESULT res = waveInOpen(
                &hwi,
                dev_idx,
                &fmt,
                reinterpret_cast<DWORD_PTR>(event_handle),
                0,
                CALLBACK_EVENT);
            if (res == MMSYSERR_NOERROR && hwi) {
                sample_rate = rate;
                break;
            }
            hwi = nullptr;
        }

        if (!hwi) {
            if (event_handle) CloseHandle(event_handle);
            running_.store(false);
            if (error_cb_ && !stop_requested_.load()) {
                error_cb_(UVT_ERR_MIC_UNAVAILABLE, "Unable to open microphone via WASAPI or WinMM fallback.", user_data_);
            }
            return;
        }

        constexpr int kNumBufs = 4;
        const int samples_per_buf = static_cast<int>(sample_rate / 20); // ~50 ms
        std::vector<std::vector<int16_t>> raw_bufs(kNumBufs, std::vector<int16_t>(samples_per_buf));
        WAVEHDR headers[kNumBufs]{};

        for (int i = 0; i < kNumBufs; ++i) {
            headers[i].lpData = reinterpret_cast<LPSTR>(raw_bufs[i].data());
            headers[i].dwBufferLength = static_cast<DWORD>(samples_per_buf * sizeof(int16_t));
            waveInPrepareHeader(hwi, &headers[i], sizeof(WAVEHDR));
            waveInAddBuffer(hwi, &headers[i], sizeof(WAVEHDR));
        }

        waveInStart(hwi);
        std::vector<float> floats(samples_per_buf);

        while (!stop_requested_.load()) {
            WaitForSingleObject(event_handle, 50);
            for (int i = 0; i < kNumBufs; ++i) {
                if (headers[i].dwFlags & WHDR_DONE) {
                    size_t count = headers[i].dwBytesRecorded / sizeof(int16_t);
                    if (count > 0) {
                        floats.resize(count);
                        for (size_t s = 0; s < count; ++s) {
                            floats[s] = static_cast<float>(raw_bufs[i][s]) / 32768.0f;
                        }
                        push_pcm16k(floats.data(), count, sample_rate, record_samples);
                    }
                    if (!stop_requested_.load()) {
                        headers[i].dwBytesRecorded = 0;
                        waveInAddBuffer(hwi, &headers[i], sizeof(WAVEHDR));
                    }
                }
            }
        }

        waveInStop(hwi);
        waveInReset(hwi);
        for (int i = 0; i < kNumBufs; ++i) {
            waveInUnprepareHeader(hwi, &headers[i], sizeof(WAVEHDR));
        }
        waveInClose(hwi);
        if (event_handle) CloseHandle(event_handle);
    } catch (const std::exception& ex) {
        running_.store(false);
        if (error_cb_ && !stop_requested_.load()) {
            error_cb_(UVT_ERR_INTERNAL, ex.what(), user_data_);
        }
    } catch (...) {
        running_.store(false);
        if (error_cb_ && !stop_requested_.load()) {
            error_cb_(UVT_ERR_INTERNAL, "Unexpected native error during WinMM audio capture.", user_data_);
        }
    }
#else
    (void)device_id;
    (void)record_samples;
    running_.store(false);
#endif
}

} // namespace uvt
