#include "spectrum_analyzer.h"

#include <algorithm>
#include <cmath>
#include <iterator>

namespace aurora {

namespace {
constexpr double kPi = 3.14159265358979323846;
constexpr float kFloorDb = -100.0f;
constexpr float kSilenceThresholdDb = -78.0f;

inline float LinearToDb(double x) {
    return static_cast<float>(20.0 * std::log10(std::max(x, 1e-9)));
}

inline float ClampDb(float db) {
    if (!std::isfinite(db)) return kFloorDb;
    return std::max(kFloorDb, std::min(6.0f, db));
}
} // namespace

SpectrumAnalyzer::SpectrumAnalyzer() {
    Configure(48000, 2048, AURORA_ANALYZER_BINS);
}

void SpectrumAnalyzer::Configure(int sampleRate, int fftSize, int bins) {
    sampleRate_ = std::max(8000, sampleRate);
    if (fftSize < 256 || fftSize > Fft::kMaxSize || (fftSize & (fftSize - 1)) != 0) fftSize = 2048;
    bins_ = std::max(8, std::min(AURORA_ANALYZER_BINS, bins));
    fftSize_ = fftSize;
    fft_.Configure(fftSize_);

    double sum = 0.0;
    for (int i = 0; i < fftSize_; ++i) {
        window_[i] = 0.5 * (1.0 - std::cos(2.0 * kPi * static_cast<double>(i) / static_cast<double>(fftSize_ - 1)));
        sum += window_[i];
    }
    windowGain_ = std::max(1e-9, sum / static_cast<double>(fftSize_));
    Reset();
}

void SpectrumAnalyzer::Reset() {
    mixCount_ = 0;
    hasSpectrum_ = false;
    framesSeen_ = 0;
    for (int i = 0; i < AURORA_ANALYZER_BINS; ++i) smoothed_[i] = kFloorDb;
    std::fill(std::begin(mix_), std::end(mix_), 0.0);
    AuroraAnalysis empty{};
    empty.sampleRate = static_cast<uint32_t>(sampleRate_);
    empty.fftSize = static_cast<uint32_t>(fftSize_);
    empty.lowFrequencyHz = 20.0f;
    empty.highFrequencyHz = 20000.0f;
    empty.peakDb = -100.0f;
    empty.rmsDb = -100.0f;
    for (int i = 0; i < AURORA_ANALYZER_BINS; ++i) empty.binsDb[i] = kFloorDb;
    InterlockedIncrement(&sequence_);
    snapshot_ = empty;
    InterlockedIncrement(&sequence_);
}

void SpectrumAnalyzer::Push(const float* interleaved, int frames, int channels) {
    if (!interleaved || frames <= 0 || channels <= 0) return;
    const int safeChannels = std::min(channels, 16);
    const float invChannels = 1.0f / static_cast<float>(safeChannels);

    for (int f = 0; f < frames; ++f) {
        const float* frame = interleaved + static_cast<size_t>(f) * channels;
        double mono = 0.0;
        for (int c = 0; c < safeChannels; ++c) {
            const float v = frame[c];
            mono += std::isfinite(v) ? static_cast<double>(v) : 0.0;
        }
        mono *= invChannels;
        mix_[mixCount_++] = mono;
        ++framesSeen_;
        if (mixCount_ >= fftSize_) {
            ComputeSpectrum(static_cast<float>(std::fabs(mono)), static_cast<float>(std::fabs(mono)));
            mixCount_ = 0;
        }
    }
}

void SpectrumAnalyzer::ComputeSpectrum(float /*lastPeak*/, float /*lastRms*/) {
    for (int i = 0; i < fftSize_; ++i) {
        re_[i] = mix_[i] * window_[i];
        im_[i] = 0.0;
    }
    fft_.Forward(re_, im_);

    const double nyquist = sampleRate_ * 0.5;
    const double binHz = static_cast<double>(sampleRate_) / static_cast<double>(fftSize_);
    const double maxFreq = std::min(20000.0, nyquist);
    const double minFreq = 20.0;

    float newBins[AURORA_ANALYZER_BINS];
    for (int b = 0; b < bins_; ++b) {
        const double f0 = minFreq * std::pow(maxFreq / minFreq, static_cast<double>(b) / static_cast<double>(bins_));
        const double f1 = minFreq * std::pow(maxFreq / minFreq, static_cast<double>(b + 1) / static_cast<double>(bins_));
        int k0 = std::max(1, static_cast<int>(std::floor(f0 / binHz)));
        int k1 = std::min(fftSize_ / 2 - 1, static_cast<int>(std::ceil(f1 / binHz)));
        if (k1 < k0) k1 = k0;

        double peakMag = 0.0;
        for (int k = k0; k <= k1; ++k) {
            const double mag = std::sqrt(re_[k] * re_[k] + im_[k] * im_[k]);
            if (mag > peakMag) peakMag = mag;
        }
        /* Normalize so a full-scale sine reads approximately 0 dBFS. */
        const double amplitude = (2.0 * peakMag) / (static_cast<double>(fftSize_) * windowGain_);
        newBins[b] = std::max(kFloorDb, std::min(6.0f, LinearToDb(amplitude)));
    }

    for (int b = 0; b < bins_; ++b) {
        if (!hasSpectrum_) {
            smoothed_[b] = newBins[b];
        } else if (newBins[b] >= smoothed_[b]) {
            smoothed_[b] = 0.30f * smoothed_[b] + 0.70f * newBins[b]; /* fast attack */
        } else {
            smoothed_[b] = 0.82f * smoothed_[b] + 0.18f * newBins[b]; /* smooth decay */
        }
    }
    hasSpectrum_ = true;

    double sumSq = 0.0;
    float peak = 0.0f;
    for (int i = 0; i < fftSize_; ++i) {
        const float v = static_cast<float>(mix_[i]);
        const float a = std::fabs(v);
        if (a > peak) peak = a;
        sumSq += static_cast<double>(v) * v;
    }
    const double rms = std::sqrt(sumSq / static_cast<double>(fftSize_));
    const float peakDb = LinearToDb(peak);
    const float rmsDb = LinearToDb(rms);
    Publish(peakDb, rmsDb, true);
}

void SpectrumAnalyzer::Publish(float peak, float rms, bool fromAudio) {
    InterlockedIncrement(&sequence_);
    snapshot_.sampleRate = static_cast<uint32_t>(sampleRate_);
    snapshot_.fftSize = static_cast<uint32_t>(fftSize_);
    snapshot_.lowFrequencyHz = 20.0f;
    snapshot_.highFrequencyHz = static_cast<float>(std::min(20000.0, sampleRate_ * 0.5));
    snapshot_.framesSeen = framesSeen_;
    if (fromAudio) {
        snapshot_.peakDb = std::max(-100.0f, std::min(6.0f, peak));
        snapshot_.rmsDb = std::max(-100.0f, std::min(6.0f, rms));
        snapshot_.signalActive = rms > kSilenceThresholdDb ? 1u : 0u;
        for (int i = 0; i < AURORA_ANALYZER_BINS; ++i) {
            snapshot_.binsDb[i] = i < bins_ ? ClampDb(smoothed_[i]) : kFloorDb;
        }
    }
    InterlockedIncrement(&sequence_);
}

bool SpectrumAnalyzer::GetSnapshot(AuroraAnalysis* out) const {
    if (!out) return false;
    for (int attempt = 0; attempt < 8; ++attempt) {
        const LONG s1 = sequence_;
        if (s1 & 1) continue;
        MemoryBarrier();
        const AuroraAnalysis copy = snapshot_;
        MemoryBarrier();
        const LONG s2 = sequence_;
        if (s1 == s2) {
            *out = copy;
            return true;
        }
    }
    *out = snapshot_;
    return false;
}

} // namespace aurora
