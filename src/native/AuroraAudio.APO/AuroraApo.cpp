#include "AuroraApo.h"

#include <audioclient.h>
#include <cstring>

/* {7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01} */
extern "C" const CLSID CLSID_AuroraApo = {0x7c2e9c4b, 0x6a1f, 0x4e77, {0x9b, 0x1e, 0x5b, 0x6d, 0x1a, 0x9f, 0x0a, 0x01}};

namespace aurora {
extern std::atomic<LONG> g_apoObjectCount;

namespace {
constexpr UINT32 kMaxFramesGuard = 1u << 20; /* sanity guard for u32ValidFrameCount */
}

AuroraApo::AuroraApo() = default;

AuroraApo::~AuroraApo() { CloseSharedBlock(); }

HRESULT AuroraApo::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    *ppv = nullptr;
    if (riid == __uuidof(IUnknown)) {
        *ppv = static_cast<IUnknown*>(static_cast<IAudioProcessingObject*>(this));
    } else if (riid == __uuidof(IAudioProcessingObject)) {
        *ppv = static_cast<IAudioProcessingObject*>(this);
    } else if (riid == __uuidof(IAudioProcessingObjectConfiguration)) {
        *ppv = static_cast<IAudioProcessingObjectConfiguration*>(this);
    } else if (riid == __uuidof(IAudioProcessingObjectRT)) {
        *ppv = static_cast<IAudioProcessingObjectRT*>(this);
    } else if (riid == __uuidof(IAudioSystemEffects)) {
        *ppv = static_cast<IAudioSystemEffects*>(static_cast<IAudioSystemEffects2*>(this));
    } else if (riid == __uuidof(IAudioSystemEffects2)) {
        *ppv = static_cast<IAudioSystemEffects2*>(this);
    } else {
        return E_NOINTERFACE;
    }
    AddRef();
    return S_OK;
}

ULONG AuroraApo::AddRef() { return static_cast<ULONG>(refCount_.fetch_add(1, std::memory_order_relaxed) + 1); }

ULONG AuroraApo::Release() {
    const ULONG count = static_cast<ULONG>(refCount_.fetch_sub(1, std::memory_order_acq_rel) - 1);
    if (count == 0) {
        g_apoObjectCount.fetch_sub(1, std::memory_order_acq_rel);
        delete this;
    }
    return count;
}

HRESULT AuroraApo::Reset() {
    std::lock_guard<std::mutex> lock(lockMutex_);
    if (processor_) processor_->RequestReset();
    return S_OK;
}

HRESULT AuroraApo::GetLatency(HNSTIME* pTime) {
    if (!pTime) return E_POINTER;
    *pTime = 0; /* zero look-ahead; EQ/filter latency is negligible sample delays only when crossfeed is on */
    return S_OK;
}

HRESULT AuroraApo::GetRegistrationProperties(APO_REG_PROPERTIES** ppRegProps) {
    if (!ppRegProps) return E_POINTER;
    *ppRegProps = nullptr;

    constexpr UINT32 kInterfaceCount = 5;
    const SIZE_T bytes = sizeof(APO_REG_PROPERTIES) + sizeof(IID) * (kInterfaceCount - 1);
    auto* props = static_cast<APO_REG_PROPERTIES*>(CoTaskMemAlloc(bytes));
    if (!props) return E_OUTOFMEMORY;
    std::memset(props, 0, bytes);

    props->clsid = CLSID_AuroraApo;
    props->Flags = static_cast<APO_FLAG>(APO_FLAG_FRAMESPERSECOND_MUST_MATCH | APO_FLAG_BITSPERSAMPLE_MUST_MATCH |
                                         APO_FLAG_SAMPLESPERFRAME_MUST_MATCH);
    wcscpy_s(props->szFriendlyName, L"AURORA AUDIO Professional EQ");
    wcscpy_s(props->szCopyrightInfo, L"Copyright (c) 2026 AURORA AUDIO. All rights reserved.");
    props->u32MajorVersion = 1;
    props->u32MinorVersion = 0;
    props->u32MinInputConnections = 1;
    props->u32MaxInputConnections = 1;
    props->u32MinOutputConnections = 1;
    props->u32MaxOutputConnections = 1;
    props->u32MaxInstances = 1;
    props->u32NumAPOInterfaces = kInterfaceCount;
    props->iidAPOInterfaceList[0] = __uuidof(IAudioProcessingObject);
    props->iidAPOInterfaceList[1] = __uuidof(IAudioProcessingObjectConfiguration);
    props->iidAPOInterfaceList[2] = __uuidof(IAudioProcessingObjectRT);
    props->iidAPOInterfaceList[3] = __uuidof(IAudioSystemEffects);
    props->iidAPOInterfaceList[4] = __uuidof(IAudioSystemEffects2);

    *ppRegProps = props;
    return S_OK;
}

