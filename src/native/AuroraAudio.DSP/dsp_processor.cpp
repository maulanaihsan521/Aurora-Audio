#include "dsp_processor.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace aurora {

namespace {

inline double Clamp(double v, double lo, double hi, double fallback = 0.0) {
    if (!std::isfinite(v)) return fallback;
    return std::max(lo, std::min(hi, v));
}

inline int ClampInt(int v, int lo, int hi) { return std::max(lo, std::min(hi, v)); }

inline double DbToLin(double db) { return std::pow(10.0, db / 20.0); }

inline double LinToDb(double lin) {
    if (!(lin > 1e-12)) return -120.0;
    return 20.0 * std::log10(lin);
}

inline double TimeCoeff(double ms, int sampleRate) {
    const double samples = std::max(1.0, (ms * 0.001) * static_cast<double>(sampleRate));
    return std::exp(-1.0 / samples);
}

int FilterCount(int count) { return ClampInt(count, 0, AURORA_MAX_FILTERS); }

BiquadCoeffs FilterCoeff(const AuroraFilter& f, int sampleRate) {
    return DesignBiquad(f.type, f.frequencyHz, f.gainDb, f.q, sampleRate);
}

} // namespace

DspProcessor::DspProcessor(int sampleRate, int channels)
    : sampleRate_(std::max(8000, std::min(384000, sampleRate))),
      channels_(ClampInt(channels, 1, kMaxChannels)) {
    AuroraDspParams defaults{};
    DefaultParams(&defaults);
    pending_ = Prepare(defaults);
    active_ = pending_;
    paramsDirty_.store(true, std::memory_order_release);
}

void DspProcessor::DefaultParams(AuroraDspParams* out) {
    if (!out) return;
    std::memset(out, 0, sizeof(AuroraDspParams));
    out->eqEnabled = 1;
    out->bypass = 0;
    out->preampDb = 0.0;
    out->graphicBandCount = 10;

    out->parametricEnabled = 1;
    out->parametricCount = 0;
    out->headphoneEnabled = 0;
    out->headphonePreampDb = 0.0;
    out->headphoneCount = 0;

    out->bassBoostEnabled = 0;
    out->bassBoostIntensity = 60.0;
    out->bassBoostFrequencyHz = 100.0;
    out->bassBoostGainDb = 6.0;

    out->trebleEnabled = 0;
    out->trebleIntensity = 50.0;
    out->trebleFrequencyHz = 8000.0;
    out->trebleGainDb = 4.0;

    out->compressorEnabled = 0;
    out->compThresholdDb = -18.0;
    out->compRatio = 2.5;
    out->compAttackMs = 15.0;
    out->compReleaseMs = 150.0;
    out->compMakeupDb = 0.0;
    out->compKneeDb = 6.0;

    out->limiterEnabled = 0;
    out->limiterThresholdDb = -1.0;
    out->limiterCeilingDb = -1.0;
    out->limiterReleaseMs = 80.0;

    out->stereoEnabled = 0;
    out->stereoWidth = 1.0;
    out->stereoBalance = 0.0;
    out->stereoMonoBass = 1;

    out->crossfeedEnabled = 0;
    out->crossfeedIntensity = 30.0;
    out->crossfeedCutoffHz = 700.0;

    out->surroundEnabled = 0;
    out->surroundIntensity = 50.0;

    out->loudnessEnabled = 0;
    out->loudnessTargetDb = -18.0;
    out->loudnessSmoothingMs = 300.0;
}

