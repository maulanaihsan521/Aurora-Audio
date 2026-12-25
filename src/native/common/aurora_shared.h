#ifndef AURORA_SHARED_H
#define AURORA_SHARED_H

/*
 * Cross-process parameter exchange between the Aurora desktop app and the APO
 * running inside audiodg.exe.  The shared block only contains a sequence counter
 * and a POD parameter snapshot; readers never block and never allocate.
 */

#include "aurora_api.h"
#include <windows.h>
#include <string>

namespace aurora {

constexpr wchar_t kSharedParamsName[] = L"Local\\AuroraAudio.SharedParams.v1";

/*
 * Nama mapping yang dipakai bersama oleh bridge aplikasi dan APO. Default-nya
 * kSharedParamsName; environment AURORA_SHARED_PARAMS_NAME hanya untuk tes
 * (nama unik agar tes tidak membaca/menimpa blok aplikasi yang sedang berjalan).
 */
inline std::wstring SharedParamsMappingName() {
    wchar_t buffer[256];
    const DWORD length = GetEnvironmentVariableW(L"AURORA_SHARED_PARAMS_NAME", buffer, 256);
    if (length > 0 && length < 256) return std::wstring(buffer, length);
    return std::wstring(kSharedParamsName);
}
constexpr DWORD kSharedParamsMagic = 0x41555231u; /* 'AUR1' */
constexpr LONG kSharedParamsVersion = 1;

struct SharedParamsBlock {
    volatile LONG sequence; /* even = stable, odd = writer active */
    DWORD magic;
    LONG version;
    AuroraDspParams params;
};

inline bool SharedParamsValid(const SharedParamsBlock* block) {
    return block != nullptr && block->magic == kSharedParamsMagic && block->version == kSharedParamsVersion;
}

/* Writer: publish a full parameter snapshot using a seqlock. */
inline void SharedParamsWrite(SharedParamsBlock* block, const AuroraDspParams& params) {
    if (!block) return;
    const LONG seq = block->sequence;
    InterlockedExchange(&block->sequence, seq + 1); /* odd */
    MemoryBarrier();
    block->params = params;
    MemoryBarrier();
    InterlockedExchange(&block->sequence, seq + 2); /* even */
}

/* Reader: non-blocking snapshot. Returns false when no stable snapshot was read. */
inline bool SharedParamsRead(const SharedParamsBlock* block, AuroraDspParams* out) {
    if (!block || !out || !SharedParamsValid(block)) return false;
    for (int attempt = 0; attempt < 4; ++attempt) {
        const LONG s1 = block->sequence;
        if (s1 & 1) continue;
        MemoryBarrier();
        const AuroraDspParams copy = block->params;
        MemoryBarrier();
        const LONG s2 = block->sequence;
        if (s1 == s2) {
            *out = copy;
            return true;
        }
    }
    return false;
}

} // namespace aurora

#endif
