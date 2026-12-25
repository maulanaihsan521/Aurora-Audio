/*
 * APO COM / real-time contract tests.
 *
 * These tests exercise AuroraAudioAPO.dll in-process WITHOUT touching the
 * registry: DllGetClassObject -> IClassFactory -> APO instance.  They verify
 * the COM surface, the real-time processing contract and the shared-parameter
 * seqlock path (using a unique mapping name so a running app cannot interfere).
 * System-wide activation via the Windows audio engine is NOT covered here and
 * remains unverified until an administrator registers the APO on a real endpoint.
 */
#include "../AuroraAudio.APO/AuroraApo.h"
#include "../common/aurora_shared.h"

#include <windows.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <audioclient.h>
#include <ks.h>
#include <objbase.h>

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <limits>
#include <string>
#include <vector>

/* Same value as in AuroraApo.cpp; declared extern "C" in AuroraApo.h. */
extern "C" const CLSID CLSID_AuroraApo = {0x7c2e9c4b, 0x6a1f, 0x4e77, {0x9b, 0x1e, 0x5b, 0x6d, 0x1a, 0x9f, 0x0a, 0x01}};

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

class FakeMediaType final : public IAudioMediaType {
public:
    explicit FakeMediaType(WAVEFORMATEX wf) : wf_(wf) {}

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == __uuidof(IUnknown) || riid == __uuidof(IAudioMediaType)) {
            *ppv = static_cast<IAudioMediaType*>(this);
            AddRef();
            return S_OK;
        }
        *ppv = nullptr;
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return static_cast<ULONG>(ref_.fetch_add(1) + 1); }
    ULONG STDMETHODCALLTYPE Release() override {
        const ULONG c = static_cast<ULONG>(ref_.fetch_sub(1) - 1);
        if (c == 0) delete this;
        return c;
    }
    HRESULT STDMETHODCALLTYPE IsCompressedFormat(BOOL* pfCompressed) override {
        if (!pfCompressed) return E_POINTER;
        *pfCompressed = FALSE;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE IsEqual(IAudioMediaType* other, DWORD* pdwFlags) override {
        if (!pdwFlags) return E_POINTER;
        *pdwFlags = 0;
        if (!other) return E_POINTER;
        const WAVEFORMATEX* o = other->GetAudioFormat();
        if (o && o->nSamplesPerSec == wf_.nSamplesPerSec && o->nChannels == wf_.nChannels &&
            o->wBitsPerSample == wf_.wBitsPerSample)
            *pdwFlags = 1; /* AUDIO_MEDIATYPE_FLAG_IS_FORMAT_MATCH? exact flag unspecified in tests */
        return S_OK;
    }
    const WAVEFORMATEX* STDMETHODCALLTYPE GetAudioFormat(void) override { return &wf_; }
    HRESULT STDMETHODCALLTYPE GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* out) override {
        if (!out) return E_POINTER;
        std::memset(out, 0, sizeof(*out));
        return S_OK;
    }

private:
    std::atomic<ULONG> ref_{1};
    WAVEFORMATEX wf_;
};

WAVEFORMATEX MakeFloatFormat(int sr, int channels) {
    WAVEFORMATEX wf{};
    wf.wFormatTag = WAVE_FORMAT_IEEE_FLOAT;
    wf.nChannels = static_cast<WORD>(channels);
    wf.nSamplesPerSec = static_cast<DWORD>(sr);
    wf.wBitsPerSample = 32;
    wf.nBlockAlign = static_cast<WORD>(channels * 4);
    wf.nAvgBytesPerSec = static_cast<DWORD>(sr) * wf.nBlockAlign;
    wf.cbSize = 0;
    return wf;
}

WAVEFORMATEX MakePcm16Format(int sr, int channels) {
    WAVEFORMATEX wf = MakeFloatFormat(sr, channels);
    wf.wFormatTag = WAVE_FORMAT_PCM;
    wf.wBitsPerSample = 16;
    wf.nBlockAlign = static_cast<WORD>(channels * 2);
    wf.nAvgBytesPerSec = static_cast<DWORD>(sr) * wf.nBlockAlign;
    return wf;
}

} // namespace

