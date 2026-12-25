#include "loopback_engine.h"

#include <windows.h>
#include <wrl/client.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <ks.h>
#include <ksmedia.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstring>

using Microsoft::WRL::ComPtr;

namespace aurora {

namespace {

std::wstring GetFriendlyName(IMMDevice* device) {
    if (!device) return L"Default output";
    ComPtr<IPropertyStore> store;
    if (FAILED(device->OpenPropertyStore(STGM_READ, &store)) || !store) return L"Default output";
    PROPVARIANT pv;
    PropVariantInit(&pv);
    std::wstring result = L"Default output";
    if (SUCCEEDED(store->GetValue(PKEY_Device_FriendlyName, &pv)) && pv.vt == VT_LPWSTR && pv.pwszVal) {
        result = pv.pwszVal;
    }
    PropVariantClear(&pv);
    return result;
}

void DescribeFormat(const WAVEFORMATEX* wf, int& sampleRate, int& channels, int& bits, bool& isFloat) {
    sampleRate = static_cast<int>(wf->nSamplesPerSec);
    channels = static_cast<int>(wf->nChannels);
    bits = static_cast<int>(wf->wBitsPerSample);
    isFloat = wf->wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
    if (wf->wFormatTag == WAVE_FORMAT_EXTENSIBLE) {
        const auto* ext = reinterpret_cast<const WAVEFORMATEXTENSIBLE*>(wf);
        isFloat = IsEqualGUID(ext->SubFormat, KSDATAFORMAT_SUBTYPE_IEEE_FLOAT) != 0;
    }
}

/* Convert packed PCM or float samples from the endpoint mix format into interleaved float. */
void ConvertToFloat(const BYTE* src, UINT32 frames, int channels, int bits, bool isFloat, float* dst) {
    const size_t total = static_cast<size_t>(frames) * static_cast<size_t>(channels);
    if (isFloat && bits == 32) {
        std::memcpy(dst, src, total * sizeof(float));
        return;
    }
    if (!isFloat && bits == 16) {
        const auto* p = reinterpret_cast<const int16_t*>(src);
        for (size_t i = 0; i < total; ++i) dst[i] = static_cast<float>(p[i]) / 32768.0f;
        return;
    }
    if (!isFloat && bits == 24) {
        for (size_t i = 0; i < total; ++i) {
            const BYTE* b = src + i * 3;
            int32_t v = static_cast<int32_t>(b[0]) | (static_cast<int32_t>(b[1]) << 8) |
                        (static_cast<int32_t>(static_cast<int8_t>(b[2])) << 16);
            dst[i] = static_cast<float>(v) / 8388608.0f;
        }
        return;
    }
    if (!isFloat && bits == 32) {
        const auto* p = reinterpret_cast<const int32_t*>(src);
        for (size_t i = 0; i < total; ++i) dst[i] = static_cast<float>(static_cast<double>(p[i]) / 2147483648.0);
        return;
    }
    if (isFloat && bits == 64) {
        const auto* p = reinterpret_cast<const double*>(src);
        for (size_t i = 0; i < total; ++i) dst[i] = static_cast<float>(p[i]);
        return;
    }
    std::memset(dst, 0, total * sizeof(float));
}

} // namespace

LoopbackEngine::LoopbackEngine() = default;

LoopbackEngine::~LoopbackEngine() { Stop(); }

long LoopbackEngine::Start() {
    if (running_.load(std::memory_order_acquire)) return S_OK;
    if (thread_.joinable()) {
        stopRequested_.store(true, std::memory_order_release);
        thread_.join();
    }
    stopRequested_.store(false, std::memory_order_release);
    lastError_.store(0, std::memory_order_release);
    running_.store(true, std::memory_order_release);
    thread_ = std::thread(&LoopbackEngine::ThreadMain, this);
    return S_OK;
}

void LoopbackEngine::Stop() {
    stopRequested_.store(true, std::memory_order_release);
    if (thread_.joinable()) thread_.join();
    running_.store(false, std::memory_order_release);
    rtProcessor_ = nullptr;
}

void LoopbackEngine::SetParams(const AuroraDspParams& params) {
    std::shared_ptr<DspProcessor> proc;
    {
        std::lock_guard<std::mutex> lock(pendingParamsMutex_);
        pendingParams_ = params;
        hasPendingParams_ = true;
    }
    {
        std::lock_guard<std::mutex> lock(processorMutex_);
        proc = processor_;
    }
    if (proc) proc->SetParams(params);
}

long LoopbackEngine::SetFftSize(int fftSize) {
    if (fftSize != 1024 && fftSize != 2048 && fftSize != 4096 && fftSize != 8192) return E_INVALIDARG;
    requestedFft_.store(fftSize, std::memory_order_release);
    return S_OK;
}

void LoopbackEngine::PublishInfo(int sampleRate, int channels, int bits, bool isFloat, double latencyMs,
                                 double defaultPeriodMs, double minPeriodMs, const std::wstring& name) {
    std::lock_guard<std::mutex> lock(infoMutex_);
    sampleRate_ = sampleRate;
    channels_ = channels;
    bits_ = bits;
    isFloat_ = isFloat;
    streamLatencyMs_ = latencyMs;
    defaultPeriodMs_ = defaultPeriodMs;
    minPeriodMs_ = minPeriodMs;
    deviceName_ = name;
    deviceNameUtf8_.clear();
    if (!name.empty()) {
        const int len = WideCharToMultiByte(CP_UTF8, 0, name.c_str(), -1, nullptr, 0, nullptr, nullptr);
        if (len > 1) {
            deviceNameUtf8_.resize(static_cast<size_t>(len));
            WideCharToMultiByte(CP_UTF8, 0, name.c_str(), -1, deviceNameUtf8_.data(), len, nullptr, nullptr);
            deviceNameUtf8_.resize(static_cast<size_t>(len - 1));
        }
    }
}

void LoopbackEngine::ThreadMain() {
    const HRESULT hrInit = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    const bool coInit = SUCCEEDED(hrInit); /* RPC_E_CHANGED_MODE means COM is already usable. */
    const long hr = RunCaptureLoop();
    if (hr != S_OK && !stopRequested_.load(std::memory_order_acquire)) {
        SetLastError(hr);
    }
    running_.store(false, std::memory_order_release);
    if (coInit) CoUninitialize();
}

long LoopbackEngine::RunCaptureLoop() {
    ComPtr<IMMDeviceEnumerator> enumerator;
    HRESULT hr = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL,
                                  __uuidof(IMMDeviceEnumerator), reinterpret_cast<void**>(enumerator.GetAddressOf()));
    if (FAILED(hr) || !enumerator) return FAILED(hr) ? hr : E_FAIL;

