#pragma once

#include "../common/aurora_api.h"
#include "fft.h"

#include <windows.h>

namespace aurora {

/*
 * Real-time log-band spectrum analyzer.
 *
 * Push() is called from the audio thread only.  All buffers are preallocated in
 * the constructor; Push() performs no heap allocation, locking or I/O.
 * Snapshot publication uses a single-writer seqlock; GetSnapshot() may be
 * called from any UI thread.
 */
class SpectrumAnalyzer {
public:
    SpectrumAnalyzer();

    void Configure(int sampleRate, int fftSize, int bins = AURORA_ANALYZER_BINS);
    void Reset();
    void Push(const float* interleaved, int frames, int channels);
    bool GetSnapshot(AuroraAnalysis* out) const;
    int FftSize() const { return fftSize_; }
    int SampleRate() const { return sampleRate_; }

private:
    void Publish(float peak, float rms, bool active);
    void ComputeSpectrum(float peak, float rms);

    Fft fft_;
    int sampleRate_ = 48000;
    int fftSize_ = 2048;
    int bins_ = AURORA_ANALYZER_BINS;
    double window_[Fft::kMaxSize]{};
    double windowGain_ = 0.5;
    double re_[Fft::kMaxSize]{};
    double im_[Fft::kMaxSize]{};
    double mix_[Fft::kMaxSize]{};
    int mixCount_ = 0;
    float smoothed_[AURORA_ANALYZER_BINS]{};
    bool hasSpectrum_ = false;

    AuroraAnalysis snapshot_{};
    volatile LONG sequence_ = 0;
    uint64_t framesSeen_ = 0;
};

} // namespace aurora
