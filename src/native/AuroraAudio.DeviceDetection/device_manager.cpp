#include <initguid.h>
#include "device_manager.h"

#include <windows.h>
#include <wrl/client.h>
#include <audioclient.h>
#include <propvarutil.h>
#include <functiondiscoverykeys_devpkey.h>
#include <ks.h>
#include <ksmedia.h>

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <sstream>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace aurora {

namespace {

std::string WideToUtf8(const wchar_t* wide) {
    if (!wide || !*wide) return {};
    const int len = WideCharToMultiByte(CP_UTF8, 0, wide, -1, nullptr, 0, nullptr, nullptr);
    if (len <= 1) return {};
    std::string out(static_cast<size_t>(len - 1), '\0');
    WideCharToMultiByte(CP_UTF8, 0, wide, -1, out.data(), len, nullptr, nullptr);
    return out;
}

std::string JsonEscape(const std::string& s) {
    std::string out;
    out.reserve(s.size() + 16);
    for (unsigned char c : s) {
        switch (c) {
        case '"': out += "\\\""; break;
        case '\\': out += "\\\\"; break;
        case '\b': out += "\\b"; break;
        case '\f': out += "\\f"; break;
        case '\n': out += "\\n"; break;
        case '\r': out += "\\r"; break;
        case '\t': out += "\\t"; break;
        default:
            if (c < 0x20) {
                char buf[8];
                std::snprintf(buf, sizeof(buf), "\\u%04x", c);
                out += buf;
            } else {
                out += static_cast<char>(c);
            }
        }
    }
    return out;
}

std::wstring JsonEscapeW(const std::wstring& s) {
    std::wstring out;
    out.reserve(s.size() + 8);
    for (wchar_t c : s) {
        if (c == L'"') out += L"\\\"";
        else if (c == L'\\') out += L"\\\\";
        else if (c == L'\n') out += L"\\n";
        else if (c == L'\r') out += L"\\r";
        else if (c == L'\t') out += L"\\t";
        else if (c < 0x20) out += L' ';
        else out += c;
    }
    return out;
}

std::wstring GetStringProp(IPropertyStore* store, const PROPERTYKEY& key) {
    if (!store) return {};
    PROPVARIANT pv;
    PropVariantInit(&pv);
    std::wstring result;
    if (SUCCEEDED(store->GetValue(key, &pv)) && pv.vt == VT_LPWSTR && pv.pwszVal) {
        result = pv.pwszVal;
    }
    PropVariantClear(&pv);
    return result;
}

UINT32 GetUIntProp(IPropertyStore* store, const PROPERTYKEY& key, UINT32 fallback) {
    if (!store) return fallback;
    PROPVARIANT pv;
    PropVariantInit(&pv);
    UINT32 result = fallback;
    if (SUCCEEDED(store->GetValue(key, &pv))) {
        if (pv.vt == VT_UI4) result = pv.ulVal;
        else if (pv.vt == VT_I4) result = static_cast<UINT32>(pv.lVal);
        else if (pv.vt == VT_UINT) result = pv.uintVal;
    }
    PropVariantClear(&pv);
    return result;
}

struct FormatInfo {
    int sampleRate = 0;
    int channels = 0;
    int bits = 0;
    bool isFloat = false;
    bool valid = false;
};

FormatInfo ParseWaveFormat(const WAVEFORMATEX* wf) {
    FormatInfo info;
    if (!wf || wf->nSamplesPerSec == 0 || wf->nChannels == 0) return info;
    info.sampleRate = static_cast<int>(wf->nSamplesPerSec);
    info.channels = static_cast<int>(wf->nChannels);
    info.bits = static_cast<int>(wf->wBitsPerSample);
    info.isFloat = wf->wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
    if (wf->wFormatTag == WAVE_FORMAT_EXTENSIBLE) {
        const auto* ext = reinterpret_cast<const WAVEFORMATEXTENSIBLE*>(wf);
        info.isFloat = IsEqualGUID(ext->SubFormat, KSDATAFORMAT_SUBTYPE_IEEE_FLOAT) != 0;
        if (ext->Samples.wValidBitsPerSample > 0 && ext->Samples.wValidBitsPerSample <= wf->wBitsPerSample) {
            info.bits = ext->Samples.wValidBitsPerSample;
        }
    }
    info.valid = info.bits > 0;
    return info;
}

const char* FormFactorName(UINT32 ff) {
    switch (ff) {
    case 0: return "RemoteNetworkDevice";
    case 1: return "Speakers";
    case 2: return "LineLevel";
    case 3: return "Headphones";
    case 4: return "Microphone";
    case 5: return "Headset";
    case 6: return "Handset";
    case 7: return "UnknownDigitalPassthrough";
    case 8: return "SPDIF";
    case 9: return "DigitalAudioDisplayDevice";
    default: return "UnknownFormFactor";
    }
}

const char* StateName(DWORD state) {
    switch (state) {
    case DEVICE_STATE_ACTIVE: return "Active";
    case DEVICE_STATE_DISABLED: return "Disabled";
    case DEVICE_STATE_NOTPRESENT: return "NotPresent";
    case DEVICE_STATE_UNPLUGGED: return "Unplugged";
    default: return "Unknown";
    }
}

const char* FlowName(EDataFlow flow) { return flow == eCapture ? "capture" : "render"; }

std::string IdOf(IMMDevice* device) {
    if (!device) return {};
    LPWSTR id = nullptr;
    std::string out;
    if (SUCCEEDED(device->GetId(&id)) && id) {
        out = WideToUtf8(id);
        CoTaskMemFree(id);
    }
    return out;
}

std::string DefaultId(IMMDeviceEnumerator* enumerator, EDataFlow flow, ERole role) {
    if (!enumerator) return {};
    ComPtr<IMMDevice> device;
    if (FAILED(enumerator->GetDefaultAudioEndpoint(flow, role, &device))) return {};
    return IdOf(device.Get());
}

std::string DeviceJson(IMMDeviceEnumerator* enumerator, IMMDevice* device, EDataFlow flow,
                       const std::string& defaultConsole, const std::string& defaultMultimedia,
                       const std::string& defaultCommunications) {
    if (!device) return "{}";
    const std::string id = IdOf(device);

    DWORD state = 0;
    device->GetState(&state);

    ComPtr<IPropertyStore> store;
    device->OpenPropertyStore(STGM_READ, &store);

    std::wstring friendly = GetStringProp(store.Get(), PKEY_Device_FriendlyName);
    std::wstring deviceDesc = GetStringProp(store.Get(), PKEY_Device_DeviceDesc);
    std::wstring interfaceName = GetStringProp(store.Get(), PKEY_DeviceInterface_FriendlyName);
    std::wstring manufacturer = GetStringProp(store.Get(), PKEY_Device_Manufacturer);
    const UINT32 formFactor = GetUIntProp(store.Get(), PKEY_AudioEndpoint_FormFactor, 10);

    if (friendly.empty()) {
        if (!deviceDesc.empty() && !interfaceName.empty())
            friendly = deviceDesc + L" (" + interfaceName + L")";
        else if (!deviceDesc.empty())
            friendly = deviceDesc;
        else
            friendly = L"Audio Endpoint";
    }

    FormatInfo deviceFormat;
    FormatInfo mixFormat;
    double defaultPeriodMs = 0.0;
    double minPeriodMs = 0.0;
    bool active = state == DEVICE_STATE_ACTIVE;
    long error = 0;

    if (active) {
        /* Preferred device format from the property store (typically 16/24-bit PCM). */
        PROPVARIANT pv;
        PropVariantInit(&pv);
        if (SUCCEEDED(store->GetValue(PKEY_AudioEngine_DeviceFormat, &pv)) && pv.vt == VT_BLOB &&
            pv.blob.cbSize >= sizeof(WAVEFORMATEX) && pv.blob.pBlobData) {
            deviceFormat = ParseWaveFormat(reinterpret_cast<const WAVEFORMATEX*>(pv.blob.pBlobData));
        }
        PropVariantClear(&pv);

        ComPtr<IAudioClient> client;
        const HRESULT hrActivate = device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr,
                                                    reinterpret_cast<void**>(client.GetAddressOf()));
        if (SUCCEEDED(hrActivate) && client) {
            WAVEFORMATEX* mix = nullptr;
            if (SUCCEEDED(client->GetMixFormat(&mix)) && mix) {
                mixFormat = ParseWaveFormat(mix);
                CoTaskMemFree(mix);
            }
            REFERENCE_TIME def = 0, minp = 0;
            if (SUCCEEDED(client->GetDevicePeriod(&def, &minp))) {
                defaultPeriodMs = static_cast<double>(def) / 10000.0;
                minPeriodMs = static_cast<double>(minp) / 10000.0;
            }
        } else {
            error = static_cast<long>(hrActivate);
        }
    }

    if (!deviceFormat.valid) deviceFormat = mixFormat;

    const bool isDefaultConsole = !defaultConsole.empty() && id == defaultConsole;
    const bool isDefaultMultimedia = !defaultMultimedia.empty() && id == defaultMultimedia;
    const bool isDefaultCommunications = !defaultCommunications.empty() && id == defaultCommunications;
    const bool isDefault = isDefaultConsole || isDefaultMultimedia || isDefaultCommunications;

    std::ostringstream o;
    o << "{";
    o << "\"id\":\"" << JsonEscape(id) << "\",";
    o << "\"name\":\"" << JsonEscape(WideToUtf8(friendly.c_str())) << "\",";
    o << "\"deviceDesc\":\"" << JsonEscape(WideToUtf8(deviceDesc.c_str())) << "\",";
    o << "\"interfaceName\":\"" << JsonEscape(WideToUtf8(interfaceName.c_str())) << "\",";
    o << "\"manufacturer\":\"" << JsonEscape(WideToUtf8(manufacturer.c_str())) << "\",";
    o << "\"flow\":\"" << FlowName(flow) << "\",";
    o << "\"formFactor\":" << formFactor << ",";
    o << "\"formFactorName\":\"" << FormFactorName(formFactor) << "\",";
    o << "\"state\":" << state << ",";
    o << "\"stateName\":\"" << StateName(state) << "\",";
    o << "\"active\":" << (active ? "true" : "false") << ",";
    o << "\"isDefault\":" << (isDefault ? "true" : "false") << ",";
    o << "\"isDefaultConsole\":" << (isDefaultConsole ? "true" : "false") << ",";
    o << "\"isDefaultMultimedia\":" << (isDefaultMultimedia ? "true" : "false") << ",";
    o << "\"isDefaultCommunications\":" << (isDefaultCommunications ? "true" : "false") << ",";
    o << "\"sampleRate\":" << deviceFormat.sampleRate << ",";
    o << "\"channels\":" << deviceFormat.channels << ",";
    o << "\"bitsPerSample\":" << deviceFormat.bits << ",";
    o << "\"isFloat\":" << (deviceFormat.isFloat ? "true" : "false") << ",";
    o << "\"mixSampleRate\":" << mixFormat.sampleRate << ",";
    o << "\"mixChannels\":" << mixFormat.channels << ",";
    o << "\"mixBitsPerSample\":" << mixFormat.bits << ",";
    o << "\"mixIsFloat\":" << (mixFormat.isFloat ? "true" : "false") << ",";
    o << "\"defaultPeriodMs\":" << defaultPeriodMs << ",";
    o << "\"minPeriodMs\":" << minPeriodMs << ",";
    o << "\"error\":" << error;
    o << "}";
    return o.str();
}

} // namespace