    ComPtr<IMMDevice> device;
    hr = enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &device);
    if (FAILED(hr) || !device) return FAILED(hr) ? hr : E_FAIL;

    const std::wstring friendlyName = GetFriendlyName(device.Get());

    ComPtr<IAudioClient> client;
    hr = device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr,
                          reinterpret_cast<void**>(client.GetAddressOf()));
    if (FAILED(hr) || !client) return FAILED(hr) ? hr : E_FAIL;

    WAVEFORMATEX* mixFormat = nullptr;
    hr = client->GetMixFormat(&mixFormat);
    if (FAILED(hr) || !mixFormat) return FAILED(hr) ? hr : E_FAIL;

    int sampleRate = 0, channels = 0, bits = 0;
    bool isFloat = false;
    DescribeFormat(mixFormat, sampleRate, channels, bits, isFloat);
    channels = std::max(1, std::min(channels, AURORA_MAX_CHANNELS));

    REFERENCE_TIME defaultPeriod = 0, minPeriod = 0;
    client->GetDevicePeriod(&defaultPeriod, &minPeriod);

    hr = client->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK, 1000000, 0, mixFormat, nullptr);
    if (FAILED(hr)) {
        CoTaskMemFree(mixFormat);
        return hr;
    }

    ComPtr<IAudioCaptureClient> capture;
    hr = client->GetService(__uuidof(IAudioCaptureClient), reinterpret_cast<void**>(capture.GetAddressOf()));
    if (FAILED(hr) || !capture) {
        CoTaskMemFree(mixFormat);
        return FAILED(hr) ? hr : E_FAIL;
    }

    REFERENCE_TIME latency = 0;
    client->GetStreamLatency(&latency);

    {
        /* Hold pendingParamsMutex_ across publication so a concurrent SetParams()
           either lands in pendingParams_ (applied here) or sees processor_ below. */
        std::lock_guard<std::mutex> pendingLock(pendingParamsMutex_);
        auto proc = std::make_shared<DspProcessor>(sampleRate, channels);
        if (hasPendingParams_) proc->SetParams(pendingParams_);
        std::lock_guard<std::mutex> lock(processorMutex_);
        processor_ = proc;
        rtProcessor_ = proc.get();
    }
    const int fft = requestedFft_.load(std::memory_order_acquire);
    analyzer_.Configure(sampleRate, fft, AURORA_ANALYZER_BINS);
    PublishInfo(sampleRate, channels, bits, isFloat, static_cast<double>(latency) / 10000.0,
                static_cast<double>(defaultPeriod) / 10000.0, static_cast<double>(minPeriod) / 10000.0,
                friendlyName);

    hr = client->Start();
    if (FAILED(hr)) {
        CoTaskMemFree(mixFormat);
        return hr;
    }

    const int bytesPerSample = std::max(1, bits / 8);
    const UINT32 blockAlign = static_cast<UINT32>(channels * bytesPerSample);
    constexpr UINT32 kMaxChunkFrames = 4096;
    std::vector<float> scratch(static_cast<size_t>(kMaxChunkFrames) * static_cast<size_t>(channels), 0.0f);
    std::vector<float> zeroBlock(static_cast<size_t>(480) * static_cast<size_t>(channels), 0.0f);

    auto lastPacket = std::chrono::steady_clock::now();
    auto lastIdlePush = lastPacket;
    long loopHr = S_OK;

    while (!stopRequested_.load(std::memory_order_acquire)) {
        const int wantedFft = requestedFft_.load(std::memory_order_acquire);
        if (wantedFft != analyzer_.FftSize()) analyzer_.Configure(sampleRate, wantedFft, AURORA_ANALYZER_BINS);

        UINT32 packetFrames = 0;
        HRESULT packetHr = capture->GetNextPacketSize(&packetFrames);
        if (FAILED(packetHr)) {
            loopHr = packetHr;
            break;
        }

        if (packetFrames == 0) {
            const auto now = std::chrono::steady_clock::now();
            const auto idleMs = std::chrono::duration_cast<std::chrono::milliseconds>(now - lastPacket).count();
            const auto sincePushMs = std::chrono::duration_cast<std::chrono::milliseconds>(now - lastIdlePush).count();
            if (idleMs > 120 && sincePushMs > 60) {
                /* Windows loopback delivers no packets while the endpoint is silent. */
                if (rtProcessor_) {
                    rtProcessor_->Process(zeroBlock.data(), 480);
                    framesProcessed_.fetch_add(480, std::memory_order_relaxed);
                }
                analyzer_.Push(zeroBlock.data(), 480, channels);
                lastIdlePush = now;
            }
            Sleep(4);
            continue;
        }

        BYTE* data = nullptr;
        UINT32 framesToRead = 0;
        DWORD flags = 0;
        packetHr = capture->GetBuffer(&data, &framesToRead, &flags, nullptr, nullptr);
        if (FAILED(packetHr)) {
            loopHr = packetHr;
            break;
        }

        const bool silent = (flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == nullptr;
        UINT32 remaining = framesToRead;
        const BYTE* src = data;
        while (remaining > 0) {
            const UINT32 chunk = std::min(remaining, kMaxChunkFrames);
            float* dst = scratch.data();
            if (silent) {
                std::memset(dst, 0, static_cast<size_t>(chunk) * static_cast<size_t>(channels) * sizeof(float));
            } else {
                ConvertToFloat(src, chunk, channels, bits, isFloat, dst);
            }
            // Analyze the raw loopback capture first; the DSP then processes dst in place.
            // This keeps the analyzer's Peak/RMS/Spectrum as the true pre-DSP input level,
            // while DspMetrics reports the post-DSP output (Peak/RMS/limiter/clip).
            analyzer_.Push(dst, static_cast<int>(chunk), channels);
            if (rtProcessor_) rtProcessor_->Process(dst, static_cast<int>(chunk));
            framesProcessed_.fetch_add(chunk, std::memory_order_relaxed);
            if (!silent) src += static_cast<size_t>(chunk) * blockAlign;
            remaining -= chunk;
        }
        capture->ReleaseBuffer(framesToRead);
        lastPacket = std::chrono::steady_clock::now();
    }

    client->Stop();
    CoTaskMemFree(mixFormat);
    {
        std::lock_guard<std::mutex> lock(processorMutex_);
        processor_.reset();
        rtProcessor_ = nullptr;
    }
    return loopHr;
}

