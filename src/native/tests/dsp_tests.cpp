#include "../AuroraAudio.Analyzer/spectrum_analyzer.h"
#include "../AuroraAudio.DSP/biquad.h"
#include "../AuroraAudio.DSP/dsp_processor.h"

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <limits>
#include <memory>
#include <string>
#include <vector>

using namespace aurora;

namespace {

int g_failures = 0;
int g_checks = 0;

void Check(bool condition, const std::string& name) {
    ++g_checks;
    if (!condition) {
        ++g_failures;
        std::printf("  [FAIL] %s\n", name.c_str());
    } else {
        std::printf("  [ ok ] %s\n", name.c_str());
    }
}

bool Near(double a, double b, double tol) { return std::fabs(a - b) <= tol; }

std::vector<float> MakeSine(int sr, int channels, double freq, double amp, int frames) {
    std::vector<float> buf(static_cast<size_t>(frames) * channels);
    for (int i = 0; i < frames; ++i) {
        const float v = static_cast<float>(amp * std::sin(2.0 * kPi * freq * static_cast<double>(i) / sr));
        for (int c = 0; c < channels; ++c) buf[static_cast<size_t>(i) * channels + c] = v;
    }
    return buf;
}

double Rms(const std::vector<float>& buf, int channels, int fromFrame) {
    double sum = 0.0;
    size_t start = static_cast<size_t>(fromFrame) * channels;
    for (size_t i = start; i < buf.size(); ++i) sum += static_cast<double>(buf[i]) * buf[i];
    return std::sqrt(sum / static_cast<double>(std::max<size_t>(1, buf.size() - start)));
}

double RmsLeft(const std::vector<float>& buf, int channels, int fromFrame) {
    double sum = 0.0;
    size_t count = 0;
    for (size_t i = static_cast<size_t>(fromFrame) * channels; i < buf.size(); i += channels) {
        sum += static_cast<double>(buf[i]) * buf[i];
        ++count;
    }
    return std::sqrt(sum / static_cast<double>(std::max<size_t>(1, count)));
}

double ChannelRms(const std::vector<float>& buf, int channels, int ch, int fromFrame) {
    double sum = 0.0;
    size_t count = 0;
    for (size_t i = static_cast<size_t>(fromFrame) * channels + ch; i < buf.size(); i += channels) {
        sum += static_cast<double>(buf[i]) * buf[i];
        ++count;
    }
    return std::sqrt(sum / static_cast<double>(std::max<size_t>(1, count)));
}

void TestGraphicFrequencies() {
    std::printf("[Graphic frequencies]\n");
    double f[AURORA_MAX_GRAPHIC_BANDS]{};
    Check(GraphicFrequencies(10, f, AURORA_MAX_GRAPHIC_BANDS) == 10, "10 bands returned");
    Check(Near(f[0], 32.0, 1e-6) && Near(f[9], 16000.0, 1e-6), "10-band endpoints 32 Hz / 16 kHz");
    Check(GraphicFrequencies(15, f, AURORA_MAX_GRAPHIC_BANDS) == 15, "15 bands returned");
    Check(GraphicFrequencies(31, f, AURORA_MAX_GRAPHIC_BANDS) == 31, "31 bands returned");
    Check(Near(f[0], 20.0, 1e-6) && Near(f[30], 20000.0, 1e-6), "31-band endpoints 20 Hz / 20 kHz");
    Check(GraphicFrequencies(7, f, AURORA_MAX_GRAPHIC_BANDS) == 0, "invalid band count rejected");
    Check(Near(GraphicBandQ(10), 1.41, 1e-9) && Near(GraphicBandQ(31), 4.318, 1e-9), "Q factors");
}

void TestBiquadMath() {
    std::printf("[Biquad math]\n");
    auto peak = DesignBiquad(AURORA_FILTER_PEAK, 1000.0, 6.0, 1.41, 48000);
    Check(Near(BiquadResponseDb(peak, 1000.0, 48000), 6.0, 0.05), "peak response at fc = +6 dB");
    Check(std::fabs(BiquadResponseDb(peak, 20.0, 48000)) < 0.2, "peak response far from fc = 0 dB");
    auto ls = DesignBiquad(AURORA_FILTER_LOW_SHELF, 100.0, 6.0, 0.707, 48000);
    Check(Near(BiquadResponseDb(ls, 20.0, 48000), 6.0, 0.35), "low shelf low-frequency gain");
    auto hs = DesignBiquad(AURORA_FILTER_HIGH_SHELF, 8000.0, -6.0, 0.707, 48000);
    Check(Near(BiquadResponseDb(hs, 20000.0, 48000), -6.0, 0.6), "high shelf high-frequency cut");
    auto lp = DesignBiquad(AURORA_FILTER_LOW_PASS, 1000.0, 0.0, 0.707, 48000);
    Check(Near(BiquadResponseDb(lp, 1000.0, 48000), -3.01, 0.25), "low-pass -3 dB at fc");
    Check(BiquadResponseDb(lp, 8000.0, 48000) < -30.0, "low-pass attenuation at 8 kHz");
    auto hp = DesignBiquad(AURORA_FILTER_HIGH_PASS, 1000.0, 0.0, 0.707, 48000);
    Check(Near(BiquadResponseDb(hp, 1000.0, 48000), -3.01, 0.25), "high-pass -3 dB at fc");
    Check(BiquadResponseDb(hp, 100.0, 48000) < -30.0, "high-pass attenuation at 100 Hz");
    auto notch = DesignBiquad(AURORA_FILTER_NOTCH, 1000.0, 0.0, 2.0, 48000);
    Check(BiquadResponseDb(notch, 1000.0, 48000) < -100.0, "notch deep at fc");
    auto bp = DesignBiquad(AURORA_FILTER_BAND_PASS, 1000.0, 0.0, 2.0, 48000);
    Check(Near(BiquadResponseDb(bp, 1000.0, 48000), 0.0, 0.05), "band-pass 0 dB at fc");
    Check(BiquadResponseDb(bp, 100.0, 48000) < -20.0, "band-pass rejects far frequencies");
    auto invalid = DesignBiquad(AURORA_FILTER_PEAK, std::numeric_limits<double>::quiet_NaN(), 6.0, 1.0, 48000);
    Check(IsFiniteBiquad(invalid), "NaN frequency falls back to finite coefficients");
}

void TestFlatAndPreamp() {
    std::printf("[Flat pass-through and preamp]\n");
    const int sr = 48000, ch = 2, n = 4800;
    DspProcessor dsp(sr, ch);
    AuroraDspParams p{};
    DspProcessor::DefaultParams(&p);
    dsp.SetParams(p);
    auto in = MakeSine(sr, ch, 1000.0, 0.25, n);
    auto out = in;
    dsp.Process(out.data(), n);
    double maxErr = 0.0;
    for (size_t i = 0; i < in.size(); ++i) maxErr = std::max(maxErr, std::fabs(static_cast<double>(in[i]) - out[i]));
    Check(maxErr < 2e-4, "flat default is transparent (error < 2e-4)");
    auto metrics = dsp.Metrics();
    Check(metrics.framesProcessed == static_cast<uint64_t>(n), "frames processed counter");
    Check(Near(metrics.rmsDb, -15.05, 0.3), "flat RMS ~ -15 dBFS for 0.25 sine");

    p.preampDb = -6.0;
    dsp.SetParams(p);
    out = in;
    dsp.Process(out.data(), n);
    const double gainDb = 20.0 * std::log10(Rms(out, ch, 2000) / Rms(in, ch, 2000));
    Check(Near(gainDb, -6.02, 0.08), "preamp -6 dB measured");

    p.preampDb = 0.0;
    p.eqEnabled = 0;
    for (int i = 0; i < 10; ++i) p.graphicGains[i] = 6.0;
    dsp.Process(out.data(), 0); /* no-op guard */
    auto out2 = in;
    dsp.SetParams(p);
    dsp.Process(out2.data(), n);
    maxErr = 0.0;
    for (size_t i = 0; i < in.size(); ++i) maxErr = std::max(maxErr, std::fabs(static_cast<double>(in[i]) - out2[i]));
    Check(maxErr < 2e-4, "EQ disabled bypasses graphic bands");

    p.bypass = 1;
    p.preampDb = 9.0;
    auto out3 = in;
    dsp.SetParams(p);
    dsp.Process(out3.data(), n);
    maxErr = 0.0;
    for (size_t i = 0; i < in.size(); ++i) maxErr = std::max(maxErr, std::fabs(static_cast<double>(in[i]) - out3[i]));
    Check(maxErr < 2e-4, "global bypass is transparent");
}

void TestGraphicEq() {
    std::printf("[Graphic EQ]\n");
    const int sr = 48000, ch = 2, n = 9600;
    for (int bands : {10, 15, 31}) {
        AuroraDspParams p{};
        DspProcessor::DefaultParams(&p);
        p.graphicBandCount = bands;
        double freqs[AURORA_MAX_GRAPHIC_BANDS]{};
        GraphicFrequencies(bands, freqs, AURORA_MAX_GRAPHIC_BANDS);
        int idx = 0;
        for (int i = 0; i < bands; ++i)
            if (std::fabs(freqs[i] - 1000.0) < std::fabs(freqs[idx] - 1000.0)) idx = i;
        p.graphicGains[idx] = 6.0;
        DspProcessor dsp(sr, ch);
        dsp.SetParams(p);
        auto in = MakeSine(sr, ch, freqs[idx], 0.2, n);
        auto out = in;
        dsp.Process(out.data(), n);
        const double gainDb = 20.0 * std::log10(Rms(out, ch, 4000) / Rms(in, ch, 4000));
        Check(Near(gainDb, 5.0, 1.3), "graphic " + std::to_string(bands) + "-band 1 kHz boost measured " +
                                           std::to_string(gainDb).substr(0, 5) + " dB");
        Check(Near(DspProcessor::ResponseDb(p, sr, freqs[idx]), 6.0, 0.05), "response curve matches +6 dB at band");
    }

    /* Clamp check and all bands boosted remains finite. */
    AuroraDspParams p{};
    DspProcessor::DefaultParams(&p);
    for (int i = 0; i < 10; ++i) p.graphicGains[i] = 50.0;
    DspProcessor dsp(sr, ch);
    dsp.SetParams(p);
    auto out = MakeSine(sr, ch, 1000.0, 0.1, n);
    dsp.Process(out.data(), n);
    bool finite = true;
    for (float v : out) finite = finite && std::isfinite(v);
    Check(finite, "extreme band gains are clamped and finite");
}

void TestParametric() {
    std::printf("[Parametric EQ]\n");
    const int sr = 48000, ch = 2, n = 9600;
    AuroraDspParams p{};
    DspProcessor::DefaultParams(&p);
    p.graphicBandCount = 10; /* all zero */
    p.parametricEnabled = 1;
    p.parametricCount = 1;
    p.parametricFilters[0] = {AURORA_FILTER_PEAK, 1, 1000.0, 6.0, 2.0};

    DspProcessor dsp(sr, ch);
    dsp.SetParams(p);
    auto in = MakeSine(sr, ch, 1000.0, 0.2, n);
    auto out = in;
    dsp.Process(out.data(), n);
    double gainDb = 20.0 * std::log10(Rms(out, ch, 4000) / Rms(in, ch, 4000));
    Check(Near(gainDb, 6.0, 0.25), "parametric peak +6 dB at 1 kHz");
    Check(Near(DspProcessor::ResponseDb(p, sr, 1000.0), 6.0, 0.05), "analytic response +6 dB at 1 kHz");

    p.parametricFilters[0] = {AURORA_FILTER_NOTCH, 1, 1000.0, 0.0, 2.0};
    dsp.SetParams(p);
    auto notchOut = in;
    dsp.Process(notchOut.data(), n);
    gainDb = 20.0 * std::log10(std::max(1e-9, Rms(notchOut, ch, 4000) / Rms(in, ch, 4000)));
    Check(gainDb < -35.0, "parametric notch strongly attenuates 1 kHz");

    p.parametricFilters[0].enabled = 0;
    auto off = in;
    dsp.SetParams(p);
    dsp.Process(off.data(), n);
    gainDb = 20.0 * std::log10(Rms(off, ch, 4000) / Rms(in, ch, 4000));
    Check(Near(gainDb, 0.0, 0.05), "disabled parametric filter bypassed");

    p.parametricEnabled = 0;
    p.parametricFilters[0].enabled = 1;
    p.parametricFilters[0] = {AURORA_FILTER_LOW_SHELF, 1, 150.0, 6.0, 0.707};
    p.parametricCount = 2;
    p.parametricFilters[1] = {AURORA_FILTER_LOW_PASS, 1, 5000.0, 0.0, 0.707};
    Check(Near(DspProcessor::ResponseDb(p, sr, 100.0), 0.0, 0.01), "parametric disabled removes all filters");

    p.parametricEnabled = 1;
    p.parametricCount = 2;
    auto lowIn = MakeSine(sr, ch, 80.0, 0.2, n);
    auto lowOut = lowIn;
    dsp.SetParams(p);
    dsp.Process(lowOut.data(), n);
    gainDb = 20.0 * std::log10(Rms(lowOut, ch, 4000) / Rms(lowIn, ch, 4000));
    Check(gainDb > 4.5 && gainDb < 6.5, "low shelf boosts 80 Hz");
    const double hpDb = DspProcessor::ResponseDb(p, sr, 12000.0);
    Check(hpDb < -8.0, "low-pass in chain attenuates 12 kHz");
}

void TestEffects() {
    std::printf("[Effects]\n");
    const int sr = 48000, ch = 2, n = 9600;
    DspProcessor dsp(sr, ch);
    AuroraDspParams p{};
    DspProcessor::DefaultParams(&p);

    /* Bass boost */
    p.bassBoostEnabled = 1;
    p.bassBoostIntensity = 100.0;
    p.bassBoostGainDb = 6.0;
    p.bassBoostFrequencyHz = 100.0;
    dsp.SetParams(p);
    auto in = MakeSine(sr, ch, 60.0, 0.15, n);
    auto out = in;
    dsp.Process(out.data(), n);
    double gainDb = 20.0 * std::log10(Rms(out, ch, 4000) / Rms(in, ch, 4000));
    Check(gainDb > 4.5, "bass boost lifts 60 Hz");

    /* Treble enhancement */
    DspProcessor::DefaultParams(&p);
    p.trebleEnabled = 1;
    p.trebleIntensity = 100.0;
    p.trebleGainDb = 6.0;
    p.trebleFrequencyHz = 8000.0;
    dsp.SetParams(p);
    in = MakeSine(sr, ch, 12000.0, 0.1, n);
    out = in;
    dsp.Process(out.data(), n);
    gainDb = 20.0 * std::log10(Rms(out, ch, 4000) / Rms(in, ch, 4000));
    Check(gainDb > 4.0, "treble enhancement lifts 12 kHz");

    /* Compressor */
    DspProcessor::DefaultParams(&p);
    p.compressorEnabled = 1;
    p.compThresholdDb = -18.0;
    p.compRatio = 4.0;
    p.compAttackMs = 1.0;
    p.compReleaseMs = 80.0;
    p.compKneeDb = 0.0;
    dsp.RequestReset();
    dsp.SetParams(p);
    in = MakeSine(sr, ch, 1000.0, 0.5, n); /* -6 dBFS peak, -9 dBFS RMS; over threshold by 12 dB peak */
    out = in;
    dsp.Process(out.data(), n);
    const double compPeak = 20.0 * std::log10(ChannelRms(out, ch, 0, 6000) * 1.41421356);
    const double inPeak = 20.0 * std::log10(ChannelRms(in, ch, 0, 6000) * 1.41421356);
    Check(compPeak < inPeak - 4.0, "compressor reduces loud sine by > 4 dB");
    Check(compPeak > -22.0, "compressed peak stays in sane range");

    /* Limiter */
    DspProcessor::DefaultParams(&p);
    p.limiterEnabled = 1;
    p.preampDb = 9.0;
    p.limiterThresholdDb = -1.0;
    p.limiterCeilingDb = -1.0;
    p.limiterReleaseMs = 40.0;
    dsp.RequestReset();
    dsp.SetParams(p);
    in = MakeSine(sr, ch, 1000.0, 0.5, n);
    out = in;
    dsp.Process(out.data(), n);
    float peak = 0.0f;
    for (float v : out) peak = std::max(peak, std::fabs(v));
    Check(peak <= 0.892f, "limiter ceiling (-1 dBFS) is never exceeded");
    Check(peak > 0.80f, "limiter does not crush signal below ceiling");
    Check(dsp.Metrics().limiterEngaged == 1, "limiter engagement reported");
    Check(Rms(out, ch, 0) < Rms(in, ch, 0) * std::pow(10.0, 9.0 / 20.0) * 0.95, "limited output below boosted input");

    /* Stereo width 0 -> mono, width 2 -> wider side */
    DspProcessor::DefaultParams(&p);
    p.stereoEnabled = 1;
    p.stereoWidth = 0.0;
    p.stereoBalance = 0.0;
    p.stereoMonoBass = 0;
    dsp.RequestReset();
    dsp.SetParams(p);
    std::vector<float> stereo(static_cast<size_t>(n) * 2);
    for (int i = 0; i < n; ++i) {
        stereo[static_cast<size_t>(i) * 2] = static_cast<float>(0.2 * std::sin(2.0 * kPi * 440.0 * i / sr));
        stereo[static_cast<size_t>(i) * 2 + 1] = static_cast<float>(0.2 * std::sin(2.0 * kPi * 880.0 * i / sr));
    }
    auto mono = stereo;
    dsp.Process(mono.data(), n);
    double diff = 0.0;
    for (int i = 1000; i < n; ++i)
        diff = std::max(diff, std::fabs(static_cast<double>(mono[static_cast<size_t>(i) * 2]) -
                                       mono[static_cast<size_t>(i) * 2 + 1]));
    Check(diff < 0.02, "stereo width 0 collapses to mono");

    p.stereoWidth = 2.0;
    dsp.RequestReset();
    dsp.SetParams(p);
    auto wide = stereo;
    dsp.Process(wide.data(), n);
    auto sideRms = [&](const std::vector<float>& b) {
        double sum = 0.0;
        for (int i = 1000; i < n; ++i) {
            double s = 0.5 * (b[static_cast<size_t>(i) * 2] - b[static_cast<size_t>(i) * 2 + 1]);
            sum += s * s;
        }
        return std::sqrt(sum / (n - 1000));
    };
    Check(sideRms(wide) > sideRms(stereo) * 1.6, "stereo width 2 widens side signal");

    /* Balance */
    DspProcessor::DefaultParams(&p);
    p.stereoEnabled = 1;
    p.stereoBalance = -1.0; /* full left */
    dsp.RequestReset();
    dsp.SetParams(p);
    auto bal = stereo;
    dsp.Process(bal.data(), n);
    Check(ChannelRms(bal, 2, 1, 4000) < 0.001 && ChannelRms(bal, 2, 0, 4000) > 0.05, "balance -1 mutes right channel");

    /* Crossfeed */
    DspProcessor::DefaultParams(&p);
    p.crossfeedEnabled = 1;
    p.crossfeedIntensity = 100.0;
    p.crossfeedCutoffHz = 700.0;
    dsp.RequestReset();
    dsp.SetParams(p);
    std::vector<float> onlyLeft(static_cast<size_t>(n) * 2, 0.0f);
    for (int i = 0; i < n; ++i) onlyLeft[static_cast<size_t>(i) * 2] = static_cast<float>(0.3 * std::sin(2.0 * kPi * 440.0 * i / sr));
    auto crossed = onlyLeft;
    dsp.Process(crossed.data(), n);
    Check(ChannelRms(crossed, 2, 1, 4000) > 0.005, "crossfeed bleeds left signal into right channel");
    Check(ChannelRms(crossed, 2, 1, 4000) < ChannelRms(crossed, 2, 0, 4000) * 0.75, "crossfeed bleed remains subtle");

    /* Surround */
    DspProcessor::DefaultParams(&p);
    p.surroundEnabled = 1;
    p.surroundIntensity = 100.0;
    dsp.RequestReset();
    dsp.SetParams(p);
    auto surround = stereo;
    dsp.Process(surround.data(), n);
    Check(sideRms(surround) > sideRms(stereo) * 1.3, "surround virtualizer widens stereo side image");

    /* Loudness normalization */
    DspProcessor::DefaultParams(&p);
    p.loudnessEnabled = 1;
    p.loudnessTargetDb = -18.0;
    p.loudnessSmoothingMs = 80.0;
    dsp.RequestReset();
    dsp.SetParams(p);
    in = MakeSine(sr, ch, 1000.0, 0.035, n * 2);
    out = in;
    dsp.Process(out.data(), n * 2);
    const double rmsDb = 20.0 * std::log10(std::max(1e-9, Rms(out, ch, n)));
    Check(Near(rmsDb, -18.0, 1.0), "RMS loudness gain targets -18 dBFS (measured " + std::to_string(rmsDb).substr(0, 5) + ")");
    Check(Rms(out, ch, n) > Rms(in, ch, n) * 2.0, "loudness gain raises quiet signal");
}

void TestRobustness() {
    std::printf("[Robustness / formats]\n");
    for (int sr : {44100, 48000, 88200, 96000, 176400, 192000}) {
        for (int ch : {1, 2, 6, 8}) {
            DspProcessor dsp(sr, ch);
            AuroraDspParams p{};
            DspProcessor::DefaultParams(&p);
            p.graphicGains[5] = 6.0;
            p.parametricCount = 3;
            p.parametricFilters[0] = {AURORA_FILTER_PEAK, 1, 250.0, -3.0, 1.0};
            p.parametricFilters[1] = {AURORA_FILTER_HIGH_SHELF, 1, 6000.0, 2.0, 0.707};
            p.parametricFilters[2] = {AURORA_FILTER_LOW_PASS, 1, 15000.0, 0.0, 0.707};
            p.compressorEnabled = 1;
            p.limiterEnabled = 1;
            p.stereoEnabled = 1;
            p.stereoWidth = 1.4;
            p.crossfeedEnabled = 1;
            p.surroundEnabled = 1;
            p.loudnessEnabled = 1;
            dsp.SetParams(p);
            const int frames = 2048;
            auto buf = MakeSine(sr, ch, 1000.0, 0.3, frames);
            dsp.Process(buf.data(), 17);
            dsp.Process(buf.data() + 17 * ch, frames - 17);
            bool ok = true;
            for (float v : buf) ok = ok && std::isfinite(v) && std::fabs(v) <= 1.0f;
            Check(ok, "all-effects chain finite at " + std::to_string(sr) + " Hz / " + std::to_string(ch) + " ch");
        }
    }

    const int sr = 48000, ch = 2;
    DspProcessor dsp(sr, ch);
    AuroraDspParams p{};
    DspProcessor::DefaultParams(&p);
    p.graphicGains[5] = 9.0;
    p.parametricCount = 2;
    p.parametricFilters[0] = {AURORA_FILTER_PEAK, 1, 2000.0, 6.0, 3.0};
    p.parametricFilters[1] = {AURORA_FILTER_HIGH_SHELF, 1, 5000.0, 6.0, 0.707};
    p.limiterEnabled = 1;
    p.limiterThresholdDb = -1.0;
    p.limiterCeilingDb = -1.0;
    dsp.SetParams(p);

    std::vector<float> bad(2048 * 2, 0.25f);
    bad[0] = std::numeric_limits<float>::quiet_NaN();
    bad[1] = std::numeric_limits<float>::infinity();
    bad[2] = -std::numeric_limits<float>::infinity();
    bad[3] = 1e30f;
    dsp.Process(bad.data(), 2048);
    bool finite = true;
    for (float v : bad) finite = finite && std::isfinite(v) && std::fabs(v) <= 1.0f;
    Check(finite, "NaN / Inf / huge values sanitized and finite");
    Check(dsp.Metrics().nonFiniteSamples >= 3, "non-finite sample counter incremented");

    std::vector<float> impulse(4096 * 2, 0.0f);
    impulse[0] = 1.0f;
    impulse[1] = 1.0f;
    dsp.Process(impulse.data(), 4096);
    finite = true;
    double tail = 0.0;
    for (size_t i = 0; i < impulse.size(); ++i) {
        finite = finite && std::isfinite(impulse[i]) && std::fabs(impulse[i]) <= 1.0f;
        if (i > 3000) tail = std::max(tail, std::fabs(static_cast<double>(impulse[i])));
    }
    Check(finite, "impulse response is finite and bounded");
    Check(tail < 1e-4, "impulse response decays (no runaway instability)");

    /* Buffer split consistency: processing in chunks must not depend on block size. */
    DspProcessor a(sr, ch), b(sr, ch);
    a.SetParams(p);
    b.SetParams(p);
    auto x = MakeSine(sr, ch, 440.0, 0.2, 4800);
    auto x1 = x;
    auto x2 = x;
    a.Process(x1.data(), 4800);
    for (int off = 0; off < 4800; off += 137) {
        int n = std::min(137, 4800 - off);
        b.Process(x2.data() + static_cast<size_t>(off) * ch, n);
    }
    double maxDiff = 0.0;
    for (size_t i = 0; i < x1.size(); ++i) maxDiff = std::max(maxDiff, std::fabs(static_cast<double>(x1[i]) - x2[i]));
    Check(maxDiff < 1e-5, "processing is block-size invariant");
}

void TestAnalyzer() {
    std::printf("[Spectrum analyzer]\n");
    const int sr = 48000, ch = 2, n = 8192;
    /* Heap allocated: each SpectrumAnalyzer embeds ~360 KB of FFT/window buffers. */
    auto analyzer = std::make_unique<SpectrumAnalyzer>();
    analyzer->Configure(sr, 2048, AURORA_ANALYZER_BINS);
    auto sine = MakeSine(sr, ch, 1000.0, 0.5, n);
    analyzer->Push(sine.data(), n, ch);
    AuroraAnalysis a{};
    analyzer->GetSnapshot(&a);
    Check(a.sampleRate == static_cast<uint32_t>(sr) && a.fftSize == 2048, "snapshot reports sample rate / FFT size");
    Check(a.signalActive == 1, "signal active for 0.5 amplitude sine");
    Check(Near(a.rmsDb, -9.03, 1.0), "analyzer RMS ~ -9 dBFS for 0.5 sine");
    int peakBin = 0;
    for (int i = 1; i < AURORA_ANALYZER_BINS; ++i)
        if (a.binsDb[i] > a.binsDb[peakBin]) peakBin = i;
    const double ratio = static_cast<double>(peakBin + 0.5) / AURORA_ANALYZER_BINS;
    const double peakFreq = 20.0 * std::pow(1000.0, ratio);
    Check(peakFreq > 750.0 && peakFreq < 1350.0, "1 kHz peak lands in expected log band (" + std::to_string(peakFreq).substr(0, 6) + " Hz)");
    Check(a.binsDb[peakBin] > -15.0f, "peak bin magnitude sane");

    auto silence = std::make_unique<SpectrumAnalyzer>();
    silence->Configure(sr, 1024, AURORA_ANALYZER_BINS);
    std::vector<float> zeros(4096 * 2, 0.0f);
    silence->Push(zeros.data(), 4096, 2);
    AuroraAnalysis s{};
    silence->GetSnapshot(&s);
    Check(s.signalActive == 0, "silence sets signalActive = 0");
    bool floor = true;
    for (float v : s.binsDb) floor = floor && v <= -95.0f;
    Check(floor, "silence keeps all spectrum bins at floor");

    for (int fft : {1024, 2048, 4096, 8192}) {
        auto an = std::make_unique<SpectrumAnalyzer>();
        an->Configure(sr, fft, AURORA_ANALYZER_BINS);
        auto s2 = MakeSine(sr, ch, 4000.0, 0.4, 16384);
        an->Push(s2.data(), 16384, ch);
        AuroraAnalysis r{};
        an->GetSnapshot(&r);
        Check(r.fftSize == static_cast<uint32_t>(fft) && r.signalActive == 1, "FFT size " + std::to_string(fft) + " works");
    }
}

} // namespace

int main() {
    std::printf("AURORA AUDIO native DSP tests\n");
    TestGraphicFrequencies();
    TestBiquadMath();
    TestFlatAndPreamp();
    TestGraphicEq();
    TestParametric();
    TestEffects();
    TestRobustness();
    TestAnalyzer();
    std::printf("\n%d checks, %d failures\n", g_checks, g_failures);
    return g_failures == 0 ? 0 : 1;
}