DspProcessor::Prepared DspProcessor::Prepare(const AuroraDspParams& in) const {
    Prepared p;
    p.bypass = in.bypass != 0;
    p.preampGain = DbToLin(Clamp(in.preampDb, -24.0, 24.0));

    /* Graphic EQ: neutral defaults if disabled. */
    int gCount = (in.graphicBandCount == 15) ? 15 : (in.graphicBandCount == 31) ? 31 : 10;
    double freqs[AURORA_MAX_GRAPHIC_BANDS]{};
    GraphicFrequencies(gCount, freqs, AURORA_MAX_GRAPHIC_BANDS);
    const double gQ = GraphicBandQ(gCount);
    p.graphicCount = in.eqEnabled ? gCount : 0;
    for (int i = 0; i < p.graphicCount; ++i) {
        p.graphic[i] = DesignBiquad(AURORA_FILTER_PEAK, freqs[i], Clamp(in.graphicGains[i], -12.0, 12.0), gQ,
                                    sampleRate_);
    }

    p.parametricCount = (in.eqEnabled && in.parametricEnabled) ? FilterCount(in.parametricCount) : 0;
    for (int i = 0; i < p.parametricCount; ++i) {
        const AuroraFilter& f = in.parametricFilters[i];
        p.parametric[i] = f.enabled ? FilterCoeff(f, sampleRate_) : BiquadCoeffs{};
    }

    p.headphoneCount = in.headphoneEnabled ? FilterCount(in.headphoneCount) : 0;
    p.headphonePreampGain = DbToLin(Clamp(in.headphonePreampDb, -24.0, 24.0));
    for (int i = 0; i < p.headphoneCount; ++i) {
        const AuroraFilter& f = in.headphoneFilters[i];
        p.headphone[i] = f.enabled ? FilterCoeff(f, sampleRate_) : BiquadCoeffs{};
    }

    if (in.bassBoostEnabled) {
        const double gain = Clamp(in.bassBoostGainDb, 0.0, 12.0) * Clamp(in.bassBoostIntensity, 0.0, 100.0) / 100.0;
        p.bassEnabled = gain > 0.01;
        p.bass = DesignBiquad(AURORA_FILTER_LOW_SHELF, Clamp(in.bassBoostFrequencyHz, 40.0, 400.0), gain, 0.707,
                              sampleRate_);
    }
    if (in.trebleEnabled) {
        const double gain = Clamp(in.trebleGainDb, 0.0, 12.0) * Clamp(in.trebleIntensity, 0.0, 100.0) / 100.0;
        p.trebleEnabled = gain > 0.01;
        p.treble = DesignBiquad(AURORA_FILTER_HIGH_SHELF, Clamp(in.trebleFrequencyHz, 2000.0, 16000.0), gain, 0.707,
                                sampleRate_);
    }

    p.compressorEnabled = in.compressorEnabled != 0;
    p.compThresholdDb = Clamp(in.compThresholdDb, -60.0, 0.0, -18.0);
    p.compRatio = Clamp(in.compRatio, 1.0, 20.0, 2.5);
    p.compKneeDb = Clamp(in.compKneeDb, 0.0, 24.0, 6.0);
    p.compMakeupGain = DbToLin(Clamp(in.compMakeupDb, 0.0, 24.0, 0.0));
    p.compAttackCoeff = TimeCoeff(Clamp(in.compAttackMs, 0.1, 200.0, 15.0), sampleRate_);
    p.compReleaseCoeff = TimeCoeff(Clamp(in.compReleaseMs, 5.0, 2000.0, 150.0), sampleRate_);

    p.limiterEnabled = in.limiterEnabled != 0;
    const double ceilingDb = Clamp(in.limiterCeilingDb, -12.0, 0.0, -1.0);
    const double thresholdDb = std::min(Clamp(in.limiterThresholdDb, -24.0, 0.0, ceilingDb), ceilingDb);
    p.limiterCeilingLin = DbToLin(ceilingDb);
    p.limiterThresholdLin = DbToLin(thresholdDb);
    p.limiterReleaseCoeff = TimeCoeff(Clamp(in.limiterReleaseMs, 5.0, 1000.0, 80.0), sampleRate_);

    p.stereoEnabled = in.stereoEnabled != 0;
    p.stereoWidth = Clamp(in.stereoWidth, 0.0, 2.0, 1.0);
    p.stereoBalance = Clamp(in.stereoBalance, -1.0, 1.0, 0.0);
    p.stereoMonoBass = in.stereoMonoBass != 0;
    p.monoBassCoeff = 1.0 - std::exp(-2.0 * kPi * 120.0 / static_cast<double>(sampleRate_));

    p.crossfeedEnabled = in.crossfeedEnabled != 0;
    const double cf = Clamp(in.crossfeedIntensity, 0.0, 100.0, 30.0) / 100.0;
    p.crossfeedBleed = cf * 0.55;
    p.crossfeedMix = 1.0 - 0.30 * cf;
    p.crossfeedDelaySamples = ClampInt(static_cast<int>(std::lround(0.00027 * sampleRate_)), 1,
                                       kMaxCrossfeedDelay - 1);
    const double cfHz = Clamp(in.crossfeedCutoffHz, 300.0, 2000.0, 700.0);
    p.crossfeedLpCoeff = 1.0 - std::exp(-2.0 * kPi * cfHz / static_cast<double>(sampleRate_));

    p.surroundEnabled = in.surroundEnabled != 0;
    p.surroundWidth = 1.0 + 0.60 * (Clamp(in.surroundIntensity, 0.0, 100.0, 50.0) / 100.0);

    p.loudnessEnabled = in.loudnessEnabled != 0;
    p.loudnessTargetLin = DbToLin(Clamp(in.loudnessTargetDb, -30.0, -6.0, -18.0));
    p.loudnessCoeff = TimeCoeff(Clamp(in.loudnessSmoothingMs, 50.0, 2000.0, 300.0), sampleRate_);
    return p;
}

