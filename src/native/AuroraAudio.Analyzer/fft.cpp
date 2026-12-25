#include "fft.h"

#include <cmath>

namespace aurora {

namespace {
constexpr double kTwoPi = 6.283185307179586476925286766559;
}

Fft::Fft() = default;

bool Fft::Configure(int size) {
    if (size < 16 || size > kMaxSize || (size & (size - 1)) != 0) return false;
    size_ = size;
    levels_ = 0;
    while ((1 << levels_) < size_) ++levels_;

    for (int i = 0; i < size_; ++i) {
        int x = i;
        int r = 0;
        for (int b = 0; b < levels_; ++b) {
            r = (r << 1) | (x & 1);
            x >>= 1;
        }
        rev_[i] = r;
    }
    for (int i = 0; i < size_ / 2; ++i) {
        const double angle = -kTwoPi * static_cast<double>(i) / static_cast<double>(size_);
        cos_[i] = std::cos(angle);
        sin_[i] = std::sin(angle);
    }
    return true;
}

void Fft::Forward(double* re, double* im) {
    if (size_ == 0 || !re || !im) return;

    for (int i = 0; i < size_; ++i) {
        const int j = rev_[i];
        if (j > i) {
            const double tr = re[i];
            const double ti = im[i];
            re[i] = re[j];
            im[i] = im[j];
            re[j] = tr;
            im[j] = ti;
        }
    }

    for (int len = 2; len <= size_; len <<= 1) {
        const int half = len >> 1;
        const int step = size_ / len;
        for (int i = 0; i < size_; i += len) {
            for (int k = 0; k < half; ++k) {
                const int tw = k * step;
                const double wr = cos_[tw];
                const double wi = sin_[tw];
                const int a = i + k;
                const int b = a + half;
                const double vr = re[b] * wr - im[b] * wi;
                const double vi = re[b] * wi + im[b] * wr;
                re[b] = re[a] - vr;
                im[b] = im[a] - vi;
                re[a] += vr;
                im[a] += vi;
            }
        }
    }
}

} // namespace aurora
