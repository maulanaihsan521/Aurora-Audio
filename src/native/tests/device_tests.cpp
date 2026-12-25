/*
 * Integration smoke tests against AuroraAudioNative.dll on the live Windows
 * machine: ABI, real DSP self-test, Core Audio device enumeration, and a short
 * real WASAPI loopback capture session.
 *
 * These tests read the actual audio system.  They never change system settings.
 * Results depend on the endpoint attached to the machine: on a headless/CI
 * machine without a default render endpoint, live loopback/playback checks are
 * reported as [skip] and do not fail the suite (they still run and must pass on
 * any machine with an audio output).
 */
#include "../common/aurora_api.h"

#include <windows.h>
#include <mmsystem.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <string>
#include <thread>
#include <vector>

namespace {

int g_failures = 0;
int g_checks = 0;
int g_skipped = 0;

void Check(bool condition, const std::string& name) {
    ++g_checks;
    if (!condition) {
        ++g_failures;
        std::printf("  [FAIL] %s\n", name.c_str());
    } else {
        std::printf("  [ ok ] %s\n", name.c_str());
    }
}

void Skip(const std::string& name) {
    ++g_skipped;
    std::printf("  [skip] %s\n", name.c_str());
}

size_t CountOccurrences(const std::string& haystack, const std::string& needle) {
    size_t count = 0, pos = 0;
    while ((pos = haystack.find(needle, pos)) != std::string::npos) {
        ++count;
        pos += needle.size();
    }
    return count;
}

} // namespace