void DspProcessor::SetParams(const AuroraDspParams& params) {
    const Prepared prepared = Prepare(params);
    {
        std::lock_guard<std::mutex> lock(paramMutex_);
        pending_ = prepared;
    }
    paramsDirty_.store(true, std::memory_order_release);
}

bool DspProcessor::TrySetParams(const AuroraDspParams& params) {
    const Prepared prepared = Prepare(params);
    std::unique_lock<std::mutex> lock(paramMutex_, std::try_to_lock);
    if (!lock.owns_lock()) return false;
    pending_ = prepared;
    paramsDirty_.store(true, std::memory_order_release);
    return true;
}

void DspProcessor::RequestReset() { resetRequested_.store(true, std::memory_order_release); }

void DspProcessor::ResetRtState() {
    rt_ = RtState{};
    compressorGain_ = 1.0;
    limiterGain_ = 1.0;
    loudnessEnv_ = 0.0;
    loudnessGain_ = 1.0;
    crossfeedLpState_[0] = crossfeedLpState_[1] = 0.0;
    monoBassLpState_[0] = monoBassLpState_[1] = 0.0;
    std::memset(crossfeedDelay_, 0, sizeof(crossfeedDelay_));
    crossfeedWritePos_ = 0;
}

void DspProcessor::Process(float* interleaved, int frames) {
    if (!interleaved || frames <= 0) return;

    if (resetRequested_.exchange(false, std::memory_order_acq_rel)) {
        ResetRtState();
    }
    if (paramsDirty_.exchange(false, std::memory_order_acq_rel)) {
        std::unique_lock<std::mutex> lock(paramMutex_, std::try_to_lock);
        if (lock.owns_lock()) {
            active_ = pending_;
        } else {
            paramsDirty_.store(true, std::memory_order_release);
        }
    }

    const Prepared& p = active_;
    const int channels = channels_;
    const int sr = sampleRate_;

    uint64_t clipped = 0;
    uint64_t nonFinite = 0;
    double blockPeak = 0.0;
    double blockSumSq = 0.0;
    bool limiterHit = false;

    for (int f = 0; f < frames; ++f) {
        float* io = interleaved + static_cast<size_t>(f) * channels;
        double xframe[kMaxChannels]{};

        for (int c = 0; c < channels; ++c) {
            float v = io[c];
            if (!std::isfinite(v)) {
                ++nonFinite;
                v = 0.0f;
            }
            xframe[c] = std::clamp(static_cast<double>(v), -16.0, 16.0);
        }

        if (!p.bypass) {
            /* 1. Preamp + equaliser sections (all channels). */
            for (int c = 0; c < channels; ++c) {
                double x = xframe[c] * p.preampGain;
                for (int b = 0; b < p.graphicCount; ++b)
                    x = ProcessBiquad(p.graphic[b], rt_.graphic[b][c], x);
                for (int k = 0; k < p.parametricCount; ++k)
                    x = ProcessBiquad(p.parametric[k], rt_.parametric[k][c], x);
                if (p.headphoneCount > 0) {
                    x *= p.headphonePreampGain;
                    for (int k = 0; k < p.headphoneCount; ++k)
                        x = ProcessBiquad(p.headphone[k], rt_.headphone[k][c], x);
                }
                if (p.bassEnabled) x = ProcessBiquad(p.bass, rt_.bass[c], x);
                if (p.trebleEnabled) x = ProcessBiquad(p.treble, rt_.treble[c], x);
                xframe[c] = x;
            }

            /* 2. Stereo width / mono bass / surround virtualizer (first two channels). */
            if (channels >= 2 && (p.stereoEnabled || p.surroundEnabled)) {
                double l = xframe[0];
                double r = xframe[1];
                double mid = 0.5 * (l + r);
                double side = 0.5 * (l - r);

                if (p.stereoEnabled) {
                    side *= p.stereoWidth;
                    if (p.stereoMonoBass) {
                        monoBassLpState_[0] += p.monoBassCoeff * (l - monoBassLpState_[0]);
                        monoBassLpState_[1] += p.monoBassCoeff * (r - monoBassLpState_[1]);
                        const double lowSide = 0.5 * (monoBassLpState_[0] - monoBassLpState_[1]);
                        side -= lowSide;
                    }
                }
                if (p.surroundEnabled) {
                    side *= p.surroundWidth;
                }

                double outL = mid + side;
                double outR = mid - side;
                if (p.stereoEnabled) {
                    const double bal = p.stereoBalance;
                    const double gl = bal <= 0.0 ? 1.0 : 1.0 - bal;
                    const double gr = bal >= 0.0 ? 1.0 : 1.0 + bal;
                    outL *= gl;
                    outR *= gr;
                }
                xframe[0] = outL;
                xframe[1] = outR;
            }

            /* 3. Crossfeed (headphone-friendly, delayed + low-passed opposite bleed). */
            if (channels >= 2 && p.crossfeedEnabled && p.crossfeedBleed > 0.0) {
                const int delay = p.crossfeedDelaySamples;
                if (crossfeedWritePos_ >= delay) crossfeedWritePos_ = 0;
                const int pos = crossfeedWritePos_;
                const double dl = crossfeedDelay_[0][pos];
                const double dr = crossfeedDelay_[1][pos];
                crossfeedDelay_[0][pos] = static_cast<float>(xframe[0]);
                crossfeedDelay_[1][pos] = static_cast<float>(xframe[1]);
                crossfeedWritePos_ = (pos + 1 >= delay) ? 0 : pos + 1;

                crossfeedLpState_[0] += p.crossfeedLpCoeff * (dr - crossfeedLpState_[0]);
                crossfeedLpState_[1] += p.crossfeedLpCoeff * (dl - crossfeedLpState_[1]);
                const double l = xframe[0] * p.crossfeedMix + p.crossfeedBleed * crossfeedLpState_[0];
                const double r = xframe[1] * p.crossfeedMix + p.crossfeedBleed * crossfeedLpState_[1];
                xframe[0] = l;
                xframe[1] = r;
            }

            /* 4. RMS-based loudness gain (explicitly not LUFS). */
            if (p.loudnessEnabled) {
                double sq = 0.0;
                for (int c = 0; c < channels; ++c) sq += xframe[c] * xframe[c];
                sq /= static_cast<double>(channels);
                loudnessEnv_ += (1.0 - p.loudnessCoeff) * (sq - loudnessEnv_);
                const double rms = std::sqrt(std::max(loudnessEnv_, 0.0));
                double desired = 1.0;
                if (rms > 1e-4) desired = std::clamp(p.loudnessTargetLin / rms, 0.125, 8.0);
                loudnessGain_ += (1.0 - p.loudnessCoeff) * (desired - loudnessGain_);
                for (int c = 0; c < channels; ++c) xframe[c] *= loudnessGain_;
            }

            /* 5. Compressor (stereo/channel linked, soft knee). */
            if (p.compressorEnabled) {
                double peak = 0.0;
                for (int c = 0; c < channels; ++c) peak = std::max(peak, std::fabs(xframe[c]));
                double targetGain = 1.0;
                if (peak > 1e-9) {
                    const double inDb = 20.0 * std::log10(peak);
                    const double over = inDb - p.compThresholdDb;
                    double outDb = inDb;
                    if (p.compKneeDb > 0.0 && over > -p.compKneeDb * 0.5 && over < p.compKneeDb * 0.5) {
                        const double x = over + p.compKneeDb * 0.5;
                        outDb = inDb + (1.0 / p.compRatio - 1.0) * (x * x) / (2.0 * p.compKneeDb);
                    } else if (over >= p.compKneeDb * 0.5) {
                        outDb = p.compThresholdDb + over / p.compRatio;
                    }
                    const double targetDb = std::min(0.0, outDb - inDb);
                    targetGain = std::pow(10.0, targetDb / 20.0);
                }
                const double coeff = targetGain < compressorGain_ ? p.compAttackCoeff : p.compReleaseCoeff;
                compressorGain_ = coeff * compressorGain_ + (1.0 - coeff) * targetGain;
                const double g = compressorGain_ * p.compMakeupGain;
                for (int c = 0; c < channels; ++c) xframe[c] *= g;
            }

            /* 6. Peak limiter with instant attack, exponential release + final safety clamp. */
            if (p.limiterEnabled) {
                double peak = 0.0;
                for (int c = 0; c < channels; ++c) peak = std::max(peak, std::fabs(xframe[c]));
                double target = 1.0;
                if (peak > p.limiterThresholdLin && peak > 1e-12) {
                    target = std::min(1.0, p.limiterCeilingLin / peak);
                }
                if (target < limiterGain_) {
                    limiterGain_ = target;
                    limiterHit = true;
                } else {
                    limiterGain_ = p.limiterReleaseCoeff * limiterGain_ + (1.0 - p.limiterReleaseCoeff) * target;
                }
                if (limiterGain_ > 1.0) limiterGain_ = 1.0;
                for (int c = 0; c < channels; ++c) {
                    xframe[c] *= limiterGain_;
                    const double ceiling = p.limiterCeilingLin;
                    if (xframe[c] > ceiling) {
                        xframe[c] = ceiling;
                        ++clipped;
                    } else if (xframe[c] < -ceiling) {
                        xframe[c] = -ceiling;
                        ++clipped;
                    }
                }
            } else {
                /* Safety clamp even with the limiter bypassed; counted as clipped samples. */
                for (int c = 0; c < channels; ++c) {
                    if (xframe[c] > 1.0) {
                        xframe[c] = 1.0;
                        ++clipped;
                    } else if (xframe[c] < -1.0) {
                        xframe[c] = -1.0;
                        ++clipped;
                    }
                }
            }
        } else {
            for (int c = 0; c < channels; ++c) {
                if (xframe[c] > 1.0 || xframe[c] < -1.0) {
                    xframe[c] = std::clamp(xframe[c], -1.0, 1.0);
                    ++clipped;
                }
            }
        }

        for (int c = 0; c < channels; ++c) {
            double v = xframe[c];
            if (!std::isfinite(v)) {
                ++nonFinite;
                v = 0.0;
            }
            const float out = static_cast<float>(v);
            io[c] = out;
            const double a = std::fabs(v);
            if (a > blockPeak) blockPeak = a;
            blockSumSq += v * v;
        }
    }

    const uint64_t sampleCount = static_cast<uint64_t>(frames) * static_cast<uint64_t>(channels);
    const double rms = std::sqrt(blockSumSq / static_cast<double>(std::max<uint64_t>(1, sampleCount)));
    peakDb_.store(static_cast<float>(LinToDb(blockPeak)), std::memory_order_relaxed);
    rmsDb_.store(static_cast<float>(LinToDb(rms)), std::memory_order_relaxed);
    limiterEngaged_.store(limiterHit ? 1u : 0u, std::memory_order_relaxed);
    framesProcessed_.fetch_add(static_cast<uint64_t>(frames), std::memory_order_relaxed);
    if (clipped) clippedSamples_.fetch_add(clipped, std::memory_order_relaxed);
    if (nonFinite) nonFiniteSamples_.fetch_add(nonFinite, std::memory_order_relaxed);
}