DeviceManager::DeviceManager() {
    comThreadId_ = GetCurrentThreadId();
    const HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    comInitialized_ = SUCCEEDED(hr); /* S_OK or S_FALSE; RPC_E_CHANGED_MODE still leaves COM usable. */
}

DeviceManager::~DeviceManager() {
    if (enumerator_) {
        if (registered_) enumerator_->UnregisterEndpointNotificationCallback(this);
        enumerator_->Release();
        enumerator_ = nullptr;
    }
    /* CoUninitialize must run on the thread that called CoInitializeEx. */
    if (comInitialized_ && comThreadId_ == GetCurrentThreadId()) CoUninitialize();
}

HRESULT DeviceManager::Initialize() {
    if (enumerator_) return S_OK;
    HRESULT hr = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL,
                                  __uuidof(IMMDeviceEnumerator), reinterpret_cast<void**>(&enumerator_));
    if (FAILED(hr) || !enumerator_) return FAILED(hr) ? hr : E_FAIL;
    hr = enumerator_->RegisterEndpointNotificationCallback(this);
    registered_ = SUCCEEDED(hr);
    return S_OK;
}

void DeviceManager::SetCallback(AuroraDeviceEventCallback callback, void* userData) {
    std::lock_guard<std::mutex> lock(callbackMutex_);
    callback_ = callback;
    userData_ = userData;
}

