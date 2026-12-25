#include "biquad.h"

#include <algorithm>
#include <cmath>

namespace aurora {

namespace {

const double kGraphic10[10] = {32.0, 64.0, 125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0, 8000.0, 16000.0};
const double kGraphic15[15] = {25.0, 40.0, 63.0, 100.0, 160.0, 250.0, 400.0, 630.0, 1000.0,
                               1600.0, 2500.0, 4000.0, 6300.0, 10000.0, 16000.0};
const double kGraphic31[31] = {20.0, 25.0, 31.5, 40.0, 50.0, 63.0, 80.0, 100.0, 125.0, 160.0, 200.0,
                               250.0, 315.0, 400.0, 500.0, 630.0, 800.0, 1000.0, 1250.0, 1600.0,
                               2000.0, 2500.0, 3150.0, 4000.0, 5000.0, 6300.0, 8000.0, 10000.0,
                               12500.0, 16000.0, 20000.0};

BiquadCoeffs Normalize(double b0, double b1, double b2, double a0, double a1, double a2) {
    BiquadCoeffs c;
    if (!std::isfinite(a0) || std::fabs(a0) < 1e-15) return c;
    c.b0 = b0 / a0;
    c.b1 = b1 / a0;
    c.b2 = b2 / a0;
    c.a1 = a1 / a0;
    c.a2 = a2 / a0;
    return IsFiniteBiquad(c) ? c : BiquadCoeffs{};
}

} // namespace

BiquadCoeffs DesignBiquad(int type, double frequencyHz, double gainDb, double q, int sampleRate) {
    if (sampleRate <= 0 || !std::isfinite(frequencyHz) || !std::isfinite(gainDb) || !std::isfinite(q)) {
        return BiquadCoeffs{};
    }
    const double nyquist = static_cast<double>(sampleRate) * 0.5;
    const double f = std::clamp(frequencyHz, 10.0, std::max(10.0, nyquist * 0.98));
    const double qq = std::clamp(q, 0.1, 30.0);
    const double dB = std::clamp(gainDb, -36.0, 36.0);

    const double A = std::pow(10.0, dB / 40.0);
    const double w0 = 2.0 * kPi * f / static_cast<double>(sampleRate);
    const double cs = std::cos(w0);
    const double sn = std::sin(w0);
    const double alpha = sn / (2.0 * qq);
    const double sqrtA = std::sqrt(A);
    const double twoSqrtAAlpha = 2.0 * sqrtA * alpha;

    switch (type) {
    case AURORA_FILTER_LOW_SHELF: {
        const double b0 = A * ((A + 1.0) - (A - 1.0) * cs + twoSqrtAAlpha);
        const double b1 = 2.0 * A * ((A - 1.0) - (A + 1.0) * cs);
        const double b2 = A * ((A + 1.0) - (A - 1.0) * cs - twoSqrtAAlpha);
        const double a0 = (A + 1.0) + (A - 1.0) * cs + twoSqrtAAlpha;
        const double a1 = -2.0 * ((A - 1.0) + (A + 1.0) * cs);
        const double a2 = (A + 1.0) + (A - 1.0) * cs - twoSqrtAAlpha;
        return Normalize(b0, b1, b2, a0, a1, a2);
    }
    case AURORA_FILTER_HIGH_SHELF: {
        const double b0 = A * ((A + 1.0) + (A - 1.0) * cs + twoSqrtAAlpha);
        const double b1 = -2.0 * A * ((A - 1.0) + (A + 1.0) * cs);
        const double b2 = A * ((A + 1.0) + (A - 1.0) * cs - twoSqrtAAlpha);
        const double a0 = (A + 1.0) - (A - 1.0) * cs + twoSqrtAAlpha;
        const double a1 = 2.0 * ((A - 1.0) - (A + 1.0) * cs);
        const double a2 = (A + 1.0) - (A - 1.0) * cs - twoSqrtAAlpha;
        return Normalize(b0, b1, b2, a0, a1, a2);
    }
    case AURORA_FILTER_LOW_PASS:
        return Normalize((1.0 - cs) * 0.5, 1.0 - cs, (1.0 - cs) * 0.5, 1.0 + alpha, -2.0 * cs, 1.0 - alpha);
    case AURORA_FILTER_HIGH_PASS:
        return Normalize((1.0 + cs) * 0.5, -(1.0 + cs), (1.0 + cs) * 0.5, 1.0 + alpha, -2.0 * cs, 1.0 - alpha);
    case AURORA_FILTER_NOTCH:
        return Normalize(1.0, -2.0 * cs, 1.0, 1.0 + alpha, -2.0 * cs, 1.0 - alpha);
    case AURORA_FILTER_BAND_PASS:
        return Normalize(alpha, 0.0, -alpha, 1.0 + alpha, -2.0 * cs, 1.0 - alpha);
    case AURORA_FILTER_PEAK:
    default:
        return Normalize(1.0 + alpha * A, -2.0 * cs, 1.0 - alpha * A, 1.0 + alpha / A, -2.0 * cs,
                         1.0 - alpha / A);
    }
}

double BiquadResponseDb(const BiquadCoeffs& c, double frequencyHz, int sampleRate) {
    if (sampleRate <= 0) return 0.0;
    const double w = 2.0 * kPi * frequencyHz / static_cast<double>(sampleRate);
    const double c1 = std::cos(w);
    const double s1 = -std::sin(w);
    const double c2 = std::cos(2.0 * w);
    const double s2 = -std::sin(2.0 * w);

    const double numRe = c.b0 + c.b1 * c1 + c.b2 * c2;
    const double numIm = c.b1 * s1 + c.b2 * s2;
    const double denRe = 1.0 + c.a1 * c1 + c.a2 * c2;
    const double denIm = c.a1 * s1 + c.a2 * s2;
    const double num2 = numRe * numRe + numIm * numIm;
    const double den2 = denRe * denRe + denIm * denIm;
    if (!std::isfinite(num2) || !std::isfinite(den2) || den2 < 1e-24) return -120.0;
    return 10.0 * std::log10(std::max(num2, 1e-24) / den2);
}

int GraphicFrequencies(int bandCount, double* out, int maxCount) {
    const double* src = nullptr;
    int count = 0;
    if (bandCount == 10) {
        src = kGraphic10;
        count = 10;
    } else if (bandCount == 15) {
        src = kGraphic15;
        count = 15;
    } else if (bandCount == 31) {
        src = kGraphic31;
        count = 31;
    } else {
        return 0;
    }
    if (!out || maxCount <= 0) return 0;
    const int n = std::min(count, maxCount);
    for (int i = 0; i < n; ++i) out[i] = src[i];
    return n;
}

double GraphicBandQ(int bandCount) {
    if (bandCount == 31) return 4.318;
    return 1.41;
}

} // namespace aurora
