#include "../common/aurora_api.h"
#include "../common/aurora_shared.h"

#include "../AuroraAudio.Analyzer/spectrum_analyzer.h"
#include "../AuroraAudio.AudioEngine/loopback_engine.h"
#include "../AuroraAudio.DeviceDetection/device_manager.h"
#include "../AuroraAudio.DSP/biquad.h"
#include "../AuroraAudio.DSP/dsp_processor.h"

#include <windows.h>

#include <algorithm>
#include <cmath>
#include <cstring>
#include <limits>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

using aurora::DspProcessor;
using aurora::LoopbackEngine;
using aurora::DeviceManager;

namespace {

std::mutex g_sharedMutex;
HANDLE g_sharedHandle = nullptr;
aurora::SharedParamsBlock* g_sharedView = nullptr;

constexpr uint32_t kVersionMajor = 1;
constexpr uint32_t kVersionMinor = 0;
constexpr uint32_t kVersionPatch = 0;

} // namespace

extern "C" {

AURORA_API uint32_t AURORA_CALL aurora_abi_version(void) { return AURORA_ABI_VERSION; }

AURORA_API const char* AURORA_CALL aurora_version_string(void) { return "1.0.0"; }

AURORA_API void AURORA_CALL aurora_dsp_default_params(AuroraDspParams* out) {
    DspProcessor::DefaultParams(out);
}

AURORA_API void* AURORA_CALL aurora_dsp_create(int32_t sampleRate, int32_t channels) {
    if (sampleRate < 8000 || sampleRate > 384000 || channels < 1 || channels > AURORA_MAX_CHANNELS) return nullptr;
    try {
        return new DspProcessor(sampleRate, channels);
    } catch (...) {
        return nullptr;
    }
}

AURORA_API void AURORA_CALL aurora_dsp_destroy(void* handle) {
    delete static_cast<DspProcessor*>(handle);
}

AURORA_API int32_t AURORA_CALL aurora_dsp_set_params(void* handle, const AuroraDspParams* params) {
    if (!handle || !params) return E_POINTER;
    static_cast<DspProcessor*>(handle)->SetParams(*params);
    return S_OK;
}

AURORA_API void AURORA_CALL aurora_dsp_process(void* handle, float* interleaved, int32_t frames) {
    if (!handle || !interleaved || frames <= 0) return;
    static_cast<DspProcessor*>(handle)->Process(interleaved, frames);
}

AURORA_API void AURORA_CALL aurora_dsp_reset(void* handle) {
    if (handle) static_cast<DspProcessor*>(handle)->RequestReset();
}

AURORA_API int32_t AURORA_CALL aurora_dsp_get_metrics(void* handle, AuroraDspMetrics* out) {
    if (!handle || !out) return E_POINTER;
    *out = static_cast<DspProcessor*>(handle)->Metrics();
    return S_OK;
}

AURORA_API int32_t AURORA_CALL aurora_dsp_response_db(const AuroraDspParams* params, int32_t sampleRate,
                                                       double frequencyHz, double* outDb) {
    if (!params || !outDb) return E_POINTER;
    *outDb = DspProcessor::ResponseDb(*params, sampleRate, frequencyHz);
    return S_OK;
}

AURORA_API int32_t AURORA_CALL aurora_dsp_graphic_frequencies(int32_t bandCount, double* outFreqs,
                                                               int32_t maxCount) {
    if (!outFreqs || maxCount <= 0) return 0;
    return aurora::GraphicFrequencies(bandCount, outFreqs, maxCount);
}

AURORA_API int32_t AURORA_CALL aurora_dsp_band_q(int32_t bandCount) {
    return static_cast<int32_t>(std::lround(aurora::GraphicBandQ(bandCount) * 1000.0));
}

AURORA_API int32_t AURORA_CALL aurora_dsp_params_size(void) {
    return static_cast<int32_t>(sizeof(AuroraDspParams));
}

AURORA_API int32_t AURORA_CALL aurora_dsp_filter_size(void) {
    return static_cast<int32_t>(sizeof(AuroraFilter));
}

AURORA_API void* AURORA_CALL aurora_engine_create(void) {
    try {
        return new LoopbackEngine();
    } catch (...) {
        return nullptr;
    }
}

AURORA_API void AURORA_CALL aurora_engine_destroy(void* handle) {
    if (!handle) return;
    auto* engine = static_cast<LoopbackEngine*>(handle);
    engine->Stop();
    delete engine;
}

AURORA_API int32_t AURORA_CALL aurora_engine_start(void* handle) {
    if (!handle) return E_POINTER;
    return static_cast<LoopbackEngine*>(handle)->Start();
}

AURORA_API void AURORA_CALL aurora_engine_stop(void* handle) {
    if (handle) static_cast<LoopbackEngine*>(handle)->Stop();
}

AURORA_API int32_t AURORA_CALL aurora_engine_is_running(void* handle) {
    if (!handle) return 0;
    return static_cast<LoopbackEngine*>(handle)->IsRunning() ? 1 : 0;
}

AURORA_API int32_t AURORA_CALL aurora_engine_set_params(void* handle, const AuroraDspParams* params) {
    if (!handle || !params) return E_POINTER;
    static_cast<LoopbackEngine*>(handle)->SetParams(*params);
    return S_OK;
}

AURORA_API int32_t AURORA_CALL aurora_engine_set_fft_size(void* handle, int32_t fftSize) {
    if (!handle) return E_POINTER;
    return static_cast<int32_t>(static_cast<LoopbackEngine*>(handle)->SetFftSize(fftSize));
}

AURORA_API int32_t AURORA_CALL aurora_engine_get_info(void* handle, AuroraEngineInfo* out) {
    if (!handle || !out) return E_POINTER;
    static_cast<LoopbackEngine*>(handle)->GetInfo(out);
    return S_OK;
}

AURORA_API int32_t AURORA_CALL aurora_engine_get_analysis(void* handle, AuroraAnalysis* out) {
    if (!handle || !out) return E_POINTER;
    return static_cast<LoopbackEngine*>(handle)->GetAnalysis(out) ? 1 : 0;
}

AURORA_API int32_t AURORA_CALL aurora_engine_get_metrics(void* handle, AuroraDspMetrics* out) {
    if (!handle || !out) return E_POINTER;
    *out = static_cast<LoopbackEngine*>(handle)->GetMetrics();
    return S_OK;
}

AURORA_API void AURORA_CALL aurora_engine_reset_peak(void* handle) {
    if (handle) static_cast<LoopbackEngine*>(handle)->ResetPeak();
}

AURORA_API void* AURORA_CALL aurora_devices_create(void) {
    try {
        auto* manager = new DeviceManager();
        manager->Initialize();
        return manager;
    } catch (...) {
        return nullptr;
    }
}

AURORA_API void AURORA_CALL aurora_devices_destroy(void* handle) {
    if (!handle) return;
    static_cast<DeviceManager*>(handle)->Release();
}

AURORA_API int32_t AURORA_CALL aurora_devices_set_callback(void* handle, AuroraDeviceEventCallback callback,
                                                           void* userData) {
    if (!handle) return E_POINTER;
    static_cast<DeviceManager*>(handle)->SetCallback(callback, userData);
    return S_OK;
}

AURORA_API int32_t AURORA_CALL aurora_devices_get_json(void* handle, char* buffer, int32_t bufferSize) {
    if (!handle) return E_POINTER;
    const std::string json = static_cast<DeviceManager*>(handle)->GetJson();
    const int32_t required = static_cast<int32_t>(json.size() + 1);
    if (buffer && bufferSize >= required) {
        std::memcpy(buffer, json.c_str(), static_cast<size_t>(required));
    }
    return required;
}

AURORA_API int32_t AURORA_CALL aurora_devices_refresh(void* handle) {
    if (!handle) return E_POINTER;
    /* Enumeration always queries Core Audio live; this call validates the handle. */
    return S_OK;
}

AURORA_API int32_t AURORA_CALL aurora_shared_open(void) {
    std::lock_guard<std::mutex> lock(g_sharedMutex);
    if (g_sharedView) return S_OK;
    const std::wstring mappingName = aurora::SharedParamsMappingName();
    HANDLE mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0,
                                        sizeof(aurora::SharedParamsBlock), mappingName.c_str());
    if (!mapping) return static_cast<int32_t>(HRESULT_FROM_WIN32(GetLastError()));
    const bool fresh = GetLastError() != ERROR_ALREADY_EXISTS;
    auto* view = static_cast<aurora::SharedParamsBlock*>(MapViewOfFile(mapping, FILE_MAP_ALL_ACCESS, 0, 0,
                                                                        sizeof(aurora::SharedParamsBlock)));
    if (!view) {
        const DWORD err = GetLastError();
        CloseHandle(mapping);
        return static_cast<int32_t>(HRESULT_FROM_WIN32(err));
    }
    if (fresh || !aurora::SharedParamsValid(view)) {
        std::memset(view, 0, sizeof(aurora::SharedParamsBlock));
        view->magic = aurora::kSharedParamsMagic;
        view->version = aurora::kSharedParamsVersion;
        view->sequence = 0;
        AuroraDspParams defaults{};
        DspProcessor::DefaultParams(&defaults);
        aurora::SharedParamsWrite(view, defaults);
    }
    g_sharedHandle = mapping;
    g_sharedView = view;
    return S_OK;
}