void LoopbackEngine::GetInfo(AuroraEngineInfo* out) const {
    if (!out) return;
    std::memset(out, 0, sizeof(AuroraEngineInfo));
    out->running = running_.load(std::memory_order_acquire) ? 1 : 0;
    out->lastError = static_cast<int32_t>(lastError_.load(std::memory_order_acquire));
    out->fftSize = requestedFft_.load(std::memory_order_acquire);
    out->framesProcessed = framesProcessed_.load(std::memory_order_relaxed);

    std::lock_guard<std::mutex> lock(infoMutex_);
    out->sampleRate = sampleRate_;
    out->channels = channels_;
    out->bitsPerSample = bits_;
    out->isFloat = isFloat_ ? 1 : 0;
    out->streamLatencyMs = streamLatencyMs_;
    out->defaultPeriodMs = defaultPeriodMs_;
    out->minPeriodMs = minPeriodMs_;
    if (!deviceNameUtf8_.empty()) {
        const size_t bytes = std::min(deviceNameUtf8_.size(), sizeof(out->deviceName) - 1);
        std::memcpy(out->deviceName, deviceNameUtf8_.data(), bytes);
        out->deviceName[bytes] = '\0';
    }
}

bool LoopbackEngine::GetAnalysis(AuroraAnalysis* out) const { return analyzer_.GetSnapshot(out); }

AuroraDspMetrics LoopbackEngine::GetMetrics() const {
    std::shared_ptr<DspProcessor> proc;
    {
        std::lock_guard<std::mutex> lock(processorMutex_);
        proc = processor_;
    }
    if (proc) return proc->Metrics();
    return AuroraDspMetrics{};
}

void LoopbackEngine::ResetPeak() { analyzer_.Reset(); }

} // namespace aurora