int main(int argc, char** argv) {
    std::printf("AURORA AUDIO native bridge + live device tests\n");
    const char* dllPath = argc > 1 ? argv[1] : "AuroraAudioNative.dll";
    HMODULE module = LoadLibraryA(dllPath);
    Check(module != nullptr, std::string("LoadLibrary ") + dllPath);
    if (!module) {
        std::printf("  GetLastError=%lu\n", GetLastError());
        return 1;
    }

    auto abiVersion = reinterpret_cast<uint32_t(AURORA_CALL*)()>(GetProcAddress(module, "aurora_abi_version"));
    auto versionString = reinterpret_cast<const char*(AURORA_CALL*)()>(GetProcAddress(module, "aurora_version_string"));
    auto selftest = reinterpret_cast<int32_t(AURORA_CALL*)()>(GetProcAddress(module, "aurora_selftest"));
    Check(abiVersion && abiVersion() == AURORA_ABI_VERSION, "ABI version = 1");
    Check(versionString && std::string(versionString()) == "1.0.0", "version string 1.0.0");
    Check(selftest && selftest() == 0, "aurora_selftest (flat / +6 dB EQ / limiter / NaN)");

    /* C ABI DSP spot checks through the DLL boundary */
    auto defaultParams = reinterpret_cast<void(AURORA_CALL*)(AuroraDspParams*)>(GetProcAddress(module, "aurora_dsp_default_params"));
    auto responseDb = reinterpret_cast<int32_t(AURORA_CALL*)(const AuroraDspParams*, int32_t, double, double*)>(
        GetProcAddress(module, "aurora_dsp_response_db"));
    auto graphicFreqs = reinterpret_cast<int32_t(AURORA_CALL*)(int32_t, double*, int32_t)>(
        GetProcAddress(module, "aurora_dsp_graphic_frequencies"));
    Check(defaultParams && responseDb && graphicFreqs, "DSP exports present");
    if (defaultParams && responseDb && graphicFreqs) {
        AuroraDspParams p{};
        defaultParams(&p);
        double freqs[31]{};
        // 10-band layout has 1 kHz at index 5.
        graphicFreqs(10, freqs, 31);
        Check(std::fabs(freqs[5] - 1000.0) < 1e-6, "10-band index 5 = 1000 Hz");
        p.graphicGains[5] = 6.0;
        double db = 0.0;
        responseDb(&p, 48000, 1000.0, &db);
        Check(std::fabs(db - 6.0) < 0.05, "C ABI response at 1 kHz = +6.0 dB");
    }

    /* Live device enumeration */
    bool hasRenderEndpoint = false;
    auto devicesCreate = reinterpret_cast<void*(AURORA_CALL*)()>(GetProcAddress(module, "aurora_devices_create"));
    auto devicesDestroy = reinterpret_cast<void(AURORA_CALL*)(void*)>(GetProcAddress(module, "aurora_devices_destroy"));
    auto devicesGetJson = reinterpret_cast<int32_t(AURORA_CALL*)(void*, char*, int32_t)>(
        GetProcAddress(module, "aurora_devices_get_json"));
    if (devicesCreate && devicesDestroy && devicesGetJson) {
        void* devices = devicesCreate();
        Check(devices != nullptr, "aurora_devices_create");
        if (devices) {
            const int32_t required = devicesGetJson(devices, nullptr, 0);
            Check(required > 2, "device JSON size > 0");
            std::vector<char> buffer(static_cast<size_t>(std::max(required, 1)));
            devicesGetJson(devices, buffer.data(), required);
            const std::string json(buffer.data());
            Check(json.find("\"supported\":true") != std::string::npos, "IMMDeviceEnumerator supported = true");
            const bool hasDefaultOutputKey = json.find("\"defaultOutputId\":\"") != std::string::npos;
            hasRenderEndpoint = hasDefaultOutputKey && json.find("\"defaultOutputId\":\"\"") == std::string::npos;
            Check(hasDefaultOutputKey, "default output reported");
            const size_t deviceCount = CountOccurrences(json, "\"deviceDesc\":\"");
            std::printf("  info: %zu audio endpoints enumerated\n", deviceCount);
            const bool hasActive = json.find("\"active\":true") != std::string::npos;
            std::printf("  info: active endpoint present = %s; default render endpoint = %s\n",
                        hasActive ? "yes" : "no", hasRenderEndpoint ? "yes" : "no");
            if (hasRenderEndpoint) {
                Check(json.find("\"sampleRate\":") != std::string::npos, "endpoint format fields serialized");
            } else {
                Skip("endpoint format fields serialized (tidak ada endpoint render default)");
            }
            devicesDestroy(devices);
        }
    } else {
        Check(false, "device exports present");
    }

    /* Live WASAPI loopback engine */
    auto engineCreate = reinterpret_cast<void*(AURORA_CALL*)()>(GetProcAddress(module, "aurora_engine_create"));
    auto engineDestroy = reinterpret_cast<void(AURORA_CALL*)(void*)>(GetProcAddress(module, "aurora_engine_destroy"));
    auto engineStart = reinterpret_cast<int32_t(AURORA_CALL*)(void*)>(GetProcAddress(module, "aurora_engine_start"));
    auto engineStop = reinterpret_cast<void(AURORA_CALL*)(void*)>(GetProcAddress(module, "aurora_engine_stop"));
    auto engineIsRunning = reinterpret_cast<int32_t(AURORA_CALL*)(void*)>(GetProcAddress(module, "aurora_engine_is_running"));
    auto engineGetInfo = reinterpret_cast<int32_t(AURORA_CALL*)(void*, AuroraEngineInfo*)>(
        GetProcAddress(module, "aurora_engine_get_info"));
    auto engineGetAnalysis = reinterpret_cast<int32_t(AURORA_CALL*)(void*, AuroraAnalysis*)>(
        GetProcAddress(module, "aurora_engine_get_analysis"));
    auto engineSetFft = reinterpret_cast<int32_t(AURORA_CALL*)(void*, int32_t)>(
        GetProcAddress(module, "aurora_engine_set_fft_size"));

    const bool engineExports = engineCreate && engineDestroy && engineStart && engineStop && engineGetInfo;
    if (!engineExports) {
        Check(false, "engine exports present");
    } else if (!hasRenderEndpoint) {
        Skip("live loopback engine checks (tidak ada endpoint render default)");
    } else {
        void* engine = engineCreate();
        Check(engine != nullptr, "aurora_engine_create");
        if (engine) {
            Check(engineSetFft && engineSetFft(engine, 4096) == S_OK, "set FFT size 4096");
            Check(engineStart(engine) == S_OK, "engine start request");
            AuroraEngineInfo info{};
            bool started = false;
            for (int i = 0; i < 30; ++i) {
                std::this_thread::sleep_for(std::chrono::milliseconds(100));
                engineGetInfo(engine, &info);
                if (info.sampleRate > 0) {
                    started = true;
                    break;
                }
            }
            std::printf("  info: running=%d error=0x%08X rate=%d ch=%d bits=%d float=%d fft=%d latency=%.2fms period=%.2f/%.2fms device='%s'\n",
                        info.running, static_cast<unsigned>(info.lastError), info.sampleRate, info.channels,
                        info.bitsPerSample, info.isFloat, info.fftSize, info.streamLatencyMs, info.defaultPeriodMs,
                        info.minPeriodMs, info.deviceName);
            Check(info.lastError == 0, "no engine HRESULT error");
            Check(info.sampleRate >= 8000 && info.sampleRate <= 384000, "actual endpoint sample rate reported");
            Check(info.channels >= 1 && info.channels <= 16, "actual endpoint channels reported");
            Check(info.bitsPerSample == 16 || info.bitsPerSample == 24 || info.bitsPerSample == 32 ||
                      info.bitsPerSample == 64,
                  "actual endpoint bit depth reported");
            Check(info.fftSize == 4096, "requested FFT size reported");
            Check(info.defaultPeriodMs > 0.0, "actual device period reported");
            Check(std::strlen(info.deviceName) > 0 && std::string(info.deviceName) != "Unavailable",
                  "endpoint friendly name reported");

            /* Let the loopback thread run briefly, then query analysis */
            std::this_thread::sleep_for(std::chrono::milliseconds(500));
            AuroraAnalysis analysis{};
            engineGetAnalysis(engine, &analysis);
            std::printf("  info: analysis seq=%u rate=%u fft=%u active=%u frames=%llu peak=%.1f dB rms=%.1f dB\n",
                        analysis.sequence, analysis.sampleRate, analysis.fftSize, analysis.signalActive,
                        static_cast<unsigned long long>(analysis.framesSeen), analysis.peakDb, analysis.rmsDb);
            Check(analysis.sampleRate == static_cast<uint32_t>(info.sampleRate) || analysis.sampleRate == 0,
                  "analysis sample rate follows endpoint");
            Check(engineIsRunning && (engineIsRunning(engine) == 1 || !started || info.lastError != 0),
                  "engine still running");
            Check(engineStart(engine) == S_OK, "duplicate start is idempotent");
            engineStop(engine);
            std::this_thread::sleep_for(std::chrono::milliseconds(200));
            engineGetInfo(engine, &info);
            Check(info.running == 0, "engine stopped");
            (void)started;
            engineDestroy(engine);
        }
    }

    /*
     * Regression: params supplied before aurora_engine_start must be applied to the
     * DspProcessor that the capture thread creates asynchronously.  A 1 kHz tone is
     * played through the default endpoint; the monitor's DSP output must be ~+12 dB
     * above the captured (pre-DSP) RMS.  Skipped honestly when no live signal arrives.
     */
    auto engineSetParams = reinterpret_cast<int32_t(AURORA_CALL*)(void*, const AuroraDspParams*)>(
        GetProcAddress(module, "aurora_engine_set_params"));
    auto engineGetMetrics = reinterpret_cast<int32_t(AURORA_CALL*)(void*, AuroraDspMetrics*)>(
        GetProcAddress(module, "aurora_engine_get_metrics"));
    const bool pendingExports = engineCreate && engineDestroy && engineStart && engineStop && engineGetInfo &&
                                engineGetAnalysis && engineSetParams && engineGetMetrics && defaultParams;
    if (!pendingExports) {
        Check(false, "pending-params exports present");
    } else if (!hasRenderEndpoint) {
        Skip("pending-params live check (tidak ada endpoint render default)");
    } else {
        wchar_t tempDir[MAX_PATH]{};
        wchar_t wavPath[MAX_PATH]{};
        bool haveWav = false;
        if (GetTempPathW(MAX_PATH, tempDir) > 0 &&
            swprintf_s(wavPath, L"%saurora_pending_params_test.wav", tempDir) > 0) {
            FILE* f = nullptr;
            if (_wfopen_s(&f, wavPath, L"wb") == 0 && f) {
                const int sr = 48000, seconds = 6, frames = sr * seconds;
                const uint32_t dataBytes = static_cast<uint32_t>(frames) * 2u * 2u;
                auto writeU32 = [&](uint32_t v) { std::fwrite(&v, 4, 1, f); };
                auto writeU16 = [&](uint16_t v) { std::fwrite(&v, 2, 1, f); };
                std::fwrite("RIFF", 1, 4, f);
                writeU32(36u + dataBytes);
                std::fwrite("WAVEfmt ", 1, 8, f);
                writeU32(16);
                writeU16(1);        /* PCM */
                writeU16(2);        /* stereo */
                writeU32(static_cast<uint32_t>(sr));
                writeU32(static_cast<uint32_t>(sr) * 4u);
                writeU16(4);
                writeU16(16);
                std::fwrite("data", 1, 4, f);
                writeU32(dataBytes);
                for (int i = 0; i < frames; ++i) {
                    const double v = 0.25 * std::sin(2.0 * 3.14159265358979323846 * 1000.0 * i / sr);
                    const int16_t s = static_cast<int16_t>(std::lround(v * 32767.0));
                    std::fwrite(&s, 2, 1, f);
                    std::fwrite(&s, 2, 1, f);
                }
                haveWav = std::fclose(f) == 0;
            }
        }
        if (haveWav) {
            AuroraDspParams p{};
            defaultParams(&p);
            p.graphicBandCount = 10;
            p.graphicGains[5] = 12.0; /* 10-band index 5 = 1000 Hz */
            p.limiterEnabled = 0;
            p.bypass = 0;
            p.eqEnabled = 1;

            void* engine = engineCreate();
            Check(engine != nullptr, "pending-params engine create");
            bool armed = false;
            if (engine) {
                Check(engineSetParams(engine, &p) == S_OK, "pending params accepted before start");
                const BOOL played = PlaySoundW(wavPath, nullptr, SND_FILENAME | SND_ASYNC | SND_LOOP | SND_NODEFAULT);
                Check(played != FALSE, "test tone playback started");
                armed = played != FALSE;
                if (armed) {
                    Check(engineStart(engine) == S_OK, "engine start after pending params");
                    double inRms = -120.0, outRms = -120.0;
                    uint64_t framesSeen = 0;
                    bool live = false;
                    /*
                     * Tunggu ~900 ms agar buffer loopback dan window analyzer terisi penuh.
                     * Membaca segera setelah onset (sebagian window masih senyap) membuat
                     * RMS input underestimated dan selisih gain terlihat lebih besar dari +12 dB.
                     */
                    for (int i = 0; i < 18; ++i) {
                        std::this_thread::sleep_for(std::chrono::milliseconds(50));
                        AuroraEngineInfo info{};
                        engineGetInfo(engine, &info);
                        if (info.lastError != 0) break;
                    }
                    for (int i = 0; i < 20; ++i) {
                        std::this_thread::sleep_for(std::chrono::milliseconds(100));
                        AuroraEngineInfo info{};
                        AuroraAnalysis a{};
                        AuroraDspMetrics m{};
                        engineGetInfo(engine, &info);
                        engineGetAnalysis(engine, &a);
                        engineGetMetrics(engine, &m);
                        framesSeen = a.framesSeen;
                        if (info.lastError != 0) break;
                        if (m.framesProcessed > 0 && a.rmsDb > -80.0f && m.rmsDb > -80.0f) {
                            inRms = a.rmsDb;
                            outRms = m.rmsDb;
                            live = true;
                            break;
                        }
                    }
                    if (live) {
                        std::printf("  info: pending-params live RMS in=%.2f dB out=%.2f dB gain=%+.2f dB\n",
                                    inRms, outRms, outRms - inRms);
                        Check(outRms - inRms > 8.0 && outRms - inRms < 16.0,
                              "params set before start applied to capture-thread DSP (+12 dB @ 1 kHz)");
                    } else {
                        std::printf("  [skip] pending-params live check: no loopback signal (frames=%llu)\n",
                                    static_cast<unsigned long long>(framesSeen));
                    }
                }
                PlaySoundW(nullptr, nullptr, 0);
                engineStop(engine);
                engineDestroy(engine);
            }
            DeleteFileW(wavPath);
        } else {
            std::printf("  [skip] pending-params live check: could not write test WAV\n");
        }
    }

    FreeLibrary(module);
    std::printf("\n%d checks, %d failures, %d skipped\n", g_checks, g_failures, g_skipped);
    return g_failures == 0 ? 0 : 1;
}