int main(int argc, char** argv) {
    std::printf("AURORA AUDIO APO contract tests (NO registry changes)\n");
    const char* dllPath = argc > 1 ? argv[1] : "AuroraAudioAPO.dll";
    /* Isolasi dari blok shared milik aplikasi yang sedang berjalan: pakai nama mapping unik tes. */
    const std::wstring sharedName = L"Local\\AuroraAudio.SharedParams.test-" + std::to_wstring(GetCurrentProcessId());
    _wputenv_s(L"AURORA_SHARED_PARAMS_NAME", sharedName.c_str());
    const HRESULT hrCo = CoInitializeEx(nullptr, COINIT_MULTITHREADED);

    HMODULE module = LoadLibraryA(dllPath);
    Check(module != nullptr, std::string("LoadLibrary ") + dllPath);
    if (!module) {
        std::printf("  GetLastError=%lu\n", GetLastError());
        return 1;
    }

    auto getClass = reinterpret_cast<HRESULT(STDAPICALLTYPE*)(REFCLSID, REFIID, LPVOID*)>(
        GetProcAddress(module, "DllGetClassObject"));
    auto canUnload = reinterpret_cast<HRESULT(STDAPICALLTYPE*)()>(GetProcAddress(module, "DllCanUnloadNow"));
    Check(getClass != nullptr, "exports DllGetClassObject");
    Check(canUnload != nullptr, "exports DllCanUnloadNow");
    Check(GetProcAddress(module, "DllRegisterServer") != nullptr, "exports DllRegisterServer");
    Check(GetProcAddress(module, "DllUnregisterServer") != nullptr, "exports DllUnregisterServer");
    if (!getClass || !canUnload) return 1;

    Check(canUnload() == S_OK, "DllCanUnloadNow = S_OK before any instance");

    IClassFactory* factory = nullptr;
    HRESULT hr = getClass(CLSID_AuroraApo, __uuidof(IClassFactory), reinterpret_cast<void**>(&factory));
    Check(hr == S_OK && factory != nullptr, "DllGetClassObject(CLSID_AuroraApo, IClassFactory)");
    if (!factory) return 1;

    IClassFactory* wrongFactory = nullptr;
    hr = getClass(IID_IUnknown, __uuidof(IClassFactory), reinterpret_cast<void**>(&wrongFactory));
    Check(hr == CLASS_E_CLASSNOTAVAILABLE && !wrongFactory, "unknown CLSID rejected");

    IAudioProcessingObject* apo = nullptr;
    hr = factory->CreateInstance(nullptr, __uuidof(IAudioProcessingObject), reinterpret_cast<void**>(&apo));
    Check(hr == S_OK && apo != nullptr, "CreateInstance(IAudioProcessingObject)");
    if (!apo) return 1;

    {
        IUnknown* outerCheck = nullptr;
        hr = factory->CreateInstance(apo, __uuidof(IUnknown), reinterpret_cast<void**>(&outerCheck));
        Check(hr == CLASS_E_NOAGGREGATION && !outerCheck, "aggregation rejected");
    }

    Check(canUnload() == S_FALSE, "DllCanUnloadNow = S_FALSE while instance alive");

    IAudioSystemEffects2* fx2 = nullptr;
    hr = apo->QueryInterface(__uuidof(IAudioSystemEffects2), reinterpret_cast<void**>(&fx2));
    Check(hr == S_OK && fx2 != nullptr, "QI IAudioSystemEffects2");
    if (fx2) fx2->Release();
    IAudioProcessingObjectRT* rt = nullptr;
    hr = apo->QueryInterface(__uuidof(IAudioProcessingObjectRT), reinterpret_cast<void**>(&rt));
    Check(hr == S_OK && rt != nullptr, "QI IAudioProcessingObjectRT");
    IAudioProcessingObjectConfiguration* cfg = nullptr;
    hr = apo->QueryInterface(__uuidof(IAudioProcessingObjectConfiguration), reinterpret_cast<void**>(&cfg));
    Check(hr == S_OK && cfg != nullptr, "QI IAudioProcessingObjectConfiguration");
    if (!rt || !cfg) return 1;

    HNSTIME latency = -1;
    Check(apo->GetLatency(&latency) == S_OK && latency == 0, "GetLatency returns 0");

    APO_REG_PROPERTIES* props = nullptr;
    hr = apo->GetRegistrationProperties(&props);
    Check(hr == S_OK && props != nullptr, "GetRegistrationProperties");
    if (props) {
        Check(IsEqualCLSID(props->clsid, CLSID_AuroraApo), "registration CLSID matches");
        Check(props->u32NumAPOInterfaces == 5 && props->iidAPOInterfaceList[3] == __uuidof(IAudioSystemEffects) &&
                  props->iidAPOInterfaceList[4] == __uuidof(IAudioSystemEffects2),
              "registration lists 5 APO interfaces");
        Check((props->Flags & APO_FLAG_FRAMESPERSECOND_MUST_MATCH) != 0 &&
                  (props->Flags & APO_FLAG_BITSPERSAMPLE_MUST_MATCH) != 0,
              "registration requires matching rate and bit depth");
        Check(wcscmp(props->szFriendlyName, L"AURORA AUDIO Professional EQ") == 0, "friendly name");
        CoTaskMemFree(props);
    }

    /* Format negotiation */
    WAVEFORMATEX f48 = MakeFloatFormat(48000, 2);
    WAVEFORMATEX f96 = MakeFloatFormat(96000, 2);
    WAVEFORMATEX f6 = MakeFloatFormat(48000, 6);
    WAVEFORMATEX pcm16 = MakePcm16Format(48000, 2);
    auto* mt48 = new FakeMediaType(f48);
    auto* mt96 = new FakeMediaType(f96);
    auto* mt6 = new FakeMediaType(f6);
    auto* mtPcm = new FakeMediaType(pcm16);

    IAudioMediaType* supported = nullptr;
    hr = apo->IsInputFormatSupported(nullptr, mt48, &supported);
    Check(hr == S_OK && supported == mt48, "accepts 48 kHz float32 stereo");
    if (supported) supported->Release();
    supported = nullptr;
    hr = apo->IsInputFormatSupported(nullptr, mt96, &supported);
    Check(hr == S_OK && supported == mt96, "accepts 96 kHz float32 stereo");
    if (supported) supported->Release();
    supported = nullptr;
    hr = apo->IsInputFormatSupported(nullptr, mt6, &supported);
    Check(hr == S_OK && supported == mt6, "accepts 5.1 float32");
    if (supported) supported->Release();
    supported = nullptr;
    hr = apo->IsOutputFormatSupported(nullptr, mt48, &supported);
    Check(hr == S_OK && supported == mt48, "output 48 kHz float32 stereo supported");
    if (supported) supported->Release();
    supported = nullptr;
    hr = apo->IsInputFormatSupported(nullptr, mtPcm, &supported);
    Check(hr == AUDCLNT_E_UNSUPPORTED_FORMAT && supported == nullptr, "rejects 16-bit PCM (float32 APO)");

    /* LockForProcess */
    cfg->LockForProcess(0, nullptr, 1, nullptr); /* wrong counts just fail without crashing */
    std::vector<float> inputBuf(512 * 2, 0.25f);
    std::vector<float> outputBuf(512 * 2, 0.0f);
    APO_CONNECTION_DESCRIPTOR inDesc{};
    inDesc.Type = APO_CONNECTION_BUFFER_TYPE_EXTERNAL;
    inDesc.pBuffer = reinterpret_cast<UINT_PTR>(inputBuf.data());
    inDesc.u32MaxFrameCount = 512;
    inDesc.pFormat = mt48;
    inDesc.u32Signature = APO_CONNECTION_DESCRIPTOR_SIGNATURE;
    APO_CONNECTION_DESCRIPTOR outDesc{};
    outDesc.Type = APO_CONNECTION_BUFFER_TYPE_EXTERNAL;
    outDesc.pBuffer = reinterpret_cast<UINT_PTR>(outputBuf.data());
    outDesc.u32MaxFrameCount = 512;
    outDesc.pFormat = mt48;
    outDesc.u32Signature = APO_CONNECTION_DESCRIPTOR_SIGNATURE;
    APO_CONNECTION_DESCRIPTOR* inList[1] = {&inDesc};
    APO_CONNECTION_DESCRIPTOR* outList[1] = {&outDesc};

    hr = cfg->LockForProcess(1, inList, 1, outList);
    Check(hr == S_OK, "LockForProcess(1 in, 1 out, float32)");
    UINT32 inChannels = 0;
    Check(apo->GetInputChannelCount(&inChannels) == S_OK && inChannels == 2, "GetInputChannelCount = 2");

    /* Unity pass-through via APOProcess */
    APO_CONNECTION_PROPERTY inProp{};
    inProp.pBuffer = inDesc.pBuffer;
    inProp.u32ValidFrameCount = 512;
    inProp.u32BufferFlags = BUFFER_VALID;
    inProp.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
    APO_CONNECTION_PROPERTY outProp{};
    outProp.pBuffer = outDesc.pBuffer;
    outProp.u32ValidFrameCount = 0;
    outProp.u32BufferFlags = BUFFER_INVALID;
    outProp.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
    APO_CONNECTION_PROPERTY* inProps[1] = {&inProp};
    APO_CONNECTION_PROPERTY* outProps[1] = {&outProp};

    rt->APOProcess(1, inProps, 1, outProps);
    float maxDiff = 0.0f;
    for (size_t i = 0; i < inputBuf.size(); ++i) maxDiff = std::max(maxDiff, std::fabs(outputBuf[i] - 0.25f));
    Check(outProp.u32ValidFrameCount == 512 && outProp.u32BufferFlags == BUFFER_VALID, "output flagged BUFFER_VALID");
    Check(maxDiff < 1e-6f, "default APOProcess is bit-transparent on DC input");

    /* Buffer size photo: only first 128 frames processed and reported */
    std::fill(outputBuf.begin(), outputBuf.end(), 0.0f);
    inProp.u32ValidFrameCount = 128;
    rt->APOProcess(1, inProps, 1, outProps);
    bool tailUntouched = true;
    for (size_t i = 128 * 2; i < outputBuf.size(); ++i) tailUntouched = tailUntouched && outputBuf[i] == 0.0f;
    Check(outProp.u32ValidFrameCount == 128 && tailUntouched, "valid frame count honored (no overrun)");
    Check(inputBuf[0] == 0.25f, "input buffer is not modified");

    /* In-place processing with loud + NaN/Inf input; limiter off => safety clamp to [-1, 1] and finite */
    std::vector<float> inplace(512 * 2, 4.0f);
    inplace[0] = std::numeric_limits<float>::quiet_NaN();
    inplace[1] = std::numeric_limits<float>::infinity();
    APO_CONNECTION_PROPERTY ipProp{};
    ipProp.pBuffer = reinterpret_cast<UINT_PTR>(inplace.data());
    ipProp.u32ValidFrameCount = 512;
    ipProp.u32BufferFlags = BUFFER_VALID;
    ipProp.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
    APO_CONNECTION_PROPERTY* ipIn[1] = {&ipProp};
    APO_CONNECTION_PROPERTY* ipOut[1] = {&ipProp};
    rt->APOProcess(1, ipIn, 1, ipOut);
    bool sane = true;
    for (float v : inplace) sane = sane && std::isfinite(v) && std::fabs(v) <= 1.0f;
    Check(sane, "in-place loud/NaN input clamped and finite");
    Check(ipProp.u32BufferFlags == BUFFER_VALID, "in-place processing kept valid flags");
    {
        std::fill(outputBuf.begin(), outputBuf.end(), 0.25f);
        inProp.pBuffer = reinterpret_cast<UINT_PTR>(inputBuf.data());
        inProp.u32ValidFrameCount = 64;
        inProp.u32Signature = 0;
        outProp.pBuffer = reinterpret_cast<UINT_PTR>(outputBuf.data());
        outProp.u32ValidFrameCount = 0;
        rt->APOProcess(1, inProps, 1, outProps);
        bool untouched = true;
        for (float v : outputBuf) untouched = untouched && v == 0.25f;
        Check(untouched && outProp.u32ValidFrameCount == 0, "bad property signature ignored safely");
        inProp.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
    }

    /* Silent input => silent output */
    std::fill(inputBuf.begin(), inputBuf.end(), 0.5f);
    std::fill(outputBuf.begin(), outputBuf.end(), 0.75f);
    inProp.u32ValidFrameCount = 256;
    inProp.u32BufferFlags = BUFFER_SILENT;
    rt->APOProcess(1, inProps, 1, outProps);
    bool zeroed = true;
    for (size_t i = 0; i < 256u * 2u; ++i) zeroed = zeroed && outputBuf[i] == 0.0f;
    Check(outProp.u32BufferFlags == BUFFER_SILENT && zeroed, "BUFFER_SILENT produces silence");

    Check(rt->CalcInputFrames(480) == 480 && rt->CalcOutputFrames(480) == 480, "1:1 frame mapping");

    /* GetEffectsList contract */
    LPGUID ids = reinterpret_cast<LPGUID>(0x1);
    UINT effectCount = 9;
    hr = fx2 ? fx2->GetEffectsList(&ids, &effectCount, nullptr) : E_FAIL;
    Check(hr == S_OK && ids == nullptr && effectCount == 0, "GetEffectsList returns empty list");

    hr = cfg->UnlockForProcess();
    Check(hr == S_OK, "UnlockForProcess");

    /* 96 kHz relock works after unlock */
    std::vector<float> i96(256 * 2, 0.1f), o96(256 * 2, 0.0f);
    inDesc.pFormat = mt96;
    inDesc.pBuffer = reinterpret_cast<UINT_PTR>(i96.data());
    inDesc.u32MaxFrameCount = 256;
    outDesc.pFormat = mt96;
    outDesc.pBuffer = reinterpret_cast<UINT_PTR>(o96.data());
    outDesc.u32MaxFrameCount = 256;
    Check(cfg->LockForProcess(1, inList, 1, outList) == S_OK, "relock at 96 kHz");
    inProp.pBuffer = inDesc.pBuffer;
    inProp.u32ValidFrameCount = 256;
    inProp.u32BufferFlags = BUFFER_VALID;
    outProp.pBuffer = outDesc.pBuffer;
    rt->APOProcess(1, inProps, 1, outProps);
    Check(std::fabs(o96[0] - 0.1f) < 1e-5f, "96 kHz unity pass-through");
    cfg->UnlockForProcess();

    /* Shared-parameter seqlock path on a unique mapping (never the live app's block). */
    {
        HANDLE mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0,
                                            sizeof(aurora::SharedParamsBlock), sharedName.c_str());
        const bool createdNew = mapping != nullptr && GetLastError() != ERROR_ALREADY_EXISTS;
        Check(createdNew, "test shared mapping created (unique name)");
        auto* block = mapping ? static_cast<aurora::SharedParamsBlock*>(
            MapViewOfFile(mapping, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(aurora::SharedParamsBlock))) : nullptr;
        Check(block != nullptr, "test shared mapping mapped");
        if (block) {
            std::memset(block, 0, sizeof(aurora::SharedParamsBlock));
            block->magic = aurora::kSharedParamsMagic;
            block->version = aurora::kSharedParamsVersion;
            AuroraDspParams preampCut{};
            preampCut.preampDb = -12.0;
            aurora::SharedParamsWrite(block, preampCut);

            IAudioProcessingObject* apo2raw = nullptr;
            hr = factory->CreateInstance(nullptr, __uuidof(IAudioProcessingObject),
                                         reinterpret_cast<void**>(&apo2raw));
            Check(hr == S_OK && apo2raw != nullptr, "shared-params APO instance created");
            IAudioProcessingObjectConfiguration* cfg2 = nullptr;
            IAudioProcessingObjectRT* rt2 = nullptr;
            if (apo2raw) {
                apo2raw->QueryInterface(__uuidof(IAudioProcessingObjectConfiguration), reinterpret_cast<void**>(&cfg2));
                apo2raw->QueryInterface(__uuidof(IAudioProcessingObjectRT), reinterpret_cast<void**>(&rt2));
            }

            std::vector<float> in2(480 * 2, 0.25f), out2(480 * 2, 0.0f);
            APO_CONNECTION_DESCRIPTOR dIn2{};
            dIn2.Type = APO_CONNECTION_BUFFER_TYPE_EXTERNAL;
            dIn2.pBuffer = reinterpret_cast<UINT_PTR>(in2.data());
            dIn2.u32MaxFrameCount = 480;
            dIn2.pFormat = mt48;
            dIn2.u32Signature = APO_CONNECTION_DESCRIPTOR_SIGNATURE;
            APO_CONNECTION_DESCRIPTOR dOut2 = dIn2;
            dOut2.pBuffer = reinterpret_cast<UINT_PTR>(out2.data());
            APO_CONNECTION_DESCRIPTOR* inList2[1] = {&dIn2};
            APO_CONNECTION_DESCRIPTOR* outList2[1] = {&dOut2};
            APO_CONNECTION_PROPERTY pIn2{};
            pIn2.pBuffer = dIn2.pBuffer;
            pIn2.u32ValidFrameCount = 480;
            pIn2.u32BufferFlags = BUFFER_VALID;
            pIn2.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
            APO_CONNECTION_PROPERTY pOut2{};
            pOut2.pBuffer = dOut2.pBuffer;
            pOut2.u32ValidFrameCount = 0;
            pOut2.u32BufferFlags = BUFFER_INVALID;
            pOut2.u32Signature = APO_CONNECTION_PROPERTY_SIGNATURE;
            APO_CONNECTION_PROPERTY* inProps2[1] = {&pIn2};
            APO_CONNECTION_PROPERTY* outProps2[1] = {&pOut2};

            Check(cfg2 && rt2 && cfg2->LockForProcess(1, inList2, 1, outList2) == S_OK,
                  "APO locks with shared-params block present");
            if (rt2) rt2->APOProcess(1, inProps2, 1, outProps2);
            const float expectedCut = 0.25f * 0.2511886f; /* -12 dB preamp */
            Check(std::fabs(out2[0] - expectedCut) < 0.002f, "shared params applied: preamp -12 dB");

            AuroraDspParams flat{};
            aurora::SharedParamsWrite(block, flat);
            std::fill(out2.begin(), out2.end(), 0.0f);
            if (rt2) rt2->APOProcess(1, inProps2, 1, outProps2);
            Check(std::fabs(out2[0] - 0.25f) < 1e-4f, "shared params re-read after sequence change (flat)");

            if (cfg2) {
                cfg2->UnlockForProcess();
                cfg2->Release();
            }
            if (rt2) rt2->Release();
            if (apo2raw) apo2raw->Release();
            UnmapViewOfFile(block);
        }
        if (mapping) CloseHandle(mapping);
    }

    mt48->Release();
    mt96->Release();
    mt6->Release();
    mtPcm->Release();
    cfg->Release();
    rt->Release();
    apo->Release();
    factory->Release();

    Check(canUnload() == S_OK, "DllCanUnloadNow = S_OK after all objects released");
    FreeLibrary(module);
    if (SUCCEEDED(hrCo)) CoUninitialize();

    std::printf("\n%d checks, %d failures\n", g_checks, g_failures);
    return g_failures == 0 ? 0 : 1;
}
