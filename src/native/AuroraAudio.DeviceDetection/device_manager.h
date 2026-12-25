#pragma once

#include "../common/aurora_api.h"

#include <mmdeviceapi.h>
#include <string>

#include <atomic>
#include <mutex>

namespace aurora {

/*
 * Enumerates Windows Core Audio endpoints through IMMDeviceEnumerator and
 * observes hot-plug / default-device changes through IMMNotificationClient.
 * Device identity is always the endpoint ID, never the display name.
 */
class DeviceManager final : public IMMNotificationClient {
public:
    DeviceManager();
    ~DeviceManager();

    HRESULT Initialize();
    void SetCallback(AuroraDeviceEventCallback callback, void* userData);
    std::string GetJson();

    /* IUnknown */
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override;
    ULONG STDMETHODCALLTYPE AddRef() override;
    ULONG STDMETHODCALLTYPE Release() override;

    /* IMMNotificationClient */
    HRESULT STDMETHODCALLTYPE OnDeviceStateChanged(LPCWSTR pwstrDeviceId, DWORD dwNewState) override;
    HRESULT STDMETHODCALLTYPE OnDeviceAdded(LPCWSTR pwstrDeviceId) override;
    HRESULT STDMETHODCALLTYPE OnDeviceRemoved(LPCWSTR pwstrDeviceId) override;
    HRESULT STDMETHODCALLTYPE OnDefaultDeviceChanged(EDataFlow flow, ERole role, LPCWSTR pwstrDefaultDeviceId) override;
    HRESULT STDMETHODCALLTYPE OnPropertyValueChanged(LPCWSTR pwstrDeviceId, const PROPERTYKEY key) override;

private:
    void Notify(int32_t eventType, EDataFlow flow, LPCWSTR deviceId);

    std::atomic<ULONG> refCount_{1};
    IMMDeviceEnumerator* enumerator_ = nullptr;
    bool registered_ = false;
    bool comInitialized_ = false;
    DWORD comThreadId_ = 0;
    std::mutex callbackMutex_;
    AuroraDeviceEventCallback callback_ = nullptr;
    void* userData_ = nullptr;
};

} // namespace aurora