void DeviceManager::Notify(int32_t eventType, EDataFlow flow, LPCWSTR deviceId) {
    AuroraDeviceEventCallback cb = nullptr;
    void* ud = nullptr;
    {
        std::lock_guard<std::mutex> lock(callbackMutex_);
        cb = callback_;
        ud = userData_;
    }
    if (!cb) return;
    const std::string id = WideToUtf8(deviceId ? deviceId : L"");
    cb(eventType, flow == eCapture ? 1 : 0, id.c_str(), ud);
}

std::string DeviceManager::GetJson() {
    if (!enumerator_) {
        return "{\"supported\":false,\"error\":\"Device manager not initialized\",\"devices\":[]}";
    }

    const std::string defOutConsole = DefaultId(enumerator_, eRender, eConsole);
    const std::string defOutMulti = DefaultId(enumerator_, eRender, eMultimedia);
    const std::string defOutComm = DefaultId(enumerator_, eRender, eCommunications);
    const std::string defInConsole = DefaultId(enumerator_, eCapture, eConsole);
    const std::string defInMulti = DefaultId(enumerator_, eCapture, eMultimedia);
    const std::string defInComm = DefaultId(enumerator_, eCapture, eCommunications);

    std::vector<std::string> entries;
    for (EDataFlow flow : {eRender, eCapture}) {
        const std::string& dc = flow == eRender ? defOutConsole : defInConsole;
        const std::string& dm = flow == eRender ? defOutMulti : defInMulti;
        const std::string& dcomm = flow == eRender ? defOutComm : defInComm;

        ComPtr<IMMDeviceCollection> collection;
        if (FAILED(enumerator_->EnumAudioEndpoints(flow, DEVICE_STATEMASK_ALL, &collection)) || !collection) {
            continue;
        }
        UINT count = 0;
        collection->GetCount(&count);
        for (UINT i = 0; i < count; ++i) {
            ComPtr<IMMDevice> device;
            if (SUCCEEDED(collection->Item(i, &device)) && device) {
                entries.push_back(DeviceJson(enumerator_, device.Get(), flow, dc, dm, dcomm));
            }
        }
    }

    std::ostringstream o;
    o << "{";
    o << "\"supported\":true,";
    o << "\"defaultOutputId\":\"" << JsonEscape(defOutConsole) << "\",";
    o << "\"defaultInputId\":\"" << JsonEscape(defInConsole) << "\",";
    o << "\"defaultOutputMultimediaId\":\"" << JsonEscape(defOutMulti) << "\",";
    o << "\"defaultOutputCommunicationsId\":\"" << JsonEscape(defOutComm) << "\",";
    o << "\"defaultInputCommunicationsId\":\"" << JsonEscape(defInComm) << "\",";
    o << "\"devices\":[";
    for (size_t i = 0; i < entries.size(); ++i) {
        if (i) o << ",";
        o << entries[i];
    }
    o << "]}";
    return o.str();
}