HRESULT AuroraApo::Initialize(UINT32 cbDataSize, BYTE* pbyData) {
    if (cbDataSize == 0) return S_OK;
    if (!pbyData || cbDataSize < sizeof(APOInitBaseStruct)) return E_INVALIDARG;
    const auto* base = reinterpret_cast<const APOInitBaseStruct*>(pbyData);
    if (base->cbSize < sizeof(APOInitBaseStruct) || base->cbSize > cbDataSize) return E_INVALIDARG;
    return S_OK;
}

bool AuroraApo::GetMediaFormat(IAudioMediaType* mediaType, const WAVEFORMATEX** outFormat) {
    if (!mediaType || !outFormat) return false;
    *outFormat = mediaType->GetAudioFormat();
    return *outFormat != nullptr;
}

bool AuroraApo::IsSupportedFormat(const WAVEFORMATEX* wf) {
    if (!wf) return false;
    if (wf->nChannels < 1 || wf->nChannels > AURORA_MAX_CHANNELS) return false;
    if (wf->nSamplesPerSec < 8000 || wf->nSamplesPerSec > 384000) return false;
    if (wf->wBitsPerSample != 32) return false;

    bool isFloat = false;
    if (wf->wFormatTag == WAVE_FORMAT_IEEE_FLOAT) {
        isFloat = true;
    } else if (wf->wFormatTag == WAVE_FORMAT_EXTENSIBLE && wf->cbSize >= 22) {
        const auto* ext = reinterpret_cast<const WAVEFORMATEXTENSIBLE*>(wf);
        isFloat = IsEqualGUID(ext->SubFormat, KSDATAFORMAT_SUBTYPE_IEEE_FLOAT) != 0;
    }
    if (!isFloat) return false;
    if (wf->nBlockAlign != wf->nChannels * sizeof(float)) return false;
    if (wf->nAvgBytesPerSec != wf->nSamplesPerSec * wf->nBlockAlign) return false;
    return true;
}

HRESULT AuroraApo::IsInputFormatSupported(IAudioMediaType* /*pOppositeFormat*/, IAudioMediaType* pRequestedInputFormat,
                                          IAudioMediaType** ppSupportedInputFormat) {
    if (!ppSupportedInputFormat) return E_POINTER;
    *ppSupportedInputFormat = nullptr;
    if (!pRequestedInputFormat) return S_OK;

    const WAVEFORMATEX* wf = nullptr;
    if (!GetMediaFormat(pRequestedInputFormat, &wf) || !IsSupportedFormat(wf)) {
        return AUDCLNT_E_UNSUPPORTED_FORMAT;
    }
    *ppSupportedInputFormat = pRequestedInputFormat;
    pRequestedInputFormat->AddRef();
    return S_OK;
}

HRESULT AuroraApo::IsOutputFormatSupported(IAudioMediaType* /*pOppositeFormat*/,
                                           IAudioMediaType* pRequestedOutputFormat,
                                           IAudioMediaType** ppSupportedOutputFormat) {
    if (!ppSupportedOutputFormat) return E_POINTER;
    *ppSupportedOutputFormat = nullptr;
    if (!pRequestedOutputFormat) return S_OK;

    const WAVEFORMATEX* wf = nullptr;
    if (!GetMediaFormat(pRequestedOutputFormat, &wf) || !IsSupportedFormat(wf)) {
        return AUDCLNT_E_UNSUPPORTED_FORMAT;
    }
    *ppSupportedOutputFormat = pRequestedOutputFormat;
    pRequestedOutputFormat->AddRef();
    return S_OK;
}

HRESULT AuroraApo::GetInputChannelCount(UINT32* pu32ChannelCount) {
    if (!pu32ChannelCount) return E_POINTER;
    std::lock_guard<std::mutex> lock(lockMutex_);
    *pu32ChannelCount = locked_ && channels_ > 0 ? static_cast<UINT32>(channels_) : 2u;
    return S_OK;
}

void AuroraApo::CloseSharedBlock() {
    if (sharedBlock_) {
        UnmapViewOfFile(sharedBlock_);
        sharedBlock_ = nullptr;
    }
    if (sharedMapping_) {
        CloseHandle(sharedMapping_);
        sharedMapping_ = nullptr;
    }
    lastSharedSeq_ = -1;
}

void AuroraApo::RefreshSharedParams(bool force) {
    if (!sharedBlock_) return;
    const LONG seq = sharedBlock_->sequence;
    if (!force && seq == lastSharedSeq_) return;
    if (!SharedParamsValid(sharedBlock_)) return;
    AuroraDspParams params{};
    if (SharedParamsRead(sharedBlock_, &params) && processor_) {
        processor_->TrySetParams(params);
        lastSharedSeq_ = seq;
        hasAppliedParams_ = true;
    }
}

