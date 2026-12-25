#pragma once

#include <cstdint>

namespace aurora {

/* Fixed-capacity radix-2 FFT. No allocation happens after Configure(). */
class Fft {
public:
    static constexpr int kMaxSize = 8192;

    Fft();

    bool Configure(int size); /* power of two, 16..8192 */
    void Forward(double* re, double* im);

    int Size() const { return size_; }

private:
    int size_ = 0;
    int levels_ = 0;
    int rev_[kMaxSize]{};
    double cos_[kMaxSize / 2]{};
    double sin_[kMaxSize / 2]{};
};

} // namespace aurora
