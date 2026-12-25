#pragma once

#include "../common/aurora_api.h"

#include <cmath>
#include <cstdint>

namespace aurora {

struct BiquadCoeffs {
    double b0 = 1.0;
    double b1 = 0.0;
    double b2 = 0.0;
    double a1 = 0.0;
    double a2 = 0.0;
};

struct BiquadState {
    double z1 = 0.0;
    double z2 = 0.0;
};

constexpr double kPi = 3.14159265358979323846;

/* Compute normalized RBJ cookbook coefficients. Invalid parameters fall back to pass-through. */
BiquadCoeffs DesignBiquad(int type, double frequencyHz, double gainDb, double q, int sampleRate);

/* Complex frequency response magnitude in dB at frequencyHz. */
double BiquadResponseDb(const BiquadCoeffs& c, double frequencyHz, int sampleRate);

inline double ProcessBiquad(const BiquadCoeffs& c, BiquadState& s, double x) {
    const double y = c.b0 * x + s.z1;
    s.z1 = c.b1 * x - c.a1 * y + s.z2;
    s.z2 = c.b2 * x - c.a2 * y;
    return y;
}

inline bool IsFiniteBiquad(const BiquadCoeffs& c) {
    return std::isfinite(c.b0) && std::isfinite(c.b1) && std::isfinite(c.b2) &&
           std::isfinite(c.a1) && std::isfinite(c.a2);
}

/* Standard graphic EQ centre frequencies. Returns number of bands written (0 for invalid count). */
int GraphicFrequencies(int bandCount, double* out, int maxCount);
double GraphicBandQ(int bandCount);

} // namespace aurora
