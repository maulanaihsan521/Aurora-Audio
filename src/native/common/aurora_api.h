#ifndef AURORA_API_H
#define AURORA_API_H

/*
 * AURORA AUDIO PROFESSIONAL - Stable C ABI (version 1)
 *
 * This header is shared by the C++ native modules and mirrored, field for field,
 * by src/desktop/AuroraAudio.Core/Native/AuroraNativeTypes.cs.
 * All structs are plain-old-data; strings are UTF-8 unless explicitly wchar_t.
 * Buffers are owned by the caller unless a function documents otherwise.
 */

#include <stdint.h>

#ifdef _WIN32
#  ifdef AURORA_NATIVE_EXPORTS
#    define AURORA_API __declspec(dllexport)
#  else
#    define AURORA_API __declspec(dllimport)
#  endif
#  define AURORA_CALL __cdecl
#else
#  define AURORA_API
#  define AURORA_CALL
#endif

#ifdef __cplusplus
extern "C" {
#endif

#define AURORA_ABI_VERSION 1
#define AURORA_MAX_FILTERS 16
#define AURORA_MAX_GRAPHIC_BANDS 31
#define AURORA_MAX_CHANNELS 16
#define AURORA_ANALYZER_BINS 64
#define AURORA_FFT_MAX 8192
#define AURORA_DEVICE_JSON_MAX 65536

enum AuroraFilterType {
    AURORA_FILTER_PEAK = 0,
    AURORA_FILTER_LOW_SHELF = 1,
    AURORA_FILTER_HIGH_SHELF = 2,
    AURORA_FILTER_LOW_PASS = 3,
    AURORA_FILTER_HIGH_PASS = 4,
    AURORA_FILTER_NOTCH = 5,
    AURORA_FILTER_BAND_PASS = 6
};

typedef struct AuroraFilter {
    int32_t type;
    int32_t enabled;
    double frequencyHz;
    double gainDb;
    double q;
} AuroraFilter;

/*
 * Complete DSP parameter snapshot. Zero-initialise with aurora_dsp_default_params
 * instead of memset(0) so neutral defaults (EQ on, limiter, etc.) are used.
 */
typedef struct AuroraDspParams {
    int32_t eqEnabled;
    int32_t bypass;
    double preampDb;
    int32_t graphicBandCount; /* 10, 15 or 31 */
    double graphicGains[AURORA_MAX_GRAPHIC_BANDS];

    int32_t parametricEnabled;
    int32_t parametricCount;
    AuroraFilter parametricFilters[AURORA_MAX_FILTERS];

    int32_t headphoneEnabled;
    double headphonePreampDb;
    int32_t headphoneCount;
    AuroraFilter headphoneFilters[AURORA_MAX_FILTERS];

    /* Tone / effects */
    int32_t bassBoostEnabled;
    double bassBoostIntensity;   /* 0..100 */
    double bassBoostFrequencyHz; /* 40..250 */
    double bassBoostGainDb;      /* 0..12 */

    int32_t trebleEnabled;
    double trebleIntensity;      /* 0..100 */
    double trebleFrequencyHz;    /* 2000..14000 */
    double trebleGainDb;         /* 0..12 */

    int32_t compressorEnabled;
    double compThresholdDb; /* -60..0 */
    double compRatio;       /* 1..20 */
    double compAttackMs;    /* 0.1..200 */
    double compReleaseMs;   /* 5..2000 */
    double compMakeupDb;    /* 0..24 */
    double compKneeDb;      /* 0..24 */

    int32_t limiterEnabled;
    double limiterThresholdDb; /* -24..0, clamped <= ceiling */
    double limiterCeilingDb;   /* -12..0 */
    double limiterReleaseMs;   /* 5..1000 */

    int32_t stereoEnabled;
    double stereoWidth;   /* 0..2 */
    double stereoBalance; /* -1..1 */
    int32_t stereoMonoBass; /* 0/1: collapse low frequencies to mono */

    int32_t crossfeedEnabled;
    double crossfeedIntensity; /* 0..100 */
    double crossfeedCutoffHz;  /* 300..2000 */

    int32_t surroundEnabled;
    double surroundIntensity; /* 0..100; M/S virtualizer, not multichannel */

    int32_t loudnessEnabled;
    double loudnessTargetDb;    /* -30..-6 dBFS RMS (not LUFS) */
    double loudnessSmoothingMs; /* 50..2000 */
} AuroraDspParams;

typedef struct AuroraDspMetrics {
    float peakDb;
    float rmsDb;
    uint32_t limiterEngaged;
    uint32_t graphRevision;
    uint64_t framesProcessed;
    uint64_t clippedSamples;
    uint64_t nonFiniteSamples;
} AuroraDspMetrics;

typedef struct AuroraAnalysis {
    uint32_t sequence;
    uint32_t sampleRate;
    uint32_t fftSize;
    uint32_t signalActive;
    float binsDb[AURORA_ANALYZER_BINS];
    float peakDb;
    float rmsDb;
    float lowFrequencyHz;
    float highFrequencyHz;
    uint64_t framesSeen;
} AuroraAnalysis;

typedef struct AuroraEngineInfo {
    int32_t running;
    int32_t lastError; /* HRESULT-style; 0 = ok */
    int32_t sampleRate;
    int32_t channels;
    int32_t bitsPerSample;
    int32_t isFloat;
    int32_t fftSize;
    double streamLatencyMs;
    double defaultPeriodMs;
    double minPeriodMs;
    uint64_t framesProcessed;
    char deviceName[256];
} AuroraEngineInfo;

/* Device notification event types (mirrors Core Audio IMMNotificationClient). */
enum AuroraDeviceEventType {
    AURORA_DEVICE_EVENT_ADDED = 0,
    AURORA_DEVICE_EVENT_REMOVED = 1,
    AURORA_DEVICE_EVENT_STATE_CHANGED = 2,
    AURORA_DEVICE_EVENT_DEFAULT_CHANGED = 3,
    AURORA_DEVICE_EVENT_PROPERTY_CHANGED = 4
};

/* flow: 0 = render, 1 = capture.  Callback runs on a Core Audio / MTA thread. */
typedef void (AURORA_CALL *AuroraDeviceEventCallback)(int32_t eventType, int32_t flow,
                                                      const char* deviceIdUtf8, void* userData);

/* ---------------- Library ---------------- */
AURORA_API uint32_t AURORA_CALL aurora_abi_version(void);
AURORA_API const char* AURORA_CALL aurora_version_string(void);
AURORA_API int32_t AURORA_CALL aurora_selftest(void);

/* ---------------- DSP ---------------- */
AURORA_API void AURORA_CALL aurora_dsp_default_params(AuroraDspParams* out);
AURORA_API void* AURORA_CALL aurora_dsp_create(int32_t sampleRate, int32_t channels);
AURORA_API void AURORA_CALL aurora_dsp_destroy(void* handle);
AURORA_API int32_t AURORA_CALL aurora_dsp_set_params(void* handle, const AuroraDspParams* params);
AURORA_API void AURORA_CALL aurora_dsp_process(void* handle, float* interleaved, int32_t frames);
AURORA_API void AURORA_CALL aurora_dsp_reset(void* handle);
AURORA_API int32_t AURORA_CALL aurora_dsp_get_metrics(void* handle, AuroraDspMetrics* out);
AURORA_API int32_t AURORA_CALL aurora_dsp_response_db(const AuroraDspParams* params, int32_t sampleRate,
                                                       double frequencyHz, double* outDb);
AURORA_API int32_t AURORA_CALL aurora_dsp_graphic_frequencies(int32_t bandCount, double* outFreqs,
                                                               int32_t maxCount);
AURORA_API int32_t AURORA_CALL aurora_dsp_band_q(int32_t bandCount);
AURORA_API int32_t AURORA_CALL aurora_dsp_params_size(void);
AURORA_API int32_t AURORA_CALL aurora_dsp_filter_size(void);

/* ---------------- Loopback monitor / analyzer engine ---------------- */
AURORA_API void* AURORA_CALL aurora_engine_create(void);
AURORA_API void AURORA_CALL aurora_engine_destroy(void* handle);
AURORA_API int32_t AURORA_CALL aurora_engine_start(void* handle);
AURORA_API void AURORA_CALL aurora_engine_stop(void* handle);
AURORA_API int32_t AURORA_CALL aurora_engine_is_running(void* handle);
AURORA_API int32_t AURORA_CALL aurora_engine_set_params(void* handle, const AuroraDspParams* params);
AURORA_API int32_t AURORA_CALL aurora_engine_set_fft_size(void* handle, int32_t fftSize);
AURORA_API int32_t AURORA_CALL aurora_engine_get_info(void* handle, AuroraEngineInfo* out);
AURORA_API int32_t AURORA_CALL aurora_engine_get_analysis(void* handle, AuroraAnalysis* out);
AURORA_API int32_t AURORA_CALL aurora_engine_get_metrics(void* handle, AuroraDspMetrics* out);
AURORA_API void AURORA_CALL aurora_engine_reset_peak(void* handle);

/* ---------------- Core Audio device detection ---------------- */
AURORA_API void* AURORA_CALL aurora_devices_create(void);
AURORA_API void AURORA_CALL aurora_devices_destroy(void* handle);
AURORA_API int32_t AURORA_CALL aurora_devices_set_callback(void* handle,
                                                           AuroraDeviceEventCallback callback,
                                                           void* userData);
AURORA_API int32_t AURORA_CALL aurora_devices_get_json(void* handle, char* buffer, int32_t bufferSize);
AURORA_API int32_t AURORA_CALL aurora_devices_refresh(void* handle);

/* ---------------- Shared parameter block used by the APO ---------------- */
AURORA_API int32_t AURORA_CALL aurora_shared_open(void);
AURORA_API void AURORA_CALL aurora_shared_close(void);
AURORA_API int32_t AURORA_CALL aurora_shared_publish(const AuroraDspParams* params);

#ifdef __cplusplus
}
#endif

#endif /* AURORA_API_H */
