#pragma once

#include "../common/aurora_api.h"
#include "biquad.h"

#include <array>
#include <atomic>
#include <cstdint>
#include <mutex>

namespace aurora {

/*
 * Real-time safe processor state.
 *
 * set_params() prepares coefficients on the calling (control) thread and stores
 * them under a mutex.  The audio thread only performs try_lock(); if the lock is
 * busy it keeps using the previous coefficients for one more block.  The audio
 * thread never blocks, allocates, performs I/O or logs.
 */
class DspProcessor {
public:
    DspProcessor(int sampleRate, int channels);
    ~DspProcessor() = default;

    DspProcessor(const DspProcessor&) = delete;
    DspProcessor& operator=(const DspProcessor&) = delete;

    int SampleRate() const { return sampleRate_; }
    int Channels() const { return channels_; }

    void SetParams(const AuroraDspParams& params);
    /* Non-blocking variant intended for real-time callers; returns false if busy. */
    bool TrySetParams(const AuroraDspParams& params);
    void Process(float* interleaved, int frames);
    void RequestReset();
    AuroraDspMetrics Metrics() const;

    static void DefaultParams(AuroraDspParams* out);
    static double ResponseDb(const AuroraDspParams& params, int sampleRate, double frequencyHz);

private:
    static constexpr int kMaxChannels = AURORA_MAX_CHANNELS;
    static constexpr int kMaxGraphic = AURORA_MAX_GRAPHIC_BANDS;
    static constexpr int kMaxFilters = AURORA_MAX_FILTERS;
    static constexpr int kMaxCrossfeedDelay = 512; /* > 2 ms at 192 kHz */

    struct Prepared {
        bool bypass = false;
        double preampGain = 1.0;

        int graphicCount = 0;
        BiquadCoeffs graphic[kMaxGraphic];

        int parametricCount = 0;
        BiquadCoeffs parametric[kMaxFilters];

        int headphoneCount = 0;
        double headphonePreampGain = 1.0;
        BiquadCoeffs headphone[kMaxFilters];

        bool bassEnabled = false;
        BiquadCoeffs bass;

        bool trebleEnabled = false;
        BiquadCoeffs treble;

        bool compressorEnabled = false;
        double compThresholdDb = -12.0;
        double compRatio = 2.0;
        double compKneeDb = 6.0;
        double compMakeupGain = 1.0;
        double compAttackCoeff = 0.0;
        double compReleaseCoeff = 0.0;

        bool limiterEnabled = false;
        double limiterThresholdLin = 0.891251; /* -1 dB */
        double limiterCeilingLin = 0.891251;
        double limiterReleaseCoeff = 0.0;

        bool stereoEnabled = false;
        double stereoWidth = 1.0;
        double stereoBalance = 0.0;
        bool stereoMonoBass = false;
        double monoBassCoeff = 0.0;

        bool crossfeedEnabled = false;
        double crossfeedBleed = 0.0;
        double crossfeedMix = 1.0;
        int crossfeedDelaySamples = 0;
        double crossfeedLpCoeff = 0.0;

        bool surroundEnabled = false;
        double surroundWidth = 1.0;

        bool loudnessEnabled = false;
        double loudnessTargetLin = 0.1258925; /* -18 dBFS RMS */
        double loudnessCoeff = 0.0;
    };

    struct RtState {
        BiquadState graphic[kMaxGraphic][kMaxChannels];
        BiquadState parametric[kMaxFilters][kMaxChannels];
        BiquadState headphone[kMaxFilters][kMaxChannels];
        BiquadState bass[kMaxChannels];
        BiquadState treble[kMaxChannels];
    };

    Prepared Prepare(const AuroraDspParams& params) const;
    void ResetRtState();

    int sampleRate_;
    int channels_;

    std::mutex paramMutex_;
    Prepared pending_;
    std::atomic<bool> paramsDirty_{true};
    Prepared active_;
    RtState rt_{};
    std::atomic<bool> resetRequested_{true};

    /* Block-based effect state (audio thread only). */
    double compressorGain_ = 1.0;
    double limiterGain_ = 1.0;
    double loudnessEnv_ = 0.0;
    double loudnessGain_ = 1.0;
    double crossfeedLpState_[2]{};
    float crossfeedDelay_[2][kMaxCrossfeedDelay]{};
    int crossfeedWritePos_ = 0;
    double monoBassLpState_[2]{};
    double monoBassLpCoeff_ = 0.0;

    /* Runtime metrics */
    std::atomic<float> peakDb_{-100.0f};
    std::atomic<float> rmsDb_{-100.0f};
    std::atomic<uint32_t> limiterEngaged_{0};
    std::atomic<uint64_t> framesProcessed_{0};
    std::atomic<uint64_t> clippedSamples_{0};
    std::atomic<uint64_t> nonFiniteSamples_{0};
};

} // namespace aurora