AuroraDspMetrics DspProcessor::Metrics() const {
    AuroraDspMetrics m{};
    m.peakDb = peakDb_.load(std::memory_order_relaxed);
    m.rmsDb = rmsDb_.load(std::memory_order_relaxed);
    m.limiterEngaged = limiterEngaged_.load(std::memory_order_relaxed);
    m.graphRevision = 0;
    m.framesProcessed = framesProcessed_.load(std::memory_order_relaxed);
    m.clippedSamples = clippedSamples_.load(std::memory_order_relaxed);
    m.nonFiniteSamples = nonFiniteSamples_.load(std::memory_order_relaxed);
    return m;
}

double DspProcessor::ResponseDb(const AuroraDspParams& in, int sampleRate, double frequencyHz) {
    const int sr = std::max(8000, std::min(384000, sampleRate));
    if (!(frequencyHz > 0.0)) return 0.0;
    if (in.bypass) return 0.0;

    double total = Clamp(in.preampDb, -24.0, 24.0);
    double freqs[AURORA_MAX_GRAPHIC_BANDS]{};

    if (in.eqEnabled) {
        const int gCount = (in.graphicBandCount == 15) ? 15 : (in.graphicBandCount == 31) ? 31 : 10;
        GraphicFrequencies(gCount, freqs, AURORA_MAX_GRAPHIC_BANDS);
        const double gQ = GraphicBandQ(gCount);
        for (int i = 0; i < gCount; ++i) {
            const double gain = Clamp(in.graphicGains[i], -12.0, 12.0);
            if (std::fabs(gain) > 1e-6) {
                total += BiquadResponseDb(DesignBiquad(AURORA_FILTER_PEAK, freqs[i], gain, gQ, sr), frequencyHz, sr);
            }
        }
        if (in.parametricEnabled) {
            const int n = FilterCount(in.parametricCount);
            for (int i = 0; i < n; ++i) {
                const AuroraFilter& f = in.parametricFilters[i];
                if (f.enabled) total += BiquadResponseDb(FilterCoeff(f, sr), frequencyHz, sr);
            }
        }
    }

    if (in.headphoneEnabled) {
        total += Clamp(in.headphonePreampDb, -24.0, 24.0);
        const int n = FilterCount(in.headphoneCount);
        for (int i = 0; i < n; ++i) {
            const AuroraFilter& f = in.headphoneFilters[i];
            if (f.enabled) total += BiquadResponseDb(FilterCoeff(f, sr), frequencyHz, sr);
        }
    }

    if (in.bassBoostEnabled) {
        const double gain = Clamp(in.bassBoostGainDb, 0.0, 12.0) * Clamp(in.bassBoostIntensity, 0.0, 100.0) / 100.0;
        if (gain > 0.01) {
            total += BiquadResponseDb(
                DesignBiquad(AURORA_FILTER_LOW_SHELF, Clamp(in.bassBoostFrequencyHz, 40.0, 400.0), gain, 0.707, sr),
                frequencyHz, sr);
        }
    }
    if (in.trebleEnabled) {
        const double gain = Clamp(in.trebleGainDb, 0.0, 12.0) * Clamp(in.trebleIntensity, 0.0, 100.0) / 100.0;
        if (gain > 0.01) {
            total += BiquadResponseDb(DesignBiquad(AURORA_FILTER_HIGH_SHELF, Clamp(in.trebleFrequencyHz, 2000.0, 16000.0),
                                                  gain, 0.707, sr),
                                      frequencyHz, sr);
        }
    }
    if (!std::isfinite(total)) return 0.0;
    return total;
}

} // namespace aurora
