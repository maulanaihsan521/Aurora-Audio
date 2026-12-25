#pragma once

#include "../AuroraAudio.DSP/dsp_processor.h"
#include "../common/aurora_shared.h"

#include <windows.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <ks.h>
#include <ksmedia.h>
#include <objbase.h>

#include <atomic>
#include <memory>
#include <mutex>

/* {7C2E9C4B-6A1F-4E77-9B1E-5B6D1A9F0A01} */
extern "C" const CLSID CLSID_AuroraApo;

namespace aurora {

/*
 * AURORA AUDIO endpoint effects APO (EFX, float32, 1:1 frames).
 *
 * Real-time path: APOProcess() performs no allocation, I/O, logging or blocking
 * locks.  Parameters are read from a cross-process seqlock shared block written
 * by the desktop app; the DSP parameter swap uses try_lock and falls back to the
 * previous coefficients when contended.
 */
class AuroraApo final : public IAudioProcessingObject,
                        public IAudioProcessingObjectConfiguration,
                        public IAudioProcessingObjectRT,
                        public IAudioSystemEffects2 {
public:
    AuroraApo();

    /* IUnknown */
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override;
    ULONG STDMETHODCALLTYPE AddRef() override;
    ULONG STDMETHODCALLTYPE Release() override;

    /* IAudioProcessingObject */
    HRESULT STDMETHODCALLTYPE Reset() override;
    HRESULT STDMETHODCALLTYPE GetLatency(HNSTIME* pTime) override;
    HRESULT STDMETHODCALLTYPE GetRegistrationProperties(APO_REG_PROPERTIES** ppRegProps) override;
    HRESULT STDMETHODCALLTYPE Initialize(UINT32 cbDataSize, BYTE* pbyData) override;
    HRESULT STDMETHODCALLTYPE IsInputFormatSupported(IAudioMediaType* pOppositeFormat,
                                                     IAudioMediaType* pRequestedInputFormat,
                                                     IAudioMediaType** ppSupportedInputFormat) override;
    HRESULT STDMETHODCALLTYPE IsOutputFormatSupported(IAudioMediaType* pOppositeFormat,
                                                      IAudioMediaType* pRequestedOutputFormat,
                                                      IAudioMediaType** ppSupportedOutputFormat) override;
    HRESULT STDMETHODCALLTYPE GetInputChannelCount(UINT32* pu32ChannelCount) override;

    /* IAudioProcessingObjectConfiguration */
    HRESULT STDMETHODCALLTYPE LockForProcess(UINT32 u32NumInputConnections,
                                             APO_CONNECTION_DESCRIPTOR** ppInputConnections,
                                             UINT32 u32NumOutputConnections,
                                             APO_CONNECTION_DESCRIPTOR** ppOutputConnections) override;
    HRESULT STDMETHODCALLTYPE UnlockForProcess() override;

    /* IAudioProcessingObjectRT */
    void STDMETHODCALLTYPE APOProcess(UINT32 u32NumInputConnections,
                                      APO_CONNECTION_PROPERTY** ppInputConnections,
                                      UINT32 u32NumOutputConnections,
                                      APO_CONNECTION_PROPERTY** ppOutputConnections) override;
    UINT32 STDMETHODCALLTYPE CalcInputFrames(UINT32 u32OutputFrameCount) override;
    UINT32 STDMETHODCALLTYPE CalcOutputFrames(UINT32 u32InputFrameCount) override;

    /* IAudioSystemEffects2 */
    HRESULT STDMETHODCALLTYPE GetEffectsList(LPGUID* ppEffectsIds, UINT* pcEffects, HANDLE Event) override;

private:
    ~AuroraApo();

    static bool IsSupportedFormat(const WAVEFORMATEX* wf);
    static bool GetMediaFormat(IAudioMediaType* mediaType, const WAVEFORMATEX** outFormat);
    void CloseSharedBlock();
    void RefreshSharedParams(bool force);

    std::atomic<ULONG> refCount_{1};
    std::mutex lockMutex_;
    bool locked_ = false;
    int sampleRate_ = 0;
    int channels_ = 0;

    std::unique_ptr<DspProcessor> processor_;
    HANDLE sharedMapping_ = nullptr;
    const SharedParamsBlock* sharedBlock_ = nullptr;
    LONG lastSharedSeq_ = -1;
    bool hasAppliedParams_ = false;
};

} // namespace aurora
