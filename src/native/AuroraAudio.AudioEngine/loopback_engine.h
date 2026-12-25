#pragma once

#include "../AuroraAudio.Analyzer/spectrum_analyzer.h"
#include "../AuroraAudio.DSP/dsp_processor.h"
#include "../common/aurora_api.h"

#include <atomic>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace aurora {

/*
 * WASAPI shared-mode loopback capture of the current default render endpoint.
 *
 * The captured mix is converted to float, processed by DspProcessor and fed to
 * the SpectrumAnalyzer.  This engine does NOT modify what the user hears; it is
 * the real-signal monitor/analyzer path.  System-wide modification is performed
 * by AuroraAudioAPO.dll when installed and active.
 */
class LoopbackEngine {
public:
    LoopbackEngine();
    ~LoopbackEngine();

    LoopbackEngine(const LoopbackEngine&) = delete;
    LoopbackEngine& operator=(const LoopbackEngine&) = delete;

    long Start();
    void Stop();
    bool IsRunning() const { return running_.load(std::memory_order_acquire); }

    void SetParams(const AuroraDspParams& params);
    long SetFftSize(int fftSize);
    void GetInfo(AuroraEngineInfo* out) const;
    bool GetAnalysis(AuroraAnalysis* out) const;
    AuroraDspMetrics GetMetrics() const;
    void ResetPeak();

private:
    void ThreadMain();
    long RunCaptureLoop();
    void SetLastError(long hr) { lastError_.store(hr, std::memory_order_release); }
    void PublishInfo(int sampleRate, int channels, int bits, bool isFloat, double latencyMs,
                     double defaultPeriodMs, double minPeriodMs, const std::wstring& name);

    SpectrumAnalyzer analyzer_;

    mutable std::mutex processorMutex_;
    std::shared_ptr<DspProcessor> processor_;
    DspProcessor* rtProcessor_ = nullptr;

    /* Params received before the capture thread creates the processor. */
    std::mutex pendingParamsMutex_;
    AuroraDspParams pendingParams_{};
    bool hasPendingParams_ = false;

    std::thread thread_;
    std::atomic<bool> stopRequested_{false};
    std::atomic<bool> running_{false};
    std::atomic<long> lastError_{0};
    std::atomic<int> requestedFft_{2048};
    std::atomic<uint64_t> framesProcessed_{0};

    mutable std::mutex infoMutex_;
    std::wstring deviceName_;
    std::string deviceNameUtf8_;
    int sampleRate_ = 0;
    int channels_ = 0;
    int bits_ = 0;
    bool isFloat_ = false;
    double streamLatencyMs_ = 0.0;
    double defaultPeriodMs_ = 0.0;
    double minPeriodMs_ = 0.0;
};

} // namespace aurora