HRESULT DeviceManager::QueryInterface(REFIID riid, void** ppv) {
    if (!ppv) return E_POINTER;
    if (riid == __uuidof(IUnknown) || riid == __uuidof(IMMNotificationClient)) {
        *ppv = static_cast<IMMNotificationClient*>(this);
        AddRef();
        return S_OK;
    }
    *ppv = nullptr;
    return E_NOINTERFACE;
}

ULONG DeviceManager::AddRef() { return ++refCount_; }

ULONG DeviceManager::Release() {
    const ULONG count = --refCount_;
    if (count == 0) delete this;
    return count;
}

HRESULT DeviceManager::OnDeviceStateChanged(LPCWSTR pwstrDeviceId, DWORD /*dwNewState*/) {
    Notify(AURORA_DEVICE_EVENT_STATE_CHANGED, eRender, pwstrDeviceId);
    return S_OK;
}

HRESULT DeviceManager::OnDeviceAdded(LPCWSTR pwstrDeviceId) {
    Notify(AURORA_DEVICE_EVENT_ADDED, eRender, pwstrDeviceId);
    return S_OK;
}

HRESULT DeviceManager::OnDeviceRemoved(LPCWSTR pwstrDeviceId) {
    Notify(AURORA_DEVICE_EVENT_REMOVED, eRender, pwstrDeviceId);
    return S_OK;
}

HRESULT DeviceManager::OnDefaultDeviceChanged(EDataFlow flow, ERole /*role*/, LPCWSTR pwstrDefaultDeviceId) {
    Notify(AURORA_DEVICE_EVENT_DEFAULT_CHANGED, flow, pwstrDefaultDeviceId);
    return S_OK;
}

HRESULT DeviceManager::OnPropertyValueChanged(LPCWSTR pwstrDeviceId, const PROPERTYKEY /*key*/) {
    Notify(AURORA_DEVICE_EVENT_PROPERTY_CHANGED, eRender, pwstrDeviceId);
    return S_OK;
}

} // namespace aurora