AURORA_API void AURORA_CALL aurora_shared_close(void) {
    std::lock_guard<std::mutex> lock(g_sharedMutex);
    if (g_sharedView) {
        UnmapViewOfFile(g_sharedView);
        g_sharedView = nullptr;
    }
    if (g_sharedHandle) {
        CloseHandle(g_sharedHandle);
        g_sharedHandle = nullptr;
    }
}

AURORA_API int32_t AURORA_CALL aurora_shared_publish(const AuroraDspParams* params) {
    if (!params) return E_POINTER;
    std::lock_guard<std::mutex> lock(g_sharedMutex);
    if (!g_sharedView) return E_NOT_VALID_STATE;
    aurora::SharedParamsWrite(g_sharedView, *params);
    return S_OK;
}

AURORA_API int32_t AURORA_CALL aurora_selftest(void) {
    /* Native smoke test: flat pass-through, +6 dB peaking boost, limiter ceiling, NaN sanitation. */
    AuroraDspParams p{};
    DspProcessor::DefaultParams(&p);
    auto* dsp = aurora_dsp_create(48000, 2);
    if (!dsp) return 1;

    constexpr int kN = 4800;
    std::vector<float> buf(kN * 2, 0.0f);
    for (int i = 0; i < kN; ++i) {
        const float s = 0.1f * std::sin(2.0f * 3.14159265f * 1000.0f * static_cast<float>(i) / 48000.0f);
        buf[static_cast<size_t>(i) * 2] = s;
        buf[static_cast<size_t>(i) * 2 + 1] = s;
    }
    aurora_dsp_set_params(dsp, &p);
    std::vector<float> flat = buf;
    aurora_dsp_process(dsp, flat.data(), kN);
    float maxErr = 0.0f;
    for (size_t i = 0; i < flat.size(); ++i) maxErr = std::max(maxErr, std::fabs(flat[i] - buf[i]));
    if (maxErr > 2e-4f) {
        aurora_dsp_destroy(dsp);
        return 2;
    }

    int count = 10;
    double freqs[AURORA_MAX_GRAPHIC_BANDS]{};
    aurora::GraphicFrequencies(count, freqs, AURORA_MAX_GRAPHIC_BANDS);
    p.graphicGains[5] = 6.0; /* 1 kHz */
    aurora_dsp_reset(dsp);
    aurora_dsp_set_params(dsp, &p);
    std::vector<float> boosted = buf;
    aurora_dsp_process(dsp, boosted.data(), kN);
    double sumIn = 0.0, sumOut = 0.0;
    for (int i = 2400; i < kN; ++i) {
        sumIn += buf[static_cast<size_t>(i) * 2] * buf[static_cast<size_t>(i) * 2];
        sumOut += boosted[static_cast<size_t>(i) * 2] * boosted[static_cast<size_t>(i) * 2];
    }
    const double gainDb = 10.0 * std::log10(std::max(sumOut, 1e-12) / std::max(sumIn, 1e-12));
    if (std::fabs(gainDb - 6.0) > 0.5) {
        aurora_dsp_destroy(dsp);
        return 3;
    }

    DspProcessor::DefaultParams(&p);
    p.limiterEnabled = 1;
    p.preampDb = 12.0;
    p.limiterThresholdDb = -1.0;
    p.limiterCeilingDb = -1.0;
    aurora_dsp_reset(dsp);
    aurora_dsp_set_params(dsp, &p);
    std::vector<float> loud = buf;
    for (size_t i = 0; i < loud.size(); ++i) loud[i] *= 4.0f;
    aurora_dsp_process(dsp, loud.data(), kN);
    for (float v : loud) {
        if (!std::isfinite(v) || std::fabs(v) > 0.892) {
            aurora_dsp_destroy(dsp);
            return 4;
        }
    }

    loud[0] = std::numeric_limits<float>::quiet_NaN();
    loud[1] = std::numeric_limits<float>::infinity();
    aurora_dsp_process(dsp, loud.data(), 16);
    for (int i = 0; i < 32; ++i) {
        if (!std::isfinite(loud[i])) {
            aurora_dsp_destroy(dsp);
            return 5;
        }
    }

    aurora_dsp_destroy(dsp);
    return 0;
}

} // extern "C"