HRESULT AuroraApo::LockForProcess(UINT32 u32NumInputConnections, APO_CONNECTION_DESCRIPTOR** ppInputConnections,
                                  UINT32 u32NumOutputConnections, APO_CONNECTION_DESCRIPTOR** ppOutputConnections) {
    std::lock_guard<std::mutex> lock(lockMutex_);
    if (locked_) return S_OK;
    if (u32NumInputConnections != 1 || u32NumOutputConnections != 1 || !ppInputConnections || !ppOutputConnections ||
        !ppInputConnections[0] || !ppOutputConnections[0]) {
        return E_INVALIDARG;
    }

    APO_CONNECTION_DESCRIPTOR* in = ppInputConnections[0];
    APO_CONNECTION_DESCRIPTOR* out = ppOutputConnections[0];
    if (!in->pFormat || !out->pFormat) return E_INVALIDARG;

    const WAVEFORMATEX* inWf = nullptr;
    const WAVEFORMATEX* outWf = nullptr;
    if (!GetMediaFormat(in->pFormat, &inWf) || !GetMediaFormat(out->pFormat, &outWf)) return E_INVALIDARG;
    if (!IsSupportedFormat(inWf) || !IsSupportedFormat(outWf)) return AUDCLNT_E_UNSUPPORTED_FORMAT;
    if (inWf->nChannels != outWf->nChannels || inWf->nSamplesPerSec != outWf->nSamplesPerSec) {
        return AUDCLNT_E_UNSUPPORTED_FORMAT;
    }

    sampleRate_ = static_cast<int>(inWf->nSamplesPerSec);
    channels_ = static_cast<int>(inWf->nChannels);
    processor_ = std::make_unique<DspProcessor>(sampleRate_, channels_);
    hasAppliedParams_ = false;
    lastSharedSeq_ = -1;

    CloseSharedBlock();
    const std::wstring mappingName = SharedParamsMappingName();
    sharedMapping_ = OpenFileMappingW(FILE_MAP_READ, FALSE, mappingName.c_str());
    if (sharedMapping_) {
        sharedBlock_ = static_cast<const SharedParamsBlock*>(
            MapViewOfFile(sharedMapping_, FILE_MAP_READ, 0, 0, sizeof(SharedParamsBlock)));
        if (sharedBlock_ && !SharedParamsValid(sharedBlock_)) {
            UnmapViewOfFile(sharedBlock_);
            sharedBlock_ = nullptr;
        }
    }
    RefreshSharedParams(true);
    locked_ = true;
    return S_OK;
}

HRESULT AuroraApo::UnlockForProcess() {
    std::lock_guard<std::mutex> lock(lockMutex_);
    locked_ = false;
    processor_.reset();
    CloseSharedBlock();
    return S_OK;
}

void AuroraApo::APOProcess(UINT32 u32NumInputConnections, APO_CONNECTION_PROPERTY** ppInputConnections,
                           UINT32 u32NumOutputConnections, APO_CONNECTION_PROPERTY** ppOutputConnections) {
    /* Real-time path: no locks that can block, no allocation, no logging. */
    if (u32NumInputConnections != 1 || u32NumOutputConnections != 1 || !ppInputConnections || !ppOutputConnections)
        return;
    APO_CONNECTION_PROPERTY* in = ppInputConnections[0];
    APO_CONNECTION_PROPERTY* out = ppOutputConnections[0];
    if (!in || !out) return;
    if (in->u32Signature != APO_CONNECTION_PROPERTY_SIGNATURE || out->u32Signature != APO_CONNECTION_PROPERTY_SIGNATURE)
        return;

    UINT32 frames = in->u32ValidFrameCount;
    if (frames > kMaxFramesGuard) frames = kMaxFramesGuard;
    float* dst = reinterpret_cast<float*>(out->pBuffer);
    const float* src = reinterpret_cast<const float*>(in->pBuffer);

    if (frames == 0 || !dst || !processor_) {
        out->u32ValidFrameCount = frames;
        out->u32BufferFlags = frames == 0 ? BUFFER_VALID : BUFFER_INVALID;
        return;
    }

    const int channels = channels_;
    const size_t sampleCount = static_cast<size_t>(frames) * static_cast<size_t>(channels);

    if (in->u32BufferFlags == BUFFER_SILENT || !src) {
        std::memset(dst, 0, sampleCount * sizeof(float));
        out->u32ValidFrameCount = frames;
        out->u32BufferFlags = BUFFER_SILENT;
        return;
    }

    RefreshSharedParams(false);

    if (src != dst) std::memcpy(dst, src, sampleCount * sizeof(float));
    processor_->Process(dst, static_cast<int>(frames));

    out->u32ValidFrameCount = frames;
    out->u32BufferFlags = BUFFER_VALID;
}

UINT32 AuroraApo::CalcInputFrames(UINT32 u32OutputFrameCount) { return u32OutputFrameCount; }

UINT32 AuroraApo::CalcOutputFrames(UINT32 u32InputFrameCount) { return u32InputFrameCount; }

HRESULT AuroraApo::GetEffectsList(LPGUID* ppEffectsIds, UINT* pcEffects, HANDLE /*Event*/) {
    if (ppEffectsIds) *ppEffectsIds = nullptr;
    if (pcEffects) *pcEffects = 0;
    return S_OK;
}

} // namespace aurora
